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
    /// <summary>
    /// Writes the files a session leaves behind in each way it can end and checks what the next launch reports.
    /// </summary>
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
        public void Ac3_FocusLost_WritesWhatWasCollected()
        {
            Initialize();
            PlayScopeRuntime.Pipeline.EnqueueEvent("probe_event", metadataJson: "{}");
            Focus(false);
            CopyFiles(Root(), _copy);
            var written = Directory.GetFiles(_copy, "*.jsonl", SearchOption.AllDirectories);
            Assert.IsTrue(Array.Exists(written, file => File.ReadAllText(file).Contains("probe_event")));
        }

        [Test]
        public void Ac3_PausedOnAPhone_ThenKilled_IsABackgroundKill()
        {
            Initialize();
            Pause(RuntimePlatform.Android);
            CollectionAssert.AreEqual(new[] { "session_end/background_kill" }, NextLaunchAfterKill());
        }

        [Test]
        public void Ac3_PausedOnADesktop_ThenCrash_IsAForegroundCrash()
        {
            Initialize();
            Pause(RuntimePlatform.WindowsPlayer);
            CollectionAssert.AreEqual(new[] { "session_abnormal_end/foreground_crash" }, NextLaunchAfterKill());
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
        public void Ac5_KilledWhileTheLastWriteWaitsForTheDisk_IsANormalEnd()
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
            CollectionAssert.AreEqual(new[] { "session_end/normal" }, RecoverFrom(_copy));
        }

        [Test]
        public void Ac5_LastWriteFails_CleanExit_IsANormalEnd()
        {
            Initialize();
            var writer = Field("_writer").GetValue(null);
            var stream = typeof(WriterWorker)
                .GetField("_currentWriter", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(writer);
            ((StreamWriter)stream).Dispose();
            PlayScopeRuntime.Shutdown();
            CollectionAssert.AreEqual(new[] { "session_end/normal" }, RecoverAndReadEnds());
        }

        // The Android hook can write its mark again after the teardown removed the files.
        [Test]
        public void Ac5_CleanExit_EndAlreadyUploaded_AnOlderChunkLeft_GetsNoSecondEnd()
        {
            File.WriteAllText(PlayScopeDirectory.SessionJson, "{\"session_id\":\"aaaaaaaa-0000\"}");
            File.WriteAllText(PlayScopeDirectory.SessionLifecycle, "{\"state\":\"user_close\",\"intent\":true}");
            File.WriteAllText(Path.Combine(PlayScopeDirectory.Chunks, "chunk_aaaaaaaa_000001.jsonl"),
                Line("session_start", "{}"));
            CollectionAssert.IsEmpty(RecoverAndReadEnds());
        }

        [TestCase("session_end", "{\"reason\":\"normal\"}", "session_end/normal")]
        [TestCase("session_abnormal_end", "{\"reason\":\"unknown\"}", "session_abnormal_end/unknown")]
        public void Ac6_EndStillInTheCurrentChunk_IsTheOnlyEnd(string type, string metadata, string expected)
        {
            WriteStaleSession(Line("session_start", "{}") + Line(type, metadata));
            CollectionAssert.AreEqual(new[] { expected }, RecoverAndReadEnds());
        }

        // The process died in the middle of writing its end: that line never reaches the backend as one.
        [Test]
        public void Ac6_EndCutOffInTheCurrentChunk_IsNotAnEnd()
        {
            WriteStaleSession(Line("session_start", "{}") +
                              "{\"record_type\":\"event\",\"event_type\":\"session_end\",\"metadata\":{}");
            CollectionAssert.Contains(RecoverAndReadEnds(), "session_abnormal_end/unknown");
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
            Call("OnFocusChanged", hasFocus);
        }

        private static void Pause(RuntimePlatform platform)
        {
            Call("OnApplicationPause", true, platform);
        }

        private static void Call(string callback, bool argument, RuntimePlatform platform = RuntimePlatform.Android)
        {
            var go = new GameObject("probe");
            try
            {
                var driver = go.AddComponent<PlayScopeMonoBehaviour>();
                typeof(PlayScopeMonoBehaviour)
                    .GetField("_platform", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(driver, platform);
                typeof(PlayScopeMonoBehaviour)
                    .GetMethod(callback, BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(driver, new object[] { argument });
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static void WriteStaleSession(string currentChunk)
        {
            File.WriteAllText(PlayScopeDirectory.SessionJson, "{\"session_id\":\"aaaaaaaa-0000\"}");
            File.WriteAllText(PlayScopeDirectory.SessionLock, string.Empty);
            File.WriteAllText(PlayScopeDirectory.CurrentChunkPath, currentChunk);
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

        private static List<string> RecoverFrom(string folder)
        {
            var root = Root();
            PlayScopeDirectory.UseRoot(folder);
            try
            {
                return RecoverAndReadEnds();
            }
            finally
            {
                PlayScopeDirectory.UseRoot(root);
            }
        }

        private List<string> NextLaunchAfterKill()
        {
            CopyFiles(Root(), _copy);
            return RecoverFrom(_copy);
        }

        private static string Line(string type, string metadata)
        {
            return "{\"record_type\":\"event\",\"event_type\":\"" + type + "\",\"sequence_num\":1," +
                   "\"timestamp\":\"2026-01-01T00:00:00.000Z\",\"metadata\":" + metadata + "}\n";
        }
    }
}
