using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.Networking;

namespace PlayScopeSdk.Internal
{
    internal sealed class UnityWebRequestSender : IUploadSender
    {
        private const int TIMEOUT_SECONDS = 30;

        public async UniTask<(int Status, string Body)> SendAsync(
            string url, byte[] gzipBody, string sdkKey, CancellationToken token)
        {
            using var request = new UnityWebRequest(url, "POST");
            request.uploadHandler = new UploadHandlerRaw(gzipBody);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Content-Encoding", "gzip");
            request.SetRequestHeader("Authorization", "Bearer " + sdkKey);
            request.timeout = TIMEOUT_SECONDS;

            var operation = request.SendWebRequest();
            while (!operation.isDone)
            {
                token.ThrowIfCancellationRequested();
                await UniTask.Yield();
            }

            if (request.result == UnityWebRequest.Result.ConnectionError ||
                request.result == UnityWebRequest.Result.DataProcessingError)
            {
                throw new Exception(request.error);
            }

            var body = "";
            try
            {
                body = request.downloadHandler?.text ?? "";
            }
            catch (Exception ex)
            {
                PlayScopeLog.Warning($"UnityWebRequestSender: could not read the answer's body. url={url}", ex);
            }
            return ((int)request.responseCode, body);
        }
    }
}
