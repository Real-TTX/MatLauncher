using System.Diagnostics;
using System.Runtime.InteropServices;
using MatLauncher.AppSide;

// KeyringProbe save|delete|read|many|window|page|sync|app|rounds|agreements <account> [<secret>]: what an app does with its secrets (tools/desktops/keyring.sh). It writes after how many
// seconds it had which answer, "-" for none.
const string Service = "info.schmoldt.keyringprobe";
var (account, watch) = (args[1], Stopwatch.StartNew());
var files = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share", "Thix", "secrets");

string Read() => LinuxApp.ReadSecret(Service, account) ?? "-";
void Say(string answer) => Console.WriteLine($"{watch.Elapsed.TotalSeconds:0} s: {answer}");
void ActAsWindow() => SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
bool Within20Seconds(Func<bool> isSo) => SpinWait.SpinUntil(() => { Thread.Sleep(100); return isSo(); }, TimeSpan.FromSeconds(20));

[DllImport("libsecret-1.so.0")]
static extern void secret_service_disconnect();

switch (args[0])
{
    case "save": // the thread of a window: it goes on at once and has the new secret, the keyring gets it when somebody has opened it
        ActAsWindow();
        LinuxApp.SaveSecret(Service, account, args[2]);
        Say("saved");
        Say(Read());
        Say(Within20Seconds(() => !Directory.Exists(files) || !Directory.EnumerateFiles(files).Any()) ? "in the keyring" : "in a file");
        break;
    case "delete": // the same
        ActAsWindow();
        LinuxApp.DeleteSecret(Service, account);
        Say("deleted");
        Say(Read());
        Say(Within20Seconds(() => !LinuxApp.IsKeyringLocked()) ? "open" : "locked");
        Thread.Sleep(1000);
        break;
    case "read": // a thread of its own
        await Task.Run(() => Say(Read()));
        break;
    case "many": // five at once, and one more after them
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => Say(Read()))));
        await Task.Run(() => Say(Read()));
        break;
    case "window": // the thread of a window, three times one after the other
        ActAsWindow();
        Say(Read());
        Say(Read());
        Say(Read());
        break;
    case "page": // the thread of a window that lets another one wait: it reads its list again meanwhile, and nothing holds it up
        ActAsWindow();
        Say(LinuxApp.IsSecretLocked(Service, account) ? "locked" : "open");
        var (unlocked, longest) = (LinuxApp.UnlockAsync(Service, account), TimeSpan.Zero);
        while (!unlocked.IsCompleted)
        {
            var look = Stopwatch.StartNew();
            _ = LinuxApp.UnlockAsync(Service, account);
            longest = look.Elapsed > longest ? look.Elapsed : longest;
            Thread.Sleep(200);
        }
        Say(Read());
        Console.WriteLine(longest >= TimeSpan.FromSeconds(1) ? $"held up for {longest.TotalSeconds:0} s" : ThreadPool.ThreadCount > 6 ? $"{ThreadPool.ThreadCount} threads" : "free");
        break;
    case "sync": // work that goes on by itself
        Say(await LinuxApp.WaitForKeyringAsync(CancellationToken.None, () => Say("locked")) ? Read() : "open");
        break;
    case "app": // the sync of an app: without an answer it waits, and only when its secret is gone it signs out, for good
        string? secret;
        while ((secret = LinuxApp.ReadSecret(Service, account)) is null && await LinuxApp.WaitForKeyringAsync(CancellationToken.None, () => Say("locked")))
        {
        }

        Say(secret ?? "signed out");
        break;
    case "rounds": // the same as long as the session lasts: it reads its secret again before every round
        while (LinuxApp.ReadSecret(Service, account) is not null || await LinuxApp.WaitForKeyringAsync(CancellationToken.None, () => Say("locked")))
        {
            await Task.Delay(20);
        }

        Say("signed out");
        break;
    case "agreements": // a thousand runs of an app: each agrees on a key with the keyring
        Console.WriteLine($"{Enumerable.Range(0, 1000).Count(_ => { secret_service_disconnect(); return Read() == args[2]; })} of 1000");
        break;
}
