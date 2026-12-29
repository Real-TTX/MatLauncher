using System.Text.Json;
using MatCloud.Contract;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Core.Business;

/// <summary>
/// Tells the apps that MatLauncher keeps them up to date (docs/MANAGED-APPS.md): one small file per installed app in
/// %LOCALAPPDATA%\Thix\MatLauncher\managed\&lt;app id&gt;.json (macOS: ~/Library/Application Support/Thix/MatLauncher/managed). While its file is
/// there, names a launcher that exists and names the app's own program (<c>executable</c>: the exe, on macOS the bundle), an app does not update
/// itself: its own updater (LauncherLink in the app, a copy of tools/app-side/LauncherLink.cs) says "Updates kommen über den MatLauncher" and
/// opens the app's page in the launcher with <c>&lt;executable&gt; --show-app &lt;app id&gt;</c>. The launcher writes the file after every detection
/// for every installed app and removes it for every app that is gone; removing the launcher removes the folder, and a launcher that is gone
/// anyway (deleted on macOS) makes the apps update themselves again. Only the installed launcher writes: a development run or one with a data
/// folder of its own leaves the files alone. Never throws: a file that cannot be written only means the app keeps updating itself.
/// </summary>
public static class ManagedApps
{
    /// <summary>The format of the file; an app takes only this one.</summary>
    public const int Format = 1;

    /// <summary>The argument that opens an app's page in the launcher (a second start hands it to the one that runs).</summary>
    public const string ShowAppArgument = "--show-app";

    public const string ConnectAppArgument = "--connect-app";

    // Never use a caller-supplied path, account or cloud id, or a personal/live catalog entry for sign-in.
    internal static ThixApp? ConnectTarget(string[] args) =>
        args is [ConnectAppArgument, "mattalk"] && AppCatalog.Find("mattalk") is { IsRetired: false }
            ? AppCatalog.Bundled.Apps.SingleOrDefault(app => app.Id == "mattalk" && app.CloudApp == CloudApps.Talk && !app.IsRetired)
            : null;

    internal static bool Manages(ThixApp app, InstalledApp installed) =>
        Launcher is { } launcher && ReadEntry(app.Id) is { } entry && entry.Launcher == launcher
        && installed.Executable is { Length: > 0 } path && entry.Executable == path;

    /// <summary>The folder of the files; tests set a folder of their own.</summary>
    public static string Folder { get; set; } = DefaultFolder();

    /// <summary>%LOCALAPPDATA%\Thix\MatLauncher\managed on Windows, ~/Library/Application Support/Thix/MatLauncher/managed on macOS.</summary>
    public static string DefaultFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
            "Thix", "MatLauncher", "managed");

    /// <summary>Tests and the self test: the launcher the files name (null: the real decision of <see cref="Launcher"/>).</summary>
    internal static string? LauncherForTests { get; set; }

    /// <summary>
    /// The program the apps hand over to – this MatLauncher when it is the installed one (Windows: the exe of the program folder; macOS:
    /// the executable inside an app bundle of a release or nightly), else null and nothing is written.
    /// </summary>
    public static string? Launcher
    {
        get
        {
            if (LauncherForTests is not null)
            {
                return LauncherForTests;
            }

            if (AppPaths.HasOverride || AppInfo.IsLocalBuild || Environment.ProcessPath is not { Length: > 0 } executable)
            {
                return null;
            }

            if (OperatingSystem.IsWindows())
            {
                return InstallService.IsInstalledExecutable(executable) ? executable : null;
            }

            if (OperatingSystem.IsLinux())
            {
                return LinuxApp.Current is not null ? executable : null;
            }

            return OperatingSystem.IsMacOS() && MacAppBundle.Current is not null ? executable : null;
        }
    }

    /// <summary>The file of <paramref name="appId"/>.</summary>
    public static string PathOf(string appId) => Path.Combine(Folder, appId + ".json");

    /// <summary>
    /// After a detection: a file for every installed app, none for the others. Only the installed launcher changes anything (a development
    /// run would otherwise point the apps at itself, or take their files away).
    /// </summary>
    public static void Sync(IEnumerable<(ThixApp App, InstalledApp? Installed)> apps)
    {
        if (Launcher is not { } launcher)
        {
            return;
        }

        foreach (var (app, installed) in apps)
        {
            if (installed is not null)
            {
                Write(app, installed, launcher);
            }
            else
            {
                Forget(app.Id);
            }
        }
    }

    /// <summary>Right after an install or update: the app's file (it may start before the next detection).</summary>
    public static void Mark(ThixApp app, InstalledApp installed)
    {
        if (Launcher is { } launcher)
        {
            Write(app, installed, launcher);
        }
    }

    /// <summary>The app was removed: its file goes (only the installed launcher, like <see cref="Sync"/>).</summary>
    public static void Forget(string appId)
    {
        if (Launcher is null || !IsSafeId(appId))
        {
            return;
        }

        try
        {
            if (File.Exists(PathOf(appId))) // before the first app there is no folder either
            {
                File.Delete(PathOf(appId));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not remove the managed file of {appId}: {exception.Message}");
        }
    }

    /// <summary>MatLauncher is uninstalled: every app updates itself again.</summary>
    public static void ForgetAll()
    {
        try
        {
            if (Directory.Exists(Folder))
            {
                Directory.Delete(Folder, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not remove the managed files: {exception.Message}");
        }
    }

    /// <summary>The launcher the file names, or null (none, another format, broken). Tests and the self test; the apps read it with LauncherLink.</summary>
    public static string? Read(string appId) => ReadEntry(appId)?.Launcher;

    private static (string Launcher, string? Executable)? ReadEntry(string appId)
    {
        try
        {
            if (!IsSafeId(appId) || !File.Exists(PathOf(appId)))
            {
                return null;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(PathOf(appId)));
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                   && root.TryGetProperty("format", out var format) && format.ValueKind == JsonValueKind.Number && format.GetInt32() == Format
                   && root.TryGetProperty("app", out var app) && app.GetString() == appId
                   && root.TryGetProperty("launcher", out var launcher) && launcher.GetString() is { Length: > 0 } path
                ? (path, root.TryGetProperty("executable", out var executable) && executable.ValueKind == JsonValueKind.String ? executable.GetString() : null)
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static void Write(ThixApp app, InstalledApp installed, string launcher)
    {
        if (!IsSafeId(app.Id) || installed.Executable is not { Length: > 0 } executable)
        {
            return; // without its program the app could not find its file anyway
        }

        try
        {
            if (ReadEntry(app.Id) is { } entry && entry.Launcher == launcher && entry.Executable == executable)
            {
                return; // unchanged: no write after every detection
            }

            Directory.CreateDirectory(Folder);
            var file = PathOf(app.Id);
            var temporary = file + ".tmp";
            using (var stream = File.Create(temporary))
            using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                json.WriteStartObject();
                json.WriteNumber("format", Format);
                json.WriteString("app", app.Id);
                json.WriteString("launcher", launcher);
                json.WriteString("executable", executable);
                json.WriteStartArray("showApp");
                json.WriteStringValue(ShowAppArgument);
                json.WriteStringValue(app.Id);
                json.WriteEndArray();
                json.WriteString("writtenAt", AppClock.Now.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
                json.WriteEndObject();
            }

            File.Move(temporary, file, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not write the managed file of {app.Id}: {exception.Message}");
        }
    }

    /// <summary>An id is a file name here: letters, digits and "-" only.</summary>
    private static bool IsSafeId(string appId) =>
        appId.Length is > 0 and <= 64 && appId.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
