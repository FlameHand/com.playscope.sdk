using System;
using System.IO;
using System.Threading;
using NUnit.Framework;
using PlayScopeSdk.Core.Session;
using PlayScopeSdk.Internal;
using PlayScopeSdk.Storage;

namespace PlayScopeSdk.Tests.Editor
{
    public class UploaderWorkerTests
    {
        private SdkTestEnvironment _environment;
        private UploaderWorker _uploader;
        private UploadQueue _queue;
        private string _chunk;

        [SetUp]
        public void QueueOneChunk()
        {
            _environment = new SdkTestEnvironment();
            var session = new SessionInfo("0123456789abcdef", _environment.Clock.UtcNow, "0.0.0");
            _queue = new UploadQueue();
            _uploader = new UploaderWorker(
                new PlayScopeContext { SdkKey = "test-key" }, session, _queue, _environment.Sender);
            _chunk = Path.Combine(PlayScopeDirectory.UploadQueue, $"chunk_{session.SessionShortId}_1.jsonl");
            File.WriteAllText(_chunk, "{\"record_type\":\"event\"}\n");
            _queue.Enqueue(_chunk);
        }

        [TearDown]
        public void Restore()
        {
            _environment.Dispose();
        }

        [Test]
        public void ServerBusy_ChunkIsKept_AndSentAgainOnlyAfterTheWait()
        {
            _environment.Sender.Status = 503;
            RunPass();

            RunPass();
            Assert.AreEqual(1, _environment.Sender.Calls, "sent again without waiting");
            Assert.IsTrue(File.Exists(_chunk), "the recording was dropped");

            // The first wait is 5 s, give or take 20 %.
            _environment.Clock.Advance(TimeSpan.FromSeconds(7));
            RunPass();
            Assert.AreEqual(2, _environment.Sender.Calls, "not sent again after the wait");
        }

        [Test]
        public void ChunkFailingForSevenDays_GoesToDeadLetter_AndIsNotSent()
        {
            _environment.Sender.Status = 503;
            RunPass();

            _environment.Clock.Advance(TimeSpan.FromDays(7));
            RunPass();

            Assert.AreEqual(1, _environment.Sender.Calls);
            Assert.IsFalse(File.Exists(_chunk));
            Assert.IsTrue(File.Exists(Path.Combine(PlayScopeDirectory.DeadLetter, Path.GetFileName(_chunk))));
        }

        // The test's sender answers at once, so the pass is over when the call returns.
        private void RunPass()
        {
            _uploader.ProcessQueueAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
    }
}
