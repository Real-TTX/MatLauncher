using System.Diagnostics;
using MatLauncher.AppSide;

// KeyringProbe save|read|window|many|sync|delete <account> [<secret>]: what an app does with its secrets (tools/desktops/keyring.sh). It writes after how many seconds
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
    case "many": // five at once, and one more after them
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => Say(Read()))));
        await Task.Run(() => Say(Read()));
        break;
    case "sync": // work that goes on by itself
        Say(LinuxApp.IsKeyringLocked() ? "locked" : "open");
        await LinuxApp.WaitForKeyringAsync(CancellationToken.None);
        Say(Read());
        break;
}
