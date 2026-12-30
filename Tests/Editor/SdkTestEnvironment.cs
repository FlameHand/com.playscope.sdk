using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using PlayScopeSdk.Internal;
using PlayScopeSdk.Storage;

namespace PlayScopeSdk.Tests.Editor
{
    /// <summary>
    /// A storage folder, a clock and a sender of its own for one test, so it never touches what the SDK really keeps
    /// on this machine, waits for real time or goes to the network.
    /// </summary>
    internal sealed class SdkTestEnvironment : IDisposable
    {
        private readonly string _folder;
        private readonly ISdkClock _clockBefore;
        private readonly IUploadSender _senderBefore;

        internal ManualClock Clock { get; } = new ManualClock();
        internal RecordingSender Sender { get; } = new RecordingSender();

        internal SdkTestEnvironment()
        {
            _folder = Path.Combine(Path.GetTempPath(), "playscope-test-" + Guid.NewGuid().ToString("N"));
            PlayScopeDirectory.UseRoot(Path.GetFullPath(_folder));
            PlayScopeDirectory.EnsureRootDirectories();
            _clockBefore = PlayScopeRuntime.Clock;
            _senderBefore = PlayScopeRuntime.Sender;
            PlayScopeRuntime.Clock = Clock;
            PlayScopeRuntime.Sender = Sender;
        }

        public void Dispose()
        {
            PlayScopeRuntime.Clock = _clockBefore;
            PlayScopeRuntime.Sender = _senderBefore;
            PlayScopeDirectory.UseRoot(null);
            Directory.Delete(_folder, true);
        }

        /// <summary>Stands still until the test moves it.</summary>
        internal sealed class ManualClock : ISdkClock
        {
            public DateTime UtcNow { get; private set; } = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            public long Timestamp { get; private set; }

            internal void Advance(TimeSpan by)
            {
                UtcNow += by;
                Timestamp += (long)(by.TotalSeconds * Stopwatch.Frequency);
            }
        }

        internal sealed class RecordingSender : IUploadSender
        {
            internal int Status { get; set; } = 200;
            internal int Calls { get; private set; }

            public UniTask<(int Status, string Body)> SendAsync(
                string url, byte[] gzipBody, string sdkKey, CancellationToken token)
            {
                Calls++;
                return UniTask.FromResult((Status, string.Empty));
            }
        }
    }
}
