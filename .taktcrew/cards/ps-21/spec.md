# ps-21 — Hang detection: on from the start, and the right length

## Problem

| Card point | How it was confirmed |
|---|---|
| 1. The watchdog is switched off and stays off (start; return from the background) | **not confirmed**: already fixed on the base by ps-20 (1e6f53b). Three tests are green |
| 2. An open hang carries the background time | **reproduced here**: 66000 ms reported for a 6000 ms hang |
| 3. Overlapping timer calls report one hang twice | **reproduced here** for `anr_recovered`; the double `anr` is **read in the code** |
| AC4, a pause and focus order that counts background time | **reproduced here** as a sequence of calls; that Unity makes this order is a hypothesis |
| AC5, lost focus switches the watchdog off | **reproduced here** |

## Reproduction

`python .claude/tools/unity.py test --filter AnrWatchdogTests`: 3 passed, 4 failed.

Green: `Ac1_HangAfterTheLaunchCall_IsReported`, `Ac1_HangAfterAReturn_IsReported(true|false)`.

Red:

- `Ac2_HangOpenWhenTheGameLeaves_HasItsOwnLength`: `Expected: 6000 But was: 66000`
- `Ac3_OverlappingTicks_ReportOneRecovery`: an extra `anr_recovered` (3 records instead of 2)
- `Ac4_FocusBackBeforeThePauseEnds_BackgroundIsNotAHang`: `Expected: <empty> But was: <"anr">`
- `Ac5_FocusLostAndTheGameRuns_HangIsReported`: `Missing: <"anr">`

The file, `Tests/Editor/AnrWatchdogTests.cs` (Unity writes its `.meta`):

```csharp
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using PlayScopeSdk.Internal;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayScopeSdk.Tests.Editor
{
    /// <summary>
    /// Drives the watchdog's tick by hand against the test clock and calls the driver's pause and focus callbacks.
    /// </summary>
    public class AnrWatchdogTests
    {
        private const string GATED = "gated";

        private SdkTestEnvironment _environment;
        private EventQueue _queue;
        private AnrWatchdog _watchdog;
        private GameObject _driverObject;
        private PlayScopeMonoBehaviour _driver;

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true;
            _environment = new SdkTestEnvironment();
            _environment.Sender.Status = 500;
            typeof(PlayScopeRuntime).GetField("_disabled", BindingFlags.NonPublic | BindingFlags.Static)
                .SetValue(null, false);
            PlayScopeRuntime.Initialize(new PlayScopeContext
            {
                SdkKey = "test-key",
                AnrDetectionEnabled = false,
                AutoCaptureUnityLogs = false,
            });
            _environment.Clock.Advance(TimeSpan.FromSeconds(1));
            _queue = new EventQueue();
            _watchdog = new AnrWatchdog(new EventPipeline(_queue), 2000);
            SetRuntimeWatchdog(_watchdog);
            _watchdog.RecordHeartbeat();
            _driverObject = new GameObject("probe");
            _driver = _driverObject.AddComponent<PlayScopeMonoBehaviour>();
            typeof(PlayScopeMonoBehaviour).GetField("_platform", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(_driver, RuntimePlatform.Android);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_driverObject);
            PlayScopeRuntime.Shutdown();
            _environment.Dispose();
        }

        [Test]
        public void Ac1_HangAfterTheLaunchCall_IsReported()
        {
            Pause(false);
            Hang(6);
            CollectionAssert.AreEqual(new[] { "anr" }, Types(Drain()));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Ac1_HangAfterAReturn_IsReported(bool focusFirst)
        {
            Focus(false);
            Pause(true);
            Advance(30);
            if (focusFirst)
            {
                Focus(true);
                Pause(false);
            }
            else
            {
                Pause(false);
                Focus(true);
            }
            Hang(6);
            CollectionAssert.AreEqual(new[] { "anr" }, Types(Drain()));
        }

        [Test]
        public void Ac2_HangOpenWhenTheGameLeaves_HasItsOwnLength()
        {
            Hang(6);
            Pause(true);
            Advance(60);
            Pause(false);
            Tick();
            var events = Drain();
            CollectionAssert.AreEqual(new[] { "anr", "anr_recovered" }, Types(events));
            Assert.AreEqual(6000, Number(events[1], "total_stuck_ms"));
        }

        [Test]
        public void Ac3_OverlappingTicks_ReportOneRecovery()
        {
            Hang(6);
            _watchdog.RecordHeartbeat();
            using var gate = new ManualResetEventSlim();
            using var inside = new ManualResetEventSlim();
            PlayScopeRuntime.Clock = new GateClock(_environment.Clock, inside, gate);
            var first = new Thread(Tick) { Name = GATED };
            var second = new Thread(Tick);
            first.Start();
            Assert.IsTrue(inside.Wait(5000), "the first tick wrote nothing");
            second.Start();
            second.Join(2000);
            gate.Set();
            first.Join();
            second.Join();
            PlayScopeRuntime.Clock = _environment.Clock;
            CollectionAssert.AreEqual(new[] { "anr", "anr_recovered" }, Types(Drain()));
        }

        [Test]
        public void Ac4_FocusBackBeforeThePauseEnds_BackgroundIsNotAHang()
        {
            Focus(false);
            Pause(true);
            Focus(true);
            Advance(60);
            Tick();
            CollectionAssert.IsEmpty(Types(Drain()));
        }

        [Test]
        public void Ac5_FocusLostAndTheGameRuns_HangIsReported()
        {
            Focus(false);
            _watchdog.RecordHeartbeat();
            Hang(6);
            CollectionAssert.AreEqual(new[] { "anr" }, Types(Drain()));
        }

        private void Advance(int seconds)
        {
            _environment.Clock.Advance(TimeSpan.FromSeconds(seconds));
        }

        private void Hang(int seconds)
        {
            Advance(seconds);
            Tick();
        }

        private void Tick()
        {
            typeof(AnrWatchdog).GetMethod("TimerTick", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(_watchdog, new object[] { null });
        }

        private void Pause(bool isPaused)
        {
            Call("OnApplicationPause", isPaused);
        }

        private void Focus(bool hasFocus)
        {
            Call("OnFocusChanged", hasFocus);
        }

        private void Call(string callback, bool argument)
        {
            typeof(PlayScopeMonoBehaviour).GetMethod(callback, BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(_driver, new object[] { argument });
        }

        private List<EventRecord> Drain()
        {
            var records = new List<EventRecord>();
            _queue.DrainAll(records);
            return records;
        }

        private static string[] Types(List<EventRecord> records)
        {
            return records.ConvertAll(record => record.EventType).ToArray();
        }

        private static long Number(EventRecord record, string key)
        {
            return long.Parse(Regex.Match(record.MetadataJson, "\"" + key + "\":(\\d+)").Groups[1].Value);
        }

        private static void SetRuntimeWatchdog(AnrWatchdog watchdog)
        {
            typeof(PlayScopeRuntime).GetProperty("AnrWatchdog", BindingFlags.NonPublic | BindingFlags.Static)
                .SetValue(null, watchdog);
        }

        // Holds the first thread that stamps a record, so a second tick runs while the first is still inside.
        private sealed class GateClock : ISdkClock
        {
            private readonly ISdkClock _inner;
            private readonly ManualResetEventSlim _inside;
            private readonly ManualResetEventSlim _gate;
            private int _held;

            internal GateClock(ISdkClock inner, ManualResetEventSlim inside, ManualResetEventSlim gate)
            {
                _inner = inner;
                _inside = inside;
                _gate = gate;
            }

            public long Timestamp => _inner.Timestamp;

            public DateTime UtcNow
            {
                get
                {
                    if (Thread.CurrentThread.Name == GATED &&
                        Interlocked.Exchange(ref _held, 1) == 0)
                    {
                        _inside.Set();
                        _gate.Wait(10000);
                    }
                    return _inner.UtcNow;
                }
            }
        }
    }
}
```

## Cause

One boolean, `_suspended`, is written by three callers that know different things, and the open hang is not part of it.

- **Point 1, fixed.** `FlushOnPause` suspends (`PlayScopeRuntime.cs:872`); `OnApplicationPause(false)` now calls
  `Resume()` after it (`PlayScopeMonoBehaviour.cs:201-205`), also when `RecordLifecycle` returns early
  (`PlayScopeRuntime.cs:888`). Proven by the green tests.
- **AC5, proven.** `OnFocusChanged(false)` calls `FlushOnPause` (`PlayScopeMonoBehaviour.cs:232-235`), which suspends.
  Nothing resumes until the focus returns, though off WebGL the SDK already treats a lost focus as "still in front"
  (`PlayScopeMonoBehaviour.cs:240-247`).
- **AC4, proven as a call order.** `OnFocusChanged(true)` resumes whatever the pause state is
  (`PlayScopeMonoBehaviour.cs:236-239`). After pause(true), focus(true) the watchdog samples a game that has no frames.
- **Point 2, proven.** `Suspend` only sets the flag (`AnrWatchdog.cs:82`) and `Resume` moves the heartbeat to now
  (`AnrWatchdog.cs:88-93`); `_inAnr` and `_stallStartStopwatchTicks` stay. The next tick computes the length as
  new heartbeat minus stall start (`AnrWatchdog.cs:122`), so the whole background is inside it.
- **Point 3.** `TimerTick` (`AnrWatchdog.cs:97-136`) has no lock, and a `System.Threading.Timer` callback can start
  while the previous one still runs. Recovery: `_inAnr` is cleared only after the event is enqueued
  (`AnrWatchdog.cs:124-125`), so a second tick enqueues it again (proven). Entry: check at `:108`, set at `:110` and
  `:115` are not atomic (read in the code; the window is too short to force in a test).

## Same defect elsewhere

None. Searched `Runtime/` for `new Timer(`, `System.Timers` and `Suspend()`: the watchdog holds the only timer, and
its only callers are `PlayScopeRuntime.cs:872` and `:957`.

## Acceptance criteria

- AC1. A hang of 6 seconds right after the launch, and one after a return from the background, are both reported.
- AC2. A hang during which the game went to the background is reported with its own length only.
- AC3. One hang is one `anr` and at most one `anr_recovered`.
- AC4. The time in the background is never reported as a hang, in whatever order the pause and focus calls come.
- AC5. Losing the focus alone, with the keyboard for example, does not switch the watchdog off while the game keeps
  running.

## Design

**The watchdog (`AnrWatchdog`)**

- One private lock around the body of `TimerTick`, `Suspend` and `Resume`. `RecordHeartbeat` stays lock-free: it runs
  every frame. The lock is held only for arithmetic and one enqueue. The `_suspended` check moves inside it (else a
  tick already past `AnrWatchdog.cs:99` reports after `Suspend`), and `Stop` sets a stopped flag under it, since
  `Timer.Dispose` does not wait for a running tick.
- `Suspend`: does nothing when already suspended. With a hang open it closes it there: emits `anr_recovered` and clears
  the hang. The hang ends at the last heartbeat when one landed after the stall began, else now (a queued pause
  callback runs after the hang and before the next `Update`). The flag is set before the enqueue, and neither method
  lets an exception out, so the flush that follows always runs.
- `Resume`: as today, moves the heartbeat to now, suspended or not: a focus that comes back after the machine slept
  keeps hiding that gap. An open hang then ends at this moment on the next tick.
- The entry and recovery flags are one state; `_entryEventEmitted` duplicates `_inAnr` and goes.

**Who switches it (`PlayScopeMonoBehaviour`, the only owner)**

- Two fields: paused (from `OnApplicationPause`) and unfocused (from `OnFocusChanged`). After either callback:
  suspended when `paused || (unfocused && stopsWithoutFocus)`, else resumed.
- `stopsWithoutFocus`: WebGL, or a desktop platform with `Application.runInBackground == false`. On a phone the pause
  callback says when the frames stop, so focus alone changes nothing (AC5), and focus(true) during a pause does not
  resume (AC4).
- Switch before `FlushOnPause`, so the closing `anr_recovered` is in what the flush writes and the flush time is not
  part of the hang.
- Remove the `Suspend` from `FlushOnPause` (`PlayScopeRuntime.cs:869-872`) and the `Suspend`/`Resume` from
  `RecordLifecycle` (`:955-958`); fix the comments that describe them.

A desktop game that does not run in the background stops its loop on a lost focus; whether Unity also sends a pause
there is not proven, which is why focus still counts in that case. Such a game that starts unfocused and gets no
callback stays watched, as today.

Add a line to `Documentation/changelog.md`: hangs are detected while the keyboard or a dialog holds the focus, a hang
cut short by the background is reported with its own length, and no hang is reported twice. It promises nothing for
WebGL, where the timer is not proven to fire at all.

## Units

1. `AnrWatchdog`: lock, closing the open hang in `Suspend`, no-op `Resume`; tests Ac2, Ac3.
2. Driver as the only owner; tests Ac4, Ac5, Ac1 and the desktop case; changelog.

## Unchanged

- `anr` and `anr_recovered` names and metadata keys (no wire change).
- The flush on pause and on a lost focus: `SessionEndTruthTests.Ac3_FocusLost_WritesWhatWasCollected`.
- Lifecycle records and rotation: `SessionEndTruthTests`, `RotationGateResetTests`.
- No watchdog in the Editor outside batch mode, and none when the game opts out.

## Verification

| Criterion | Test |
|---|---|
| AC1 | `Ac1_HangAfterTheLaunchCall_IsReported`, `Ac1_HangAfterAReturn_IsReported` |
| AC2 | `Ac2_HangOpenWhenTheGameLeaves_HasItsOwnLength` |
| AC3 | `Ac3_OverlappingTicks_ReportOneRecovery` |
| AC4 | `Ac4_FocusBackBeforeThePauseEnds_BackgroundIsNotAHang` |
| AC5 | `Ac5_FocusLostAndTheGameRuns_HangIsReported` |

The build adds one test for the desktop case: platform `WindowsPlayer`, `Application.runInBackground = false` (put
back in teardown), focus lost, 60 s, tick: no `anr`.
And one for the other end of an open hang: 6 s, tick, 0.3 s, heartbeat, 0.1 s, pause: `total_stuck_ms` is 6300.

## Left for a person

- On an emulator or phone with Unity 6.3: the order of pause and focus calls at launch and on return. The design does
  not depend on the order.
- On a device: that frames keep running while the keyboard or a system overlay holds the focus without a pause.
- A hang during which the system froze the process before Unity could deliver the pause: the callbacks come only after
  the return, so managed code cannot separate the background time (hypothesis; a device shows it).
- iOS: that a resign-active delivers a pause, not only a lost focus (ps-82).

## Out of scope

- A hang that ends in a kill (ps-22). iOS.
- Two hangs less than one timer period apart are counted as one (read in the code, `AnrWatchdog.cs:108-129`).
