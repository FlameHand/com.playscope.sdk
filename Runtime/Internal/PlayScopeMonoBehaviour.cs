using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PlayScopeSdk.Internal
{
    internal sealed class PlayScopeMonoBehaviour : MonoBehaviour
    {
        private MetricsSampler _sampler;
        // Warn-once for the per-frame backstop — a component faulting every tick
        // would otherwise spam a warning per frame for the rest of the session.
        private bool _updateFaultWarned;
        // Decides which of Unity's pause and focus callbacks mean that the game went to the background.
        private RuntimePlatform _platform;
        // What Unity last said about the game, for the hang watchdog. The calls come in no order to rely on.
        private bool _paused;
        private bool _unfocused;

        private void Awake()
        {
            try
            {
                _platform = Application.platform;
                Application.focusChanged += OnFocusChanged;
            }
            catch (Exception ex)
            {
                PlayScopeLog.Warning("PlayScopeMonoBehaviour.Awake failed", ex);
            }
        }

        private void Update()
        {
            try
            {
                // Rotation runs here the tick after the flag was set. PerformRotation
                // destroys this GameObject, so we MUST return immediately — further
                // code would run against a half-destroyed sampler / pipeline.
                if (PlayScopeRuntime.ConsumePendingRotation())
                {
                    PlayScopeRuntime.PerformRotation();
                    return;
                }

                if (PlayScopeRuntime.Pipeline != null && _sampler == null)
                {
                    _sampler = new MetricsSampler(PlayScopeRuntime.Pipeline);
                }
                if (PlayScopeRuntime.Pipeline == null)
                {
                    _sampler = null;
                }
                // First Update == "player can see the game" (runtime guards once-only).
                PlayScopeRuntime.EmitFirstFrameRenderedOnce();
                PollFirstInputLatency();
                // null-conditional skips when the watchdog is disabled (Editor / opted out).
                PlayScopeRuntime.AnrWatchdog?.RecordHeartbeat();
                _sampler?.Tick();
                // Drive all window timers off the same frame pulse — no worker thread.
                PlayScopeRuntime.StatePatchCoalescer.TickAndMaybeFlush();
                PlayScopeRuntime.SessionDataCoalescer.TickAndMaybeFlush();
                PlayScopeRuntime.LogDedupBuffer?.TickAndMaybeFlush();
                SceneLoadProgressTracker.TickAndMaybeSample();
            }
            catch (Exception ex)
            {
                if (!_updateFaultWarned)
                {
                    _updateFaultWarned = true;
                    PlayScopeLog.Warning("PlayScopeMonoBehaviour.Update failed (warn-once per driver lifetime)", ex);
                }
            }
        }

        /// <summary>
        /// Resets the sampler if it exists. No-op before the first frame (the
        /// lazily-created sampler gets fresh sentinels from field initializers).
        /// </summary>
        internal void ResetSamplerForNewSession()
        {
            _sampler?.ResetForNewSession();
        }

        /// <summary>Flushes the sampler's open windows. No-op before the first frame.</summary>
        internal void FlushSamplerPending()
        {
            _sampler?.FlushPending();
        }

        // Branches on Unity's input-backend defines (legacy / new / Both).
        // Precedence touch > mouse > key > gamepad keeps input_kind stable when
        // multiple sources fire the same frame (mouse-down also registers a touch
        // on some emulators).
        private static void PollFirstInputLatency()
        {
            // Fast-path out before touching any Input API once the event fired.
            if (!PlayScopeRuntime.IsInitialized) return;
            if (PlayScopeRuntime.HasEmittedFirstInputLatency) return;

            string kind = null;

#if ENABLE_LEGACY_INPUT_MANAGER
            kind = PollLegacyInput();
#endif
#if ENABLE_INPUT_SYSTEM
            if (kind == null) kind = PollNewInputSystem();
#endif

            if (kind != null)
                PlayScopeRuntime.EmitFirstInputLatencyIfFired(kind);
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        private static string PollLegacyInput()
        {
            try
            {
                if (Input.touchCount > 0) return "touch";
            }
            catch { /* some platforms throw if touch is disabled */ }

            if (Input.GetMouseButtonDown(0) ||
                Input.GetMouseButtonDown(1) ||
                Input.GetMouseButtonDown(2))
                return "mouse";

            if (Input.anyKeyDown) return "key_or_gamepad";

            return null;
        }
#endif

#if ENABLE_INPUT_SYSTEM
        private static string PollNewInputSystem()
        {
            // Touch — Touchscreen.current is null on non-touch devices.
            var touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.wasPressedThisFrame)
                return "touch";

            // Mouse — any of the three standard buttons going from up→down.
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame ||
                                  mouse.rightButton.wasPressedThisFrame ||
                                  mouse.middleButton.wasPressedThisFrame))
                return "mouse";

            // Keyboard — anyKey edge.
            var kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame)
                return "key_or_gamepad";

            // Gamepad — walk a handful of common buttons. Cheap and
            // covers the controllers that report through Gamepad.current.
            var pad = Gamepad.current;
            if (pad != null && (pad.buttonSouth.wasPressedThisFrame ||
                                pad.buttonNorth.wasPressedThisFrame ||
                                pad.buttonEast.wasPressedThisFrame ||
                                pad.buttonWest.wasPressedThisFrame ||
                                pad.startButton.wasPressedThisFrame ||
                                pad.selectButton.wasPressedThisFrame ||
                                pad.leftShoulder.wasPressedThisFrame ||
                                pad.rightShoulder.wasPressedThisFrame))
                return "key_or_gamepad";

            return null;
        }
#endif

        // A desktop window that is minimised or not in front is not in the background: the player has not left
        // the game, and a death there is not a kill by the system.
        private static bool IsDesktop(RuntimePlatform platform)
        {
            switch (platform)
            {
                case RuntimePlatform.WindowsPlayer:
                case RuntimePlatform.OSXPlayer:
                case RuntimePlatform.LinuxPlayer:
                case RuntimePlatform.WindowsServer:
                case RuntimePlatform.OSXServer:
                case RuntimePlatform.LinuxServer:
                case RuntimePlatform.WindowsEditor:
                case RuntimePlatform.OSXEditor:
                case RuntimePlatform.LinuxEditor:
                    return true;
                default:
                    return false;
            }
        }

        private void OnApplicationPause(bool isPaused)
        {
            try
            {
                _paused = isPaused;
                // Before the flush: it writes the end of an open hang, and its own time is not part of one.
                SwitchWatchdog();
                PlayScopeRuntime.FlushOnPause();
                if (!IsDesktop(_platform))
                {
                    PlayScopeRuntime.RecordLifecycle(isPaused
                        ? LifecycleTransition.BackgroundStart
                        : LifecycleTransition.Foreground);
                }
            }
            catch (Exception ex)
            {
                PlayScopeLog.Warning("PlayScopeMonoBehaviour.OnApplicationPause failed", ex);
            }
        }

        private void OnApplicationQuit()
        {
            try
            {
                PlayScopeRuntime.Shutdown();
                _sampler = null;
            }
            catch (Exception ex)
            {
                PlayScopeLog.Warning("PlayScopeMonoBehaviour.OnApplicationQuit failed", ex);
            }
        }

        // Application.focusChanged is a multicast delegate shared with the host
        // game — an exception escaping here aborts the game's own subscribers.
        private void OnFocusChanged(bool hasFocus)
        {
            try
            {
                _unfocused = !hasFocus;
                SwitchWatchdog();
                if (!hasFocus)
                {
                    PlayScopeRuntime.FlushOnPause();
                }
                // The keyboard or a system dialog takes the focus while the game stays in front. A browser tab
                // is the exception: there a lost focus is how the player leaves.
                if (_platform == RuntimePlatform.WebGLPlayer)
                {
                    PlayScopeRuntime.RecordLifecycle(hasFocus
                        ? LifecycleTransition.Foreground
                        : LifecycleTransition.BackgroundStart);
                }
            }
            catch (Exception ex)
            {
                PlayScopeLog.Warning("PlayScopeMonoBehaviour.OnFocusChanged failed", ex);
            }
        }

        // The only place that switches the watchdog off and on: it is off while the game has no frames. A lost focus
        // alone stops them only in a browser tab and in a desktop game that does not run in the background.
        private void SwitchWatchdog()
        {
            var watchdog = PlayScopeRuntime.AnrWatchdog;
            if (watchdog == null)
            {
                return;
            }
            var stopsWithoutFocus = _platform == RuntimePlatform.WebGLPlayer ||
                                    (IsDesktop(_platform) && !Application.runInBackground);
            if (_paused || (_unfocused && stopsWithoutFocus))
            {
                watchdog.Suspend();
            }
            else
            {
                watchdog.Resume();
            }
        }

        private void OnDestroy()
        {
            try
            {
                Application.focusChanged -= OnFocusChanged;
            }
            catch (Exception ex)
            {
                PlayScopeLog.Warning("PlayScopeMonoBehaviour.OnDestroy failed", ex);
            }
        }
    }
}
