using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MatLauncher.Core.Platform.Windows;

/// <summary>Whether a running program has a window somebody works with, or only waits in the tray.</summary>
[SupportedOSPlatform("windows")]
internal static class AppWindows
{
    private const int ExtendedStyle = -20;
    private const int ToolWindow = 0x00000080;
    private const int NoActivate = 0x08000000;

    private delegate bool WindowCallback(nint window, nint parameter);

    /// <summary>
    /// One of the processes has a visible top-level window (a minimised one is visible, a window hidden in the tray is not). Windows that only
    /// lie on the desktop – ThixBar's widgets in the taskbar: tool windows, windows that never take the focus – count only while they have it.
    /// </summary>
    public static bool HasWindow(IReadOnlySet<uint> processes)
    {
        var foreground = GetForegroundWindow();
        var found = false;
        EnumWindows((window, parameter) =>
        {
            _ = GetWindowThreadProcessId(window, out var process);
            found = processes.Contains(process) && IsWindowVisible(window) && !IsEmpty(window)
                    && Counts(GetWindowLongW(window, ExtendedStyle), window == foreground);
            return !found; // the first one is enough
        }, 0);
        return found;
    }

    /// <summary>The rule for a visible window: its extended style, and whether it is in front.</summary>
    internal static bool Counts(int extendedStyle, bool isForeground) => isForeground || (extendedStyle & (ToolWindow | NoActivate)) == 0;

    private static bool IsEmpty(nint window) => GetWindowRect(window, out var area) && (area.Right <= area.Left || area.Bottom <= area.Top);

    [StructLayout(LayoutKind.Sequential)]
    private struct Area
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(WindowCallback callback, nint parameter);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowLongW(nint window, int index);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out Area area);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetForegroundWindow();
}
