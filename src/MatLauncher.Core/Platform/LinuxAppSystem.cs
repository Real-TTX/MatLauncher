using System.Diagnostics;
using System.Runtime.Versioning;
using MatLauncher.Core.Business;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Core.Platform;

/// <summary>
/// Linux (docs/LINUX.md): a Thix app is a folder ~/.local/opt/&lt;program&gt; with the program, linux-app.json (id and version) and install.sh.
/// Installing and updating unpacks the package and runs its install.sh – no root, the old version stays when it fails –, a first install then
/// calls the app with "--configure" and the choices (SETUP-08). Removing runs install.sh --remove; the user data stays. A running app is never
/// ended: Linux has no way to ask a program to quit that lets it save first, so its update waits until it is closed.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class LinuxAppSystem : IAppSystem
{
    private static string Programs => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "opt");

    public bool IsSupported => true;

    public bool NeverEndsApps => true;

    public bool Offers(ThixApp app) => app.LinuxExecutable is not null;

    public InstalledApp? Detect(ThixApp app)
    {
        if (app.LinuxExecutable is not { } name)
        {
            return null;
        }

        var folder = Path.Combine(Programs, name);
        var program = Path.Combine(folder, name);
        return LinuxApp.ReadInfo(folder) is { } info && info.Id == app.Id && File.Exists(program)
            ? new InstalledApp(info.Version, folder, program)
            : null;
    }

    public async Task InstallAsync(ThixApp app, string packageFile, InstalledApp? installed, AppSetupCommand setup, IProgress<string> progress, CancellationToken cancellationToken)
    {
        if (app.LinuxExecutable is not { } name)
        {
            throw new AppSystemException(F("{0} gibt es noch nicht für Linux.", "{0} is not available for Linux yet.", app.Name));
        }

        if (installed is not null && IsRunning(app, installed))
        {
            throw new AppSystemException(F("{0} ist geöffnet. Schließe {0} zuerst.", "{0} is open. Close {0} first.", app.Name));
        }

        progress.Report(T("Paket entpacken", "Unpacking the package"));
        var work = Path.Combine(Path.GetDirectoryName(packageFile)!, "unpacked");
        string package;
        try
        {
            package = await Task.Run(() => LinuxApp.Unpack(packageFile, work), cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or FormatException)
        {
            throw new AppSystemException(exception.Message, exception);
        }

        // never another app: neither in the package nor at the target
        var target = Path.Combine(Programs, name);
        if (LinuxApp.ReadInfo(package) is not { } info || info.Id != app.Id || info.Executable != name)
        {
            throw new AppSystemException(F("Das Paket von {0} enthält eine andere App.", "The package of {0} holds another app.", app.Name));
        }

        if (installed is null && Directory.Exists(target) && LinuxApp.ReadInfo(target)?.Id != app.Id)
        {
            throw new AppSystemException(F("In {0} liegt schon etwas anderes. {1} wird nicht installiert, damit es nicht ersetzt wird.",
                "There is something else in {0} already. {1} will not be installed so that it is not replaced.", target, app.Name));
        }

        progress.Report(installed is null ? F("{0} einrichten", "Setting up {0}", app.Name) : F("{0} ersetzen", "Replacing {0}", app.Name));
        await RunAsync(app, "/bin/sh", [Path.Combine(package, "install.sh")], cancellationToken);
        if (setup.MacConfigureArguments is { } configure)
        {
            await RunAsync(app, Path.Combine(target, name), configure, cancellationToken);
        }
    }

    public async Task UninstallAsync(ThixApp app, InstalledApp installed, IProgress<string> progress, CancellationToken cancellationToken)
    {
        if (IsRunning(app, installed))
        {
            throw new AppSystemException(F("{0} ist geöffnet. Schließe {0} zuerst.", "{0} is open. Close {0} first.", app.Name));
        }

        progress.Report(F("{0} löschen", "Deleting {0}", app.Name));
        await RunAsync(app, "/bin/sh", [Path.Combine(installed.Location, "install.sh"), "--remove"], cancellationToken);
    }

    /// <summary>A running app is never ended from here (<see cref="NeverEndsApps"/>), so nobody asks whether it has a window.</summary>
    public AppActivity ActivityOf(ThixApp app, InstalledApp installed) => IsRunning(app, installed) ? AppActivity.InUse : AppActivity.NotRunning;

    /// <summary>A process of this user whose program is the app's (/proc/&lt;id&gt;/exe).</summary>
    private static bool IsRunning(ThixApp app, InstalledApp installed)
    {
        foreach (var process in Directory.EnumerateDirectories("/proc"))
        {
            if (!int.TryParse(Path.GetFileName(process), out _))
            {
                continue;
            }

            try
            {
                if (new FileInfo(Path.Combine(process, "exe")).LinkTarget == installed.Executable)
                {
                    return true;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // it ended, or it belongs to somebody else
            }
        }

        return false;
    }

    /// <summary>Starts the app in a session of its own, so it outlives the launcher.</summary>
    public void Launch(ThixApp app, InstalledApp installed, bool inTray = false)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("setsid")
            {
                ArgumentList = { "-f", installed.Executable! },
                UseShellExecute = false,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            });
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new AppSystemException(F("{0} konnte nicht gestartet werden.", "{0} could not be started.", app.Name), exception);
        }
    }

    private static async Task RunAsync(ThixApp app, string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        Log.Info($"{program} {string.Join(' ', arguments)}");
        var startInfo = new ProcessStartInfo(program, arguments) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        try
        {
            using var process = Process.Start(startInfo)!;
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var errors = process.StandardError.ReadToEndAsync(cancellationToken);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(TimeSpan.FromMinutes(2));
            try
            {
                await process.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                process.Kill(entireProcessTree: true);
                throw new AppSystemException(F("{0} reagierte beim Einrichten nicht mehr.", "{0} stopped responding while it was set up.", app.Name));
            }

            await Task.WhenAny(Task.WhenAll(output, errors), Task.Delay(TimeSpan.FromSeconds(1), CancellationToken.None));
            if (process.ExitCode != 0)
            {
                var reason = errors.IsCompletedSuccessfully ? errors.Result.Trim() : "";
                throw new AppSystemException(F("Das Einrichten von {0} endete mit einem Fehler: {1}", "Setting up {0} ended with an error: {1}", app.Name,
                    reason.Length > 0 ? reason : process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new AppSystemException(F("{0} konnte nicht eingerichtet werden: {1}", "{0} could not be set up: {1}", app.Name, exception.Message), exception);
        }
    }
}
