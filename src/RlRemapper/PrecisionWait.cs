using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RlRemapper;

/// <summary>
/// Waits until a Stopwatch deadline with sub-millisecond accuracy while using little CPU:
/// it sleeps on a Windows high-resolution waitable timer for most of the wait, then spins
/// only for the final moment. Falls back to spinning if the timer is unavailable.
/// </summary>
internal sealed class PrecisionWait : IDisposable
{
    const uint CREATE_WAITABLE_TIMER_HIGH_RESOLUTION = 0x2, TIMER_ALL_ACCESS = 0x1F0003;
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateWaitableTimerExW(IntPtr attributes, string? name, uint flags, uint access);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetWaitableTimer(IntPtr timer, ref long dueTime, int period, IntPtr completion, IntPtr arg, bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    /// <summary>How early to wake before the deadline, then spin. Covers timer wake-up jitter.</summary>
    public static long SpinMargin = Stopwatch.Frequency * 6 / 10_000; // 0.6 ms: measured to keep 99% of polls within ~1 µs
    readonly IntPtr timer = CreateWaitableTimerExW(IntPtr.Zero, null, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
    public bool HighResolution => timer != IntPtr.Zero;

    public void Until(Stopwatch clock, long deadline, CancellationToken token)
    {
        long sleep = deadline - clock.ElapsedTicks - SpinMargin;
        if (timer != IntPtr.Zero && sleep > 0)
        {
            long due = -(sleep * 10_000_000 / Stopwatch.Frequency); // negative = relative, 100 ns units
            if (due < 0 && SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
                WaitForSingleObject(timer, 50);
        }
        while (clock.ElapsedTicks < deadline && !token.IsCancellationRequested) Thread.SpinWait(16);
    }

    public void Dispose() { if (timer != IntPtr.Zero) CloseHandle(timer); }
}
