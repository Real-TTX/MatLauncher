using System.Diagnostics;
using MatLauncher.AppSide;

// KeyringProbe save|read|window|page|many|sync|delete <account> [<secret>]: what an app does with its secrets (tools/desktops/keyring.sh). It writes after how many seconds
// it had which answer, "-" for none.
const string Service = "info.schmoldt.keyringprobe";
var (account, watch) = (args[1], Stopwatch.StartNew());

string Read() => LinuxApp.ReadSecret(Service, account) ?? "-";
void Say(string answer) => Console.WriteLine($"{watch.Elapsed.TotalSeconds:0} s: {answer}");

switch (args[0])
{
    case "save":
        LinuxApp.SaveSecret(Service, account, args[2]);
        Say("saved");
        break;
    case "delete":
        LinuxApp.DeleteSecret(Service, account);
        Say("deleted");
        break;
    case "read": // a thread of its own
        await Task.Run(() => Say(Read()));
        break;
    case "window": // the thread of a window, three times one after the other
        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
        Say(Read());
        Say(Read());
        Say(Read());
        break;
    case "page": // the thread of a window that lets another one wait: it looks at the keyring meanwhile, and nothing holds it up
        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
        Say(LinuxApp.IsSecretLocked(Service, account) ? "locked" : "open");
        var (unlocked, longest) = (LinuxApp.UnlockAsync(Service, account), TimeSpan.Zero);
        while (!unlocked.IsCompleted)
        {
            var look = Stopwatch.StartNew();
            LinuxApp.IsSecretLocked(Service, account);
            longest = look.Elapsed > longest ? look.Elapsed : longest;
            Thread.Sleep(200);
        }
        Say(Read());
        Console.WriteLine(longest < TimeSpan.FromSeconds(1) ? "free" : $"held up for {longest.TotalSeconds:0} s");
        break;
    case "many": // five at once, and one more after them
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => Say(Read()))));
        await Task.Run(() => Say(Read()));
        break;
    case "sync": // work that goes on by itself
        Say(await LinuxApp.WaitForKeyringAsync(CancellationToken.None, () => Say("locked")) ? Read() : "open");
        break;
}
