using System;
using UnityEngine;
using PlayScopeSdk.Internal;

namespace PlayScopeSdk.Storage
{
    internal static class PlayScopeDirectory
    {
        private static string _root;

        internal static string Root => _root ??= BuildRoot();

        // For tests: everything the SDK keeps goes under this folder; null is the game's own folder again.
        internal static void UseRoot(string root)
        {
            _root = root;
            StorageQuotaManager.InvalidateSizeCache();
        }

        // persistentDataPath returns forward slashes on Windows; mixing them with the
        // backslashes GetFullPath produces elsewhere breaks path containment checks.
        private static string BuildRoot()
        {
            var combined = System.IO.Path.Combine(Application.persistentDataPath, "PlayScope");
            try
            {
                return System.IO.Path.GetFullPath(combined);
            }
            catch (Exception ex)
            {
                PlayScopeLog.Warning($"PlayScopeDirectory: could not normalise root path '{combined}'", ex);
                return combined;
            }
        }

        internal static string DeviceFile =>
            System.IO.Path.Combine(Root, "device.json");

        internal static string CurrentSession =>
            System.IO.Path.Combine(Root, "current_session");

        internal static string SessionJson =>
            System.IO.Path.Combine(CurrentSession, "session.json");

        internal static string SessionLock =>
            System.IO.Path.Combine(CurrentSession, "session.lock");

        internal static string SessionHb =>
            System.IO.Path.Combine(CurrentSession, "session.hb");

        // Lifecycle state mirror — last known foreground/background state and
        // the timestamp it was entered. Persisted on every transition so that
        // SessionRecovery (next launch after an unclean shutdown) can infer
        // *why* the previous session died: was the app in the foreground
        // (likely crash / ANR) or in the background (likely user swipe-kill
        // or OS low-memory kill)?
        internal static string SessionLifecycle =>
            System.IO.Path.Combine(CurrentSession, "session.lifecycle");

        internal static string Chunks =>
            System.IO.Path.Combine(CurrentSession, "chunks");

        internal static string CurrentChunkPath =>
            System.IO.Path.Combine(Chunks, "chunk_current.jsonl");

        internal static string UploadQueue =>
            System.IO.Path.Combine(CurrentSession, "upload_queue");

        internal static string CompletedSessions =>
            System.IO.Path.Combine(Root, "completed_sessions");

        internal static string DeadLetter =>
            System.IO.Path.Combine(Root, "dead_letter");

        internal static void EnsureRootDirectories()
        {
            System.IO.Directory.CreateDirectory(Root);
            System.IO.Directory.CreateDirectory(CurrentSession);
            System.IO.Directory.CreateDirectory(Chunks);
            System.IO.Directory.CreateDirectory(UploadQueue);
            System.IO.Directory.CreateDirectory(CompletedSessions);
            System.IO.Directory.CreateDirectory(DeadLetter);
        }
    }
}
