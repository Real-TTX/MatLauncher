using Avalonia;
using Avalonia.Controls;
using MatDesktop;
using MatLauncher.Core.Infrastructure;

namespace MatLauncher;

internal static class Program
{
    /// <summary>
    /// One program for everything (App decides): the launcher and - on Windows - its setup.
    /// The application ends through "Beenden" (tray / menu bar, ⌘Q) – when its window closes only with "Anwendung ins Tray minimieren"
    /// turned off (DESK-06, TrayBehavior).
    /// </summary>
    [STAThread]
    public static int Main(string[] args)
    {
        // The writer of a hang dump, started by the launcher that hangs (ProblemReports.WriteDump): nothing else runs.
        if (args is [ProblemReports.DumpArgument, .. var dump])
        {
            return ProblemReports.WriteDumpOf(dump);
        }

        // A restart (the language of the settings): wait until the old process has ended, so this one is the first instance.
        args = MatDesktop.MatRestart.WaitForPrevious(args);

        // First of all: no error ends MatLauncher without a report (and on Windows a message box).
        var isSnapshot = args.Contains(Snapshot.Argument);
        ProblemReports.Install(showMessageBox: !args.Contains(SelfTest.Argument) && !isSnapshot);

        // The self test and the snapshots work in a fresh folder of their own (before anything reads the data folder).
        if (args.Contains(SelfTest.Argument) || isSnapshot)
        {
            Environment.SetEnvironmentVariable(AppPaths.DataDirectoryVariable,
                Path.Combine(Path.GetTempPath(), isSnapshot ? "matlauncher-snapshot" : "matlauncher-self-test", Guid.NewGuid().ToString("N")));
        }

        // The snapshots draw the windows headless: no screen, no tray, no single-instance check, no network.
        if (isSnapshot)
        {
            return Snapshot.Run(args);
        }

        // A start from the Task Scheduler runs "below normal": the window would not answer while other programs keep the
        // processors busy, and every app started from here would inherit it (ProcessPriority).
        if (ProcessPriority.EnsureNormal() is { } before)
        {
            Log.Info($"MatLauncher ran at priority {before}: raised to Normal");
        }

        // A Mac opens no window while its display sleeps (Avalonia cannot start): the start waits until somebody wakes it.
        MatDesktop.MatDisplay.WaitUntilOn(args);
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    /// <summary>Also used by the XAML previewer.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .UseMatFonts()
            // "Anwendung ins Tray minimieren" on: it starts in the menu bar only, the Dock shows it while its window is open (TrayBehavior);
            // the menu of the program has its own items in German (ausblenden, beenden …: MatAppMenu reads DisableDefaultApplicationMenuItems; no
            // UseMatAppMenu, Avalonia keeps only the last options of a type)
            .With(new MacOSPlatformOptions { ShowInDock = !Core.Business.SettingsService.Get().MinimizeToTray, DisableDefaultApplicationMenuItems = true })
            .With(new Win32PlatformOptions { OverlayPopups = true })
            .LogToTrace();
}
