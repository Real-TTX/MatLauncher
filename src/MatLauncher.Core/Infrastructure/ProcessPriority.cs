using System.ComponentModel;
using System.Diagnostics;

namespace MatLauncher.Core.Infrastructure;

/// <summary>
/// MatLauncher runs at the normal priority. Started from the Windows Task Scheduler (its default is "below normal") it inherits the
/// lower class, passes it on to its own restart after an update and to every app it starts – and while other programs keep the
/// processors busy (a build, tests) its threads get no time for tens of seconds: the window does not answer, the watchdog stands
/// still with it (14.12.2026: MatLauncher and MatDesk at "below normal", hang reports with 0.0 s CPU time during test runs).
/// A class above normal is left as it is (somebody chose it).
/// </summary>
public static class ProcessPriority
{
    /// <summary>The class to set for <paramref name="current"/>, or null when it stays.</summary>
    public static ProcessPriorityClass? Raised(ProcessPriorityClass current) =>
        current is ProcessPriorityClass.Idle or ProcessPriorityClass.BelowNormal ? ProcessPriorityClass.Normal : null;

    /// <summary>Raises this process to the normal class when it runs below it; never throws. Returns the class it ran at before when it changed it.</summary>
    public static ProcessPriorityClass? EnsureNormal()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            using var process = Process.GetCurrentProcess();
            var before = process.PriorityClass;
            if (Raised(before) is not { } normal)
            {
                return null;
            }

            process.PriorityClass = normal;
            return before;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
