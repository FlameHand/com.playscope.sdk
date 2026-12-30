using System.Threading;
using Cysharp.Threading.Tasks;

namespace PlayScopeSdk.Internal
{
    internal interface IUploadSender
    {
        /// <summary>Posts one batch. Throws when no answer came; the uploader catches it and retries.</summary>
        UniTask<(int Status, string Body)> SendAsync(
            string url, byte[] gzipBody, string sdkKey, CancellationToken token);
    }
}
