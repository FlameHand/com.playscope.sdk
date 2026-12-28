using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PlayScopeSdk.Core.Session;
using PlayScopeSdk.Storage;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayScopeSdk.Tests.Editor
{
    public class DeviceIdentityTests
    {
        private SdkTestEnvironment _environment;

        [SetUp]
        public void UseOwnFolder()
        {
            _environment = new SdkTestEnvironment();
        }

        [TearDown]
        public void Restore()
        {
            _environment.Dispose();
        }

        [Test]
        public void CorruptDeviceJson_IsNotOverwritten()
        {
            // Arrange: write a corrupt device.json
            const string corrupt = "{ this is not valid json";
            File.WriteAllText(PlayScopeDirectory.DeviceFile, corrupt);
            LogAssert.Expect(LogType.Error, new Regex(@"device\.json is corrupt"));

            // Act
            var identity = DeviceIdentity.LoadOrCreate();

            // Assert: we got an in-memory id, but the file is unchanged
            Assert.NotNull(identity);
            Assert.IsTrue(identity.SdkUserId.StartsWith("sdk_usr_"));
            var onDisk = File.ReadAllText(PlayScopeDirectory.DeviceFile);
            Assert.AreEqual(corrupt, onDisk, "device.json must not be overwritten when corrupt");
        }

        [Test]
        public void MissingDeviceJson_IsCreated()
        {
            if (File.Exists(PlayScopeDirectory.DeviceFile))
                File.Delete(PlayScopeDirectory.DeviceFile);

            var identity = DeviceIdentity.LoadOrCreate();
            Assert.IsTrue(File.Exists(PlayScopeDirectory.DeviceFile));
            Assert.IsTrue(identity.SdkUserId.StartsWith("sdk_usr_"));
        }

        [Test]
        public void ExistingValidDeviceJson_IsPreserved()
        {
            var existing = "{\"sdk_user_id\":\"sdk_usr_existing\",\"created_at\":\"2026-01-01T00:00:00.000Z\"}";
            File.WriteAllText(PlayScopeDirectory.DeviceFile, existing);

            var identity = DeviceIdentity.LoadOrCreate();
            Assert.AreEqual("sdk_usr_existing", identity.SdkUserId);
            Assert.AreEqual(existing, File.ReadAllText(PlayScopeDirectory.DeviceFile));
        }
    }
}
