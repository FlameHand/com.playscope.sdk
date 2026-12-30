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
        private bool _runInBackgroundBefore;

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true;
            _runInBackgroundBefore = Application.runInBackground;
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
            SetPlatform(RuntimePlatform.Android);
        }

        [TearDown]
        public void TearDown()
        {
            Application.runInBackground = _runInBackgroundBefore;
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
        public void Ac2_HangThatEndedBeforeTheGameLeft_EndsAtItsLastHeartbeat()
        {
            Hang(6);
            _environment.Clock.Advance(TimeSpan.FromMilliseconds(300));
            _watchdog.RecordHeartbeat();
            _environment.Clock.Advance(TimeSpan.FromMilliseconds(100));
            Pause(true);
            var events = Drain();
            CollectionAssert.AreEqual(new[] { "anr", "anr_recovered" }, Types(events));
            Assert.AreEqual(6300, Number(events[1], "total_stuck_ms"));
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
        public void Ac4_DesktopGameStoppedByLostFocus_TimeAwayIsNotAHang()
        {
            SetPlatform(RuntimePlatform.WindowsPlayer);
            Application.runInBackground = false;
            Focus(false);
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

        private void SetPlatform(RuntimePlatform platform)
        {
            typeof(PlayScopeMonoBehaviour).GetField("_platform", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(_driver, platform);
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
