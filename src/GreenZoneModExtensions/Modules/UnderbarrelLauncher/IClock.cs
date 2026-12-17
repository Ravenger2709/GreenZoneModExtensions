using System;
using System.Diagnostics;

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    /// <summary>Clock abstraction for deterministic switch-cooldown and timestamp tests.</summary>
    public interface IClock
    {
        long MonotonicMs { get; }
        DateTime UtcNow { get; }
    }

    /// <summary>Production monotonic + UTC wall clock backed by <see cref="Stopwatch"/>.</summary>
    public sealed class SystemClock : IClock
    {
        private static readonly Stopwatch Timer = Stopwatch.StartNew();

        public long MonotonicMs => Timer.ElapsedMilliseconds;
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
