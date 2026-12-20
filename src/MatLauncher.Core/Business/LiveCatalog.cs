using System.Net;
using System.Text;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Core.Business;

/// <summary>
/// Keeps the catalog of the store current while the launcher runs: docs/catalog.json of the main branch, straight from GitHub – the same
/// place and the same trust as the packages and the launcher's own updates –, checked by <see cref="CatalogFile"/>. A new app is in the
/// store of every installed launcher minutes after its entry was pushed, without a release of MatLauncher. Asked with the ETag
/// (unchanged: nothing is downloaded), kept in the data folder for the next start; without a connection, or when the answer is no
/// catalog, the launcher goes on with what it has. Runs on a worker thread and never throws.
/// </summary>
public static class LiveCatalog
{
    /// <summary>The copy in the data folder.</summary>
    public const string FileName = "catalog.json";

    /// <summary>Where the catalog is published.</summary>
    public static string Url { get; } = $"https://raw.githubusercontent.com/{AppInfo.Repository}/{StoreService.ImagesBranch}/docs/catalog.json";

    private const int MaxBytes = 4 * 1024 * 1024;

    /// <summary>GitHub's own cache holds an answer this long: asking more often brings nothing new.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private static readonly object Gate = new();
    private static Task? _refresh;
    private static DateTimeOffset? _lastAnswer;

    /// <summary>When GitHub answered the last time (null: not yet).</summary>
    public static DateTimeOffset? LastChecked
    {
        get
        {
            lock (Gate)
            {
                return _lastAnswer;
            }
        }
    }

    private static string CachePath => Path.Combine(AppPaths.DataDirectory, FileName);

    private static string TagPath => CachePath + ".etag";

    /// <summary>The kept copy at the start, before the first detection. A file that cannot be read counts as none.</summary>
    public static Task LoadCacheAsync() => Task.Run(() =>
    {
        try
        {
            if (File.Exists(CachePath) && CatalogFile.Read(File.ReadAllText(CachePath), out _) is { } catalog)
            {
                Take(catalog);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"The kept catalog could not be read: {exception.Message}");
        }
    });

    /// <summary>Asks GitHub for the catalog (at most every 5 minutes; a running question is joined).</summary>
    public static Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        lock (Gate)
        {
            if (_refresh is { IsCompleted: false } running)
            {
                return running;
            }

            if (_lastAnswer is { } last && AppClock.UtcNow - last is var age && age >= TimeSpan.Zero && age < Interval)
            {
                return Task.CompletedTask;
            }

            return _refresh = Task.Run(() => RunAsync(cancellationToken), CancellationToken.None);
        }
    }

    /// <summary>The next question goes to GitHub at once (tests).</summary>
    internal static void AskAgainForTests()
    {
        lock (Gate)
        {
            _lastAnswer = null;
        }
    }

    /// <summary>Forgets what is kept in memory (tests).</summary>
    internal static void ResetForTests()
    {
        lock (Gate)
        {
            _refresh = null;
            _lastAnswer = null;
        }

        AppCatalog.ResetForTests();
    }

    private static async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Timeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, Url);
            if (File.Exists(CachePath) && File.Exists(TagPath) && (await File.ReadAllTextAsync(TagPath, timeout.Token)).Trim() is { Length: > 0 } tag)
            {
                request.Headers.TryAddWithoutValidation("If-None-Match", tag);
            }

            using var response = await ReleaseFeed.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                Answered();
                return;
            }

            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxBytes || await response.Content.ReadAsByteArrayAsync(timeout.Token) is not { Length: <= MaxBytes } bytes)
            {
                throw new InvalidDataException("too large");
            }

            var json = Encoding.UTF8.GetString(bytes);
            var catalog = CatalogFile.Read(json, out var problems);
            if (problems.Count > 0)
            {
                Log.Warning($"The catalog on GitHub, left out: {string.Join("; ", problems)}");
            }

            if (catalog is null)
            {
                return; // the one in use counts on, and the next question asks again
            }

            Answered();
            Take(catalog);
            await KeepAsync(json, response.Headers.ETag?.ToString());
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Warning($"The catalog could not be fetched from GitHub: {exception.Message}");
        }
        catch (Exception exception)
        {
            Log.Error("Fetching the catalog failed unexpectedly", exception);
        }
    }

    private static void Answered()
    {
        lock (Gate)
        {
            _lastAnswer = AppClock.UtcNow;
        }
    }

    private static void Take(StoreCatalog catalog)
    {
        var before = AppCatalog.Apps.Select(app => app.Id).ToHashSet(StringComparer.Ordinal);
        if (!AppCatalog.Use(catalog))
        {
            return;
        }

        var added = AppCatalog.Apps.Where(app => !before.Contains(app.Id)).Select(app => app.Id).ToList();
        Log.Info($"Catalog as of {AppCatalog.Current.UpdatedAt.UtcDateTime:yyyy-MM-dd HH:mm} UTC: {AppCatalog.Apps.Count} apps{(added.Count > 0 ? $", new: {string.Join(", ", added)}" : "")}");
        CatalogService.OnBuiltInAppsChanged();
    }

    /// <summary>Written beside and moved, so a crash never leaves half a file; the tag last – without it the next question brings the whole file.</summary>
    private static async Task KeepAsync(string json, string? tag)
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        File.Delete(TagPath);
        var temporary = CachePath + ".tmp";
        await File.WriteAllTextAsync(temporary, json);
        File.Move(temporary, CachePath, overwrite: true);
        if (tag is { Length: > 0 })
        {
            await File.WriteAllTextAsync(TagPath, tag);
        }
    }
}
