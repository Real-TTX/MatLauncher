using MatLauncher.Core.Models;
using MatLauncher.Core.Platform;

namespace MatLauncher.Core.Business;

/// <summary>
/// The install options of the apps the launcher installs (SETUP-08 of MatDesign). An app whose update manifest carries the
/// block <c>"installer"</c> says what its setup offers; before its first install the launcher asks the same questions (the UI
/// gets them from <see cref="AppService.InstallOptionsOf"/>) and passes the answers on the command line of the contract:
/// <list type="bullet">
/// <item>Windows: <c>&lt;App&gt;Setup.exe --quiet --desktop-shortcut=yes|no --autostart=yes|no --automatic-updates=yes|no
/// --file-types=.a,.b|none [--start]</c> (<c>--start</c> when it starts at sign-in, so it runs right away).</item>
/// <item>Windows MSI: after installation <c>&lt;App&gt;.exe --configure …</c> with the options advertised by this build.</item>
/// <item>macOS: after the bundle was copied <c>&lt;App&gt;.app/Contents/MacOS/&lt;App&gt; --configure …</c>.</item>
/// </list>
/// Apps without the block (older builds, apps of single GitHub releases) are installed with <see cref="ThixApp.WindowsQuietInstallArguments"/>
/// (e.g. "--update"). An update asks nothing, the app keeps its choices: "--quiet" alone, so its setup does not start it (on macOS nothing is called).
/// </summary>
public static class AppInstallOptions
{
    /// <summary>
    /// What the launcher asks on this system: the offered options of <paramref name="config"/> without those that do not apply
    /// here (the desktop shortcut is a Windows thing). Null when nothing is left to ask.
    /// </summary>
    public static InstallerConfig? ForThisSystem(InstallerConfig config)
    {
        var offered = OperatingSystem.IsWindows() ? config : config with { DesktopShortcut = null };
        return offered is { DesktopShortcut: null, Autostart: null, AutomaticUpdates: null, MinimizeToTray: null, FileTypes.Count: 0 } ? null : offered;
    }

    /// <summary>
    /// How the platform runs the package of <paramref name="app"/>: <paramref name="installer"/> is the block of its manifest
    /// (null: the app does not know the contract), <paramref name="choices"/> the answers of the user (null or a value of null:
    /// the default of the block). Only options the app offers are passed – it refuses any other with exit code 2.
    /// </summary>
    public static AppSetupCommand SetupFor(ThixApp app, InstallerConfig? installer, InstallChoices? choices, bool isUpdate)
    {
        var legacy = app.WindowsMsiUpgradeCode.HasValue
            ? new AppSetupCommand([], WindowsQuiet: true)
            : new AppSetupCommand(CommandLine.Arguments(app.WindowsQuietInstallArguments), app.WindowsQuietInstallArguments is not null);
        if (isUpdate)
        {
            // "--update" starts the app afterwards, also one that was closed. "--quiet" over an installed app keeps its choices just the same and
            // starts nothing: the launcher starts it again as it was. (A personal app says with its block that it knows the contract.)
            return legacy.WindowsArguments is [InstallerOptions.UpdateArgument] && (installer is not null || !app.IsPersonal)
                ? legacy with { WindowsArguments = [InstallerOptions.QuietArgument] }
                : legacy;
        }

        if (installer is null)
        {
            return legacy;
        }

        var wanted = Offered(choices ?? new InstallChoices(), installer).Over(InstallerOptions.DefaultsOf(installer));
        var mac = new List<string> { InstallerOptions.ConfigureArgument };
        mac.AddRange(InstallerOptions.ToArguments(wanted with { DesktopShortcut = null }));
        if (app.WindowsMsiUpgradeCode.HasValue)
        {
            var options = InstallerOptions.ToArguments(wanted);
            return new AppSetupCommand([], WindowsQuiet: true, mac.Count > 1 ? mac : null,
                options.Count > 0 ? [InstallerOptions.ConfigureArgument, .. options] : null);
        }

        var windows = new List<string> { InstallerOptions.QuietArgument };
        windows.AddRange(InstallerOptions.ToArguments(wanted));
        if (wanted.Autostart == true)
        {
            windows.Add(InstallerOptions.StartArgument);
        }

        return new AppSetupCommand(windows, WindowsQuiet: true, mac);
    }

    /// <summary>Only what <paramref name="installer"/> offers; file types by the spelling of the block, each once.</summary>
    private static InstallChoices Offered(InstallChoices choices, InstallerConfig installer) => new(
        installer.DesktopShortcut is null ? null : choices.DesktopShortcut,
        installer.Autostart is null ? null : choices.Autostart,
        installer.AutomaticUpdates is null ? null : choices.AutomaticUpdates,
        installer.FileTypes.Count == 0 || choices.FileTypes is null
            ? null
            : installer.FileTypes
                .Where(type => choices.FileTypes.Any(wanted => Same(wanted, type.Extension)))
                .Select(type => type.Extension)
                .ToList(),
        installer.MinimizeToTray is null ? null : choices.MinimizeToTray);

    private static bool Same(string wanted, string extension) =>
        string.Equals(wanted.StartsWith('.') ? wanted : "." + wanted, extension, StringComparison.OrdinalIgnoreCase);
}
