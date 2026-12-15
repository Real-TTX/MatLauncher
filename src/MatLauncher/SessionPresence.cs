using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MatLauncher;

/// <summary>
/// Whether anybody can see MatLauncher's window now: the Windows session it runs in is connected and not locked. A remote desktop
/// session that is disconnected (or a locked one) leaves the window to nobody, and Windows then lets its threads wait for minutes
/// (pc-terminal, 13. – 15.12.2026: every hang report lay in a time the remote desktop session was disconnected, and ended when it
/// came back) – the watchdog writes no report for such a time (<see cref="Excuses"/>).
/// </summary>
internal static class SessionPresence
{
    /// <summary>A session that was away this shortly before a hang began still excuses it: coming back redraws everything.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(30);

    private const int WtsSessionInfoEx = 25;
    private const int WtsActive = 0;
    private const int WtsSessionStateLock = 0;
    private static readonly IntPtr CurrentServer = IntPtr.Zero;
    private const int CurrentSession = -1;

    /// <summary>True when the session is disconnected or locked; false when it is there or nothing is known (other systems, a failed call).</summary>
    public static bool IsAway()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            if (!WTSQuerySessionInformationW(CurrentServer, CurrentSession, WtsSessionInfoEx, out var buffer, out var bytes) || buffer == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                // WTSINFOEXW: Level, then (8-byte aligned: the level holds LARGE_INTEGERs) WTSINFOEX_LEVEL1_W: SessionId,
                // SessionState, SessionFlags, … – read on pc-terminal 15.12.2026: 1, 0, 2 (id), 0 (WTSActive), 1 (unlocked)
                if (bytes < 20)
                {
                    return false;
                }

                var state = Marshal.ReadInt32(buffer, 12);
                var flags = Marshal.ReadInt32(buffer, 16);
                return state != WtsActive || flags == WtsSessionStateLock;
            }
            finally
            {
                WTSFreeMemory(buffer);
            }
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether a hang that began at <paramref name="since"/> (time stamps of <see cref="Stopwatch.GetTimestamp"/>) is excused: the session was
    /// away at <paramref name="lastAway"/>, which is after the hang began or less than <see cref="Grace"/> before it.
    /// </summary>
    public static bool Excuses(long? lastAway, long since) =>
        lastAway is { } away && (away >= since || Stopwatch.GetElapsedTime(away, since) <= Grace);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQuerySessionInformationW(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytesReturned);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);
}
