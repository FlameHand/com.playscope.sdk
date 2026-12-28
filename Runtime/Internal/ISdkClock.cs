using System;

namespace PlayScopeSdk.Internal
{
    internal interface ISdkClock
    {
        /// <summary>Wall time, for stamps.</summary>
        DateTime UtcNow { get; }

        /// <summary>Monotonic ticks of <see cref="System.Diagnostics.Stopwatch"/>, for durations.</summary>
        long Timestamp { get; }
    }
}
