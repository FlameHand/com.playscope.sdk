using System;
using System.IO;
using PlayScopeSdk.Storage;

namespace PlayScopeSdk.Tests.Editor
{
    /// <summary>
    /// A storage folder of its own for one test, so it never touches what the SDK really keeps on this machine.
    /// </summary>
    internal sealed class SdkTestEnvironment : IDisposable
    {
        private readonly string _folder;

        internal SdkTestEnvironment()
        {
            _folder = Path.Combine(Path.GetTempPath(), "playscope-test-" + Guid.NewGuid().ToString("N"));
            PlayScopeDirectory.UseRoot(Path.GetFullPath(_folder));
            PlayScopeDirectory.EnsureRootDirectories();
        }

        public void Dispose()
        {
            PlayScopeDirectory.UseRoot(null);
            Directory.Delete(_folder, true);
        }
    }
}
