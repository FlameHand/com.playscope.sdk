# ps-20 — A session's end is told truthfully: crashes are not hidden as normal exits

Base: `main` at e33069b (0.6.44).

## Problem

| # | Point of the card | How it was confirmed |
|---|---|---|
| 1 | Closing any activity marks the session `user_close` | read in the code (Java; no EditMode test can run it) |
| 2 | Losing focus counts as background | reproduced here (two tests) |
| 3 | State stays `background` until the new session has begun | reproduced here |
| 4 | A slow last write ends in a false crash | reproduced here **with a different mechanism than the card's**, see below |
| 5 | A `session_end` in `chunk_current.jsonl` is not seen | reproduced here |

Point 4. The card says the files are deleted when the write takes over 500 ms, and the next launch reports `unknown`.
The files are deleted, but only after `WriterWorker.Stop()` got the writer's lock (`Runtime/Internal/WriterWorker.cs:115`),
which a slow write holds. So when the process survives, `session_end` normally reaches the disk first (the lock is
not first-come, first-served) and nothing false is reported (`Ac5_SlowLastWrite_ProcessSurvives_IsNotACrash` is green). The false crash does happen in three other ways,
all red:

- the OS kills the quitting process while the main thread waits for that lock: `foreground_crash`;
- the last write fails (disk full, broken handle): the files are deleted all the same, `unknown`;
- the exit was clean, `session_end` is already uploaded and deleted, an older chunk is left: `unknown`.

Not reproduced: the abandoned task not having taken the lock within 500 ms (starved thread pool). Read in the code:
`Stop()` then does not wait, and the files are deleted with no `session_end` on disk (`PlayScopeRuntime.cs:706-776`).

## Reproduction

`Tests/Editor/SessionEndTruthTests.cs`, run with `test --filter SessionEndTruthTests`: 8 red, 1 green. The file is not
committed; it is whole below and the build starts from it.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using PlayScopeSdk.Internal;
using PlayScopeSdk.Storage;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayScopeSdk.Tests.Editor
{
    public class SessionEndTruthTests
    {
        private SdkTestEnvironment _environment;
        private string _copy;

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true;
            _environment = new SdkTestEnvironment();
            _environment.Sender.Status = 500;
            _copy = Path.Combine(Path.GetTempPath(), "playscope-copy-" + Guid.NewGuid().ToString("N"));
            Field("_disabled").SetValue(null, false);
        }

        [TearDown]
        public void TearDown()
        {
            PlayScopeRuntime.Shutdown();
            _environment.Dispose();
            if (Directory.Exists(_copy))
            {
                Directory.Delete(_copy, true);
            }
        }

        private static FieldInfo Field(string name)
        {
            return typeof(PlayScopeRuntime).GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
        }

        private static void Initialize()
        {
            PlayScopeRuntime.Initialize(new PlayScopeContext
            {
                SdkKey = "test-key",
                AnrDetectionEnabled = false,
                AutoCaptureUnityLogs = false,
            });
            Assert.IsTrue(PlayScopeRuntime.IsInitialized);
        }

        // Tick 0 of the test clock reads as "never", so a test that measures a stretch starts after it.
        private void InitializeAndPlay()
        {
            Initialize();
            _environment.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        private static void Focus(bool hasFocus)
        {
            var go = new GameObject("probe");
            try
            {
                var driver = go.AddComponent<PlayScopeMonoBehaviour>();
                typeof(PlayScopeMonoBehaviour)
                    .GetMethod("OnFocusChanged", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(driver, new object[] { hasFocus });
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // What a killed process leaves behind: a copy of the files as they are now.
        private static void CopyFiles(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from))
            {
                using var source = new FileStream(file, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                using var target = File.Create(Path.Combine(to, Path.GetFileName(file)));
                source.CopyTo(target);
            }
            foreach (var folder in Directory.GetDirectories(from))
            {
                CopyFiles(folder, Path.Combine(to, Path.GetFileName(folder)));
            }
        }

        private static string Root()
        {
            return Path.GetDirectoryName(PlayScopeDirectory.CompletedSessions);
        }

        // Every end of a session the next launch would upload from the files under the current root.
        private static List<string> RecoverAndReadEnds()
        {
            SessionRecovery.RecoverIfNeeded(new UploadQueue());
            var ends = new List<string>();
            foreach (var file in Directory.GetFiles(PlayScopeDirectory.CompletedSessions, "*.jsonl",
                         SearchOption.AllDirectories))
            {
                foreach (var line in File.ReadAllLines(file))
                {
                    var type = Regex.Match(line, "\"event_type\":\"(session_end|session_abnormal_end)\"");
                    if (type.Success)
                    {
                        ends.Add(type.Groups[1].Value + "/" + Regex.Match(line, "\"reason\":\"([a-z_]+)\"").Groups[1]);
                    }
                }
            }
            return ends;
        }

        private List<string> NextLaunchAfterKill()
        {
            var root = Root();
            CopyFiles(root, _copy);
            PlayScopeDirectory.UseRoot(_copy);
            try
            {
                return RecoverAndReadEnds();
            }
            finally
            {
                PlayScopeDirectory.UseRoot(root);
            }
        }

        [Test]
        public void Ac3_FocusLost_ThenCrash_IsAForegroundCrash()
        {
            Initialize();
            Focus(false);
            CollectionAssert.AreEqual(new[] { "session_abnormal_end/foreground_crash" }, NextLaunchAfterKill());
        }

        [Test]
        public void Ac3_SixMinutesWithoutFocus_DoNotSplitTheSession()
        {
            InitializeAndPlay();
            Focus(false);
            _environment.Clock.Advance(TimeSpan.FromMinutes(6));
            Focus(true);
            Assert.IsFalse(PlayScopeRuntime.ConsumePendingRotation(), "a new session was scheduled");
        }

        [Test]
        public void Ac4_CrashBeforeTheRotation_IsAForegroundCrash()
        {
            InitializeAndPlay();
            PlayScopeRuntime.RecordLifecycle(LifecycleTransition.BackgroundStart);
            _environment.Clock.Advance(TimeSpan.FromMinutes(6));
            PlayScopeRuntime.RecordLifecycle(LifecycleTransition.Foreground);
            CollectionAssert.AreEqual(new[] { "session_abnormal_end/foreground_crash" }, NextLaunchAfterKill());
        }

        // The disk is busy (the writer's lock is held) and the OS kills the quitting process before it is free.
        [Test]
        public void Ac5_KilledWhileTheLastWriteWaitsForTheDisk_IsNotACrash()
        {
            Initialize();
            using var busy = new ManualResetEventSlim();
            var writer = Field("_writer").GetValue(null);
            var writerLock = typeof(WriterWorker)
                .GetField("_bufferLock", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(writer);
            var root = Root();
            var disk = new Thread(() =>
            {
                lock (writerLock)
                {
                    busy.Set();
                    Thread.Sleep(1500);
                    CopyFiles(root, _copy);
                }
            });
            disk.Start();
            busy.Wait();
            PlayScopeRuntime.Shutdown();
            disk.Join();
            PlayScopeDirectory.UseRoot(_copy);
            var ends = RecoverAndReadEnds();
            PlayScopeDirectory.UseRoot(root);
            CollectionAssert.DoesNotContain(ends, "session_abnormal_end/foreground_crash");
            CollectionAssert.DoesNotContain(ends, "session_abnormal_end/unknown");
        }

        // The card's own wording: longer than 500 ms, and the process lives until the teardown ends.
        [Test]
        public void Ac5_SlowLastWrite_ProcessSurvives_IsNotACrash()
        {
            Initialize();
            using var busy = new ManualResetEventSlim();
            var writer = Field("_writer").GetValue(null);
            var writerLock = typeof(WriterWorker)
                .GetField("_bufferLock", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(writer);
            var disk = new Thread(() =>
            {
                lock (writerLock)
                {
                    busy.Set();
                    Thread.Sleep(1500);
                }
            });
            disk.Start();
            busy.Wait();
            PlayScopeRuntime.Shutdown();
            disk.Join();
            var ends = RecoverAndReadEnds();
            CollectionAssert.AreEqual(new[] { "session_end/normal" }, ends);
        }

        [Test]
        public void Ac5_LastWriteFails_CleanExit_IsNotACrash()
        {
            Initialize();
            var writer = Field("_writer").GetValue(null);
            var stream = typeof(WriterWorker)
                .GetField("_currentWriter", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(writer);
            ((StreamWriter)stream).Dispose();
            PlayScopeRuntime.Shutdown();
            var ends = RecoverAndReadEnds();
            CollectionAssert.DoesNotContain(ends, "session_abnormal_end/unknown");
        }

        [Test]
        public void Ac5_CleanExit_EndAlreadyUploaded_AnOlderChunkLeft_IsNotACrash()
        {
            File.WriteAllText(PlayScopeDirectory.SessionJson, "{\"session_id\":\"aaaaaaaa-0000\"}");
            File.WriteAllText(Path.Combine(PlayScopeDirectory.Chunks, "chunk_aaaaaaaa_000001.jsonl"),
                Line("session_start", "{}"));
            CollectionAssert.IsEmpty(RecoverAndReadEnds());
        }

        [TestCase("session_end", "{\"reason\":\"normal\"}", "session_end/normal")]
        [TestCase("session_abnormal_end", "{\"reason\":\"unknown\"}", "session_abnormal_end/unknown")]
        public void Ac6_EndStillInTheCurrentChunk_IsTheOnlyEnd(string type, string metadata, string expected)
        {
            File.WriteAllText(PlayScopeDirectory.SessionJson, "{\"session_id\":\"aaaaaaaa-0000\"}");
            File.WriteAllText(PlayScopeDirectory.SessionLock, string.Empty);
            File.WriteAllText(PlayScopeDirectory.CurrentChunkPath,
                Line("session_start", "{}") + Line(type, metadata));
            CollectionAssert.AreEqual(new[] { expected }, RecoverAndReadEnds());
        }

        private static string Line(string type, string metadata)
        {
            return "{\"record_type\":\"event\",\"event_type\":\"" + type + "\",\"sequence_num\":1," +
                   "\"timestamp\":\"2026-01-01T00:00:00.000Z\",\"metadata\":" + metadata + "}\n";
        }
    }
}
```

Red messages:

| Test | Message |
|---|---|
| `Ac3_FocusLost_ThenCrash_IsAForegroundCrash` | expected `session_abnormal_end/foreground_crash`, was `session_end/background_kill` |
| `Ac3_SixMinutesWithoutFocus_DoNotSplitTheSession` | `a new session was scheduled` |
| `Ac4_CrashBeforeTheRotation_IsAForegroundCrash` | expected `.../foreground_crash`, was `session_end/background_kill` |
| `Ac5_KilledWhileTheLastWriteWaitsForTheDisk_IsNotACrash` | contains `session_abnormal_end/foreground_crash` |
| `Ac5_LastWriteFails_CleanExit_IsNotACrash` | contains `session_abnormal_end/unknown` |
| `Ac5_CleanExit_EndAlreadyUploaded_AnOlderChunkLeft_IsNotACrash` | expected empty, was `session_abnormal_end/unknown` |
| `Ac6_EndStillInTheCurrentChunk_IsTheOnlyEnd` (both cases) | 2 ends instead of 1, the extra is `session_abnormal_end/unknown` |

## Cause

1. **Proven by reading.** `onActivityDestroyed` writes `user_close` for every finishing activity of the application
   (`Plugins/Android/PlayScopeLifecycle.java:101-116`); it never compares with the activity given to `install` (`:52`).
   The mark is replaced only by the next C# lifecycle transition (`PlayScopeRuntime.cs:874`, `:940`), and recovery
   trusts it over everything but a native crash (`SessionRecovery.cs:283-286`), even in the foreground.
2. **Proven.** `OnFocusChanged` records a lifecycle transition (`PlayScopeMonoBehaviour.cs:204-206`), so focus loss
   writes `background` and starts the 5-minute clock (`PlayScopeRuntime.cs:898-917`).
3. **Proven.** The rotation branch returns at `PlayScopeRuntime.cs:916`, before `WriteLifecycleState` at `:940`.
4. **Proven.** Nothing on disk says "this is an exit" until the whole teardown is over: the state stays `foreground`
   during the last write. Then lock and state are deleted whatever `ok` was (`PlayScopeRuntime.cs:694-721`, `:774-776`).
   Recovery runs for leftover chunks alone (`SessionRecovery.cs:35`, `:73`) and takes "no state file" as `unknown`
   (`:289-294`), so it cannot tell a clean teardown from a death.
5. **Proven.** `ScanChunksForSessionEnd` skips `chunk_current.jsonl` (`SessionRecovery.cs:662-664`) and looks for
   `session_end` only (`:691`, `:697`), so an end of either kind still in that file gets a second one.

## Same defect elsewhere

- Rotation: `InitializeLocked` runs recovery over the session just torn down (`PlayScopeRuntime.cs:277`, `:1006-1009`),
  so cause 4's "no state, no end found" also gives a false `unknown` crash there. Read in the code; the same fix covers it.
- `Plugins/iOS/PlayScopeLifecycle.mm`: writes on `WillTerminate` only; not a case of cause 1. Out of scope.
- Searched `Runtime/` and `Plugins/` for `user_close`, `RecordLifecycle`, `WriteLifecycleState`,
  `OnApplicationPause`, `focusChanged`: no other writer of the state.

## Acceptance criteria

- AC1. Only the end of the game's own activity is a close by the player. After an ad or a sign-in screen closed, a kill in the foreground is reported as what it is.
- AC2. The game closed by the back button, by `finish()` or from the list of recent apps is still a close by the player.
- AC3. The keyboard, a system dialog or another window on a desktop does not end or split a session and does not make a crash a kill in the background. What was collected is still written to disk when the focus is lost.
- AC4. A crash in the first frames after a long time in the background counts as a crash in the foreground.
- AC5. A clean exit with a slow disk is not reported as a crash.
- AC6. A session has one end, also when the game was killed between writing it and closing the file.
- AC7. Tests write the files of each case and check what the next launch reports.

## Design

No new `reason`, `end_status` or event type goes on the wire.

**A. Activity (cause 1).** `install` keeps the class of the activity it is given; `onActivityDestroyed` writes the mark
only when the destroyed activity is of that class (and finishing, not changing configuration, as now). The class, not the
instance: a recreated game activity is a new object. A comment in the file header says the same.

**B. Focus (cause 2)**, in `PlayScopeMonoBehaviour`:

- focus lost: `FlushOnPause()` only; focus gained: `AnrWatchdog?.Resume()`. Neither records a transition.
  The `Resume` is required: `FlushOnPause` suspends the watchdog and today only a recorded `foreground` resumes it.
  `OnApplicationPause(false)` calls `FlushOnPause` too, so every resume, on every platform, ends with `Resume`.
- `OnApplicationPause` records the transition on mobile and console platforms, not on a desktop player or in the
  Editor. So a desktop process killed while minimised is `foreground_crash` (today `background_kill`) and a minimised
  night stays one session; the changelog says so. Hypothesis: Unity also raises `OnApplicationPause` on a desktop
  when the window loses focus and Run In Background is off. The rule holds whether it does or not.
- WebGL keeps today's behaviour (focus and pause both record): a browser tab is not a desktop window, and whether
  pause alone reports a hidden tab was not checked.
- The platform is a field of the driver with `Application.platform` / `isMobilePlatform` as its source, so a test can
  act as a phone.

**C. Rotation (cause 3).** The rotation branch writes the state (`foreground`) before it returns.

**D. The end (cause 4).**

1. `TeardownInternal` with `emitSessionEnd` first writes the state `ended` to `session.lifecycle`, with `reason`,
   `end_status` and the end's time (the backdated one for a rotation). From that moment a kill is not a crash.
2. Lock and state are deleted only when `session_end` is known to be on disk. The task's result is not enough: after
   `_writer.Stop()` it may still be running `EnforceQuota()`, outside the lock (`WriterWorker.cs:176`). The writer sets
   a flag inside the lock when the record is flushed; teardown reads it after `Stop()` and deletes the files at once.
   Not set, or `emitSessionEnd` false (`ForceDisable`): both files stay for recovery.
3. Recovery, no end found on disk:
   - no lock: the teardown completed, append nothing, **whatever `session.lifecycle` says**: the Android hook can write
     `user_close` again after the teardown deleted the file. Chunks are still moved and enqueued, a native crash line is
     still added, the leftover state file is deleted;
   - lock and state `ended`: append `session_end` with the stored reason, `end_status` and time (a native crash keeps
     priority). `TryReadLifecycleState` (`SessionFiles.cs:128-143`) reads none of the first two and its `ts` is the time
     of writing: it needs the new fields;
   - otherwise as today.

A `ForceDisable`d session is then reported `foreground_crash` instead of `unknown`; both count as a crash.
A session left without its lock by an older SDK gets no synthetic end any more.

Limits: a disk that refuses the `ended` write as well (full) still ends in `foreground_crash` if the last write fails,
since `WriteLifecycleState` only logs its failure. A kill after `session_end` was uploaded and before the lock was
deleted would still give a second end; the two steps are next to each other.

**E. One end (cause 5).** The scan reads `chunk_current.jsonl` too, and counts `session_end` and `session_abnormal_end`.
Only a line closed by `\n` counts: the last line of a killed process may be cut.

## Units

1. E — the scan.
2. D — the `ended` state, the conditional delete, the recovery rule.
3. C — the rotation write.
4. B — focus and pause.
5. A — the Java activity check.
6. `Documentation/changelog.md`.

## Unchanged

- A kill after a real pause is `background_kill`; a death in the foreground is `foreground_crash`; a native crash wins.
  No existing test covers this: the build adds the pause-then-kill case for a phone platform.
- Rotation after 5 minutes on mobile, backdated to the pause: `RotationGateResetTests` covers only the gate.
- End time of a synthetic end after a death: `SessionRecoveryTimestampTests`.
- Data is written to disk on focus loss and on pause, on every platform.
- The main thread waits at most as long as today.

## Verification

| AC | Decided by |
|---|---|
| AC1, AC2 | review of the Java condition; a person on a device (below). A compile of the package does not compile the `.java`: say so in the result |
| AC3 | `Ac3_*`; plus, as a phone: pause, kill → `background_kill`; and a desktop pause records nothing |
| AC4 | `Ac4_CrashBeforeTheRotation_IsAForegroundCrash` |
| AC5 | `Ac5_*`; add an assertion that the killed case reports exactly `session_end/normal`; add: `user_close` state, no lock, a chunk left → no end |
| AC6 | `Ac6_*`; add a cut last line: it is not an end |
| AC7 | the file above |

`Ac5_SlowLastWrite_ProcessSurvives_IsNotACrash` was already green; keep it only if a change of D could turn it red.
The `Ac5_Killed…` and `Ac5_SlowLastWrite…` tests hold the lock for 1.5 s against the 500 ms budget; the first copies
the files while the main thread waits.

## Left for a person

- On an Android phone: a real full-screen ad, then a kill in the foreground (AC1); back, `finish()` and swipe from
  recent apps (AC2). An emulator with a second activity of our own shows the rest.
- Hypothesis to watch there: Unity may end the process in the activity's `onDestroy` before the callback runs. Then no
  `user_close` is written; a paused game still reads `background_kill`, a normal end. Unchanged by this card.
- A dialog that is an activity of its own (a permission request) pauses the game, so it still counts as background.
- Desktop: switch windows for over 5 minutes, one session.
- iOS is not checked (PS-82): with B, Control Centre and system alerts no longer record a background unless Unity
  raises a pause for them.

## Out of scope

iOS: `Plugins/iOS/PlayScopeLifecycle.mm` stays as it is. What needs a check there goes to PS-82.
`Shutdown` giving up on the lifecycle lock after 500 ms (`PlayScopeRuntime.cs:575-585`): another thread must hold it.
