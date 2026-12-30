using System;
using System.Diagnostics;

namespace PlayScopeSdk.Internal
{
    internal sealed class SystemClock : ISdkClock
    {
        public DateTime UtcNow => DateTime.UtcNow;

        public long Timestamp => Stopwatch.GetTimestamp();
    }
}
