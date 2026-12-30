#!/bin/bash
# keyring.sh gnome|kde <out>: a computer that signed in without a password (by itself, with a fingerprint): the keyring of the desktop is closed until somebody types its
# password. In a container (.github/workflows/verify-desktops.yml, input "keyring"): the real keyring with its real question, answered like by a person, and the shared
# LinuxApp.cs as a small program (/probe/KeyringProbe). Also a keyring that nobody has started yet, that gives no answer, comes later than the app, is started anew while the
# app runs, is not there, or goes with the session: only when it is not there for good an app signs out. Ends with 1 when an answer was not the expected one; the pictures
# show the questions.
set -uo pipefail
kind=$1; out=$2; here=$(realpath "$0"); probe=/probe/KeyringProbe

if [ -z "${INSIDE:-}" ]; then
  export DEBIAN_FRONTEND=noninteractive
  packages="libsecret-1-0 libglib2.0-bin dbus dbus-daemon imagemagick procps"
  [ "$kind" = gnome ] && packages="$packages gnome-shell gnome-keyring python3-dbusmock" || packages="$packages kwallet6 libqca-qt6-plugins xvfb openbox xdotool"
  for attempt in 1 2 3; do # a mirror sometimes hangs
    timeout 120 apt-get update -qq && timeout 400 apt-get install -y -qq --no-install-recommends $packages > /tmp/packages.txt 2>&1 && break
    echo "attempt $attempt: the packages did not come"; tail -5 /tmp/packages.txt; [ $attempt -lt 3 ] || exit 1
  done
  export HOME=$(mktemp -d) XDG_RUNTIME_DIR=$(mktemp -d); chmod 700 "$XDG_RUNTIME_DIR"
  exec env INSIDE=1 dbus-run-session -- bash "$here" "$kind" "$out" 2> "$out/session.txt"
fi

# --- the desktop: how its keyring opens and closes, and how a person answers
if [ "$kind" = gnome ]; then
  mkdir -p /run/dbus; dbus-uuidgen --ensure=/etc/machine-id; dbus-daemon --system --fork # GNOME asks for logind
  (setsid python3 -m dbusmock --system --template logind > /dev/null 2>&1 < /dev/null &); sleep 3
  export XDG_SESSION_TYPE=wayland XDG_CURRENT_DESKTOP=GNOME
  gsettings set org.gnome.shell welcome-dialog-last-shown-version '9999'
  gnome-shell --headless --wayland --unsafe-mode --virtual-monitor 1280x800 > "$out/desktop.txt" 2>&1 &
  shell() { timeout 10 gdbus call --session --dest org.gnome.Shell --object-path /org/gnome/Shell --method org.gnome.Shell.Eval "$1"; }
  for _ in $(seq 60); do shell 1 2> /dev/null | grep -q true && break; sleep 1; done; sleep 3
  shell 'Main.overview.hide()' > /dev/null
  key() { shell "const C=imports.gi.Clutter; global._k=global._k||(global.stage.context?global.stage.context.get_backend():C.get_default_backend()).get_default_seat().create_virtual_device(C.InputDeviceType.KEYBOARD_DEVICE); const t=imports.gi.GLib.get_monotonic_time(); global._k.notify_keyval(t,$1,C.KeyState.PRESSED); global._k.notify_keyval(t,$1,C.KeyState.RELEASED); 1" > /dev/null; }
  open() { printf test | gnome-keyring-daemon --replace --unlock --components=secrets > /dev/null 2>&1; sleep 1; }
  close() { pkill gnome-keyring; sleep 1; }
  questions() { shell 'Main.modalCount' | grep -oE '[0-9]+' | tail -1; }
  answer() { local i; for ((i = 0; i < ${#1}; i++)); do key "$(printf '0x%x' "'${1:$i:1}")"; done; sleep 0.3; key 0xff0d; }
  refuse() { key 0xff1b; }
  picture() { timeout 20 gdbus call --session --dest org.gnome.Shell.Screenshot --object-path /org/gnome/Shell/Screenshot --method org.gnome.Shell.Screenshot.Screenshot false false "$1" > /dev/null; }
  open
else
  export DISPLAY=:55 XDG_SESSION_TYPE=x11 XDG_CURRENT_DESKTOP=KDE KDE_SESSION_VERSION=6 QT_QPA_PLATFORM=xcb LANG=C.UTF-8
  mkdir -p "$HOME/.config"; printf '[Wallet]\nEnabled=true\nFirst Use=false\n[org.freedesktop.secrets]\napiEnabled=true\n' > "$HOME/.config/kwalletrc"
  Xvfb :55 -screen 0 1280x800x24 > /dev/null 2>&1 & sleep 1
  openbox > /dev/null 2>&1 & sleep 1
  dbus-update-activation-environment DISPLAY XDG_SESSION_TYPE XDG_CURRENT_DESKTOP KDE_SESSION_VERSION QT_QPA_PLATFORM LANG # D-Bus starts parts of KDE, too
  questions() { xdotool search --onlyvisible --class ksecretd 2> /dev/null | wc -l; }
  answer() { xdotool type --delay 40 "$1"; sleep 0.3; xdotool key Return; }
  refuse() { xdotool key Escape; }
  picture() { import -window root "$1"; }
  close() { sleep 8; pkill -x ksecretd; sleep 1; (setsid ksecretd >> "$out/desktop.txt" 2>&1 < /dev/null &); sleep 3; } # the wallet writes its file some seconds later
  (setsid ksecretd > "$out/desktop.txt" 2>&1 < /dev/null &); sleep 3
  (gdbus call --session --timeout 200 --dest org.kde.kwalletd6 --object-path /modules/kwalletd6 --method org.kde.KWallet.open kdewallet 0 probe > /dev/null 2>&1 &)
  for _ in $(seq 60); do [ "$(questions)" -gt 0 ] && break; sleep 1; done; sleep 3 # its wizard; a slow computer needs more than some seconds
  focus() { xdotool search --onlyvisible --class ksecretd windowfocus > /dev/null 2>&1; sleep 0.5; } # by keyboard: where the wizard draws what depends on the fonts
  focus; xdotool key --delay 300 Tab Tab Tab space; sleep 1; xdotool key alt+n; sleep 2; xdotool key alt+f; sleep 3 # a new wallet: classic, next, finish
  focus; xdotool type --delay 40 test; xdotool key Tab; answer test
  for _ in $(seq 30); do ls "$HOME"/.local/share/kwalletd/*.kwl > /dev/null 2>&1 && break; sleep 1; done; sleep 2
  ls "$HOME"/.local/share/kwalletd/*.kwl > /dev/null 2>&1 || { echo "FAILED  KDE has no wallet: its wizard did not end (wallet.png)"; picture "$out/wallet.png"; exit 1; }
fi

# --- the checks
failed=0
expect() { # <what> <expected> <found>
  if [[ "$3" =~ ^($2)$ ]]; then echo "ok      $1: $3"; else failed=$((failed + 1)); echo "FAILED  $1: $3 (expected: $2; failed-$failed.png)"; picture "$out/failed-$failed.png"; fi
}
is_closed() { gdbus call --session --dest org.freedesktop.secrets --object-path /org/freedesktop/secrets/aliases/default --method org.freedesktop.DBus.Properties.Get org.freedesktop.Secret.Collection Locked | grep -q true; }
lost="the desktop took the password for a no: GNOME's dialog and its keyring do not understand each other in one of some hundred questions. What fails next is not the app: run it again"
typed() { # <password>, and again when the question stays: a slow computer can lose a key, and a person would do the same. The pictures show why
  local attempt second; for attempt in 1 2 3; do
    answer "$1"; for second in 1 2 3 4 5; do sleep 1; [ "$(questions)" = 0 ] || continue; ! is_closed || echo "note    $lost"; return; done
    again=$((${again:-0} + 1)); picture "$out/typed-again-$again.png"; echo "note    the question is still there after the password, typed again (typed-again-$again.png)"
  done
}
start() { timeout 400 $probe "$@" > /tmp/answers 2>&1 & pid=$!; }
expect_answers() { wait $pid; expect "$1" "$2" "$(grep -vE 'CRITICAL|^$' /tmp/answers | tr '\n' ' ' | sed 's/ $//')"; } # of what "start" started
now() { $probe "$@" 2>&1 | tr '\n' ' ' | sed 's/ $//'; }
files() { ls -A "$HOME/.local/share/Thix/secrets" 2> /dev/null | wc -l; }

expect "open: a secret is kept" "0 s: saved 0 s: one 0 s: in the keyring" "$(now save anna one)"
expect "open: a second one of the same app" "0 s: saved 0 s: two 0 s: in the keyring" "$(now save ben two)"
expect "open: the first is read" "0 s: one" "$(now read anna)"
expect "open: the second is read" "0 s: two" "$(now read ben)"
expect "open: no file" 0 "$(files)"
expect "open: read by a thousand runs of the app" "1000 of 1000" "$(now agreements ben two)"

close; start read nobody; sleep 4
expect "closed: no question for a secret that was never kept" 0 "$(questions)"
expect_answers "closed: and its answer at once" "0 s: -"

close; start read anna; sleep 5
expect "closed: the desktop asks" 1 "$(questions)"; picture "$out/question.png"; sleep 65
expect "closed: it still asks after more than a minute" 1 "$(questions)"; typed test
expect_answers "closed: the secret after the password" "7[0-9] s: one"
expect "closed: the keyring is open now" "0 s: open" "$(now sync ben)"
expect "closed: and so is the other secret" "0 s: open 0 s: two free" "$(now page ben)"

close; start many anna; sleep 5
expect "refused: five ask once" 1 "$(questions)"; refuse; sleep 3
expect "refused: nobody is asked again" 0 "$(questions)"
expect_answers "refused: no secret" "([4-9] s: - ?){6}"

close; start window anna; sleep 5; typed test
expect_answers "window: the secret after the password" "([5-9] s: one ?){3}"
close; start page anna; sleep 5; typed test
expect_answers "window: it goes on while another thread waits" "0 s: locked [5-9] s: one free"
close; start page anna; sleep 5; refuse
expect_answers "window: the same, refused" "0 s: locked [5-9] s: - free"
close; start window anna
expect_answers "window: nobody there, it waits a minute once" "(6[0-3] s: - ?){3}"; refuse; sleep 1

close; start sync anna; sleep 5; refuse; sleep 7
expect "sync: refused, it waits without a question" 0 "$(questions)"
$probe read ben > /dev/null 2>&1 & sleep 5; typed test # another program needs the keyring
expect_answers "sync: it goes on when the keyring is open" "0 s: locked [12][0-9] s: one"

close; start save carl three; sleep 5; refuse
expect_answers "saving, refused: the window has it at once, and it stays in a file" "0 s: saved 0 s: three 20 s: in a file"
expect "saving, refused: a file" 1 "$(files)"
expect "saving, refused: the secret is there" "0 s: three" "$(now read carl)"
start save carl four; sleep 5; typed test
expect_answers "saving again, with the password" "0 s: saved 0 s: four [4-9] s: in the keyring"
expect "saving again: the file is gone" 0 "$(files)"
expect "saving again: the new secret" "0 s: four" "$(now read carl)"

close; start delete anna; sleep 5; typed test
expect_answers "deleting: the window goes on at once, and the keyring after the password" "0 s: deleted 0 s: - [4-9] s: open"
expect "deleting: it is gone" "0 s: -" "$(now read anna)"
expect "deleting: the others stay" "0 s: two" "$(now read ben)"

# --- the keyring is not there when an app needs it
[ "$kind" = gnome ] && daemon=gnome-keyring-d || daemon=ksecretd
services=/usr/share/dbus-1/services
stopped() { [ "$kind" = gnome ] || sleep 8; pkill -x gnome-keyring-d; pkill -x ksecretd; pkill -x kwalletd6; sleep 1; }
silent() { gdbus call --session --dest org.freedesktop.secrets --object-path /org/freedesktop/secrets --method org.freedesktop.DBus.Peer.Ping > /dev/null; pkill -STOP -x $daemon; }

expect "gone: an app whose secret is not there signs out at once" "0 s: signed out" "$(now app nobody)"
stopped; start app ben; sleep 6
expect "not started: the desktop asks" 1 "$(questions)"; picture "$out/not-started.png"; typed test # KDE starts its wallet only for its own programs
expect_answers "not started: the app has its secret" "([6-9]|1[0-9]) s: two"

close; silent; start app ben; sleep 75; pkill -CONT -x $daemon; sleep 8
expect "silent for 75 s: then the desktop asks" 1 "$(questions)"; typed test
expect_answers "silent: the app has waited and has its secret" "([0-9]+ s: locked )+[0-9]+ s: two"
close; silent; start window ben
expect_answers "silent: the window waits ten seconds, once" "(1[0-3] s: - ?){3}"; pkill -CONT -x $daemon; sleep 3; refuse

close; start sync ben; sleep 5; refuse; sleep 3; close
$probe read ben > /dev/null 2>&1 & sleep 5; typed test # another program needs it
expect_answers "started anew after a no: the app goes on when it is open" "0 s: locked [1-4][0-9] s: two"
close; start app ben; sleep 5; close; sleep 10
expect "started anew while it asks: the desktop asks again" 1 "$(questions)"; typed test
expect_answers "started anew while it asks: the app has its secret" "([0-9]+ s: locked )?[0-9]+ s: two"
start rounds ben; sleep 4; close; sleep 6
expect "started anew while an app reads: the desktop asks" 1 "$(questions)"; typed test; sleep 3; kill $pid
expect_answers "started anew while an app reads: it stays signed in" "|([0-9]+ s: locked ?)+"

mkdir -p /tmp/services; mv $services/org.freedesktop.secrets.service $services/org.kde.*.service /tmp/services/ 2> /dev/null # nobody can start it now
[ "$kind" = gnome ] && command="gnome-keyring-daemon --start --foreground --components=secrets" || command=ksecretd
by_hand() { (setsid $command > /dev/null 2>&1 < /dev/null &); sleep 8; }
stopped; start app ben; sleep 15; by_hand
expect "later than the app: the desktop asks" 1 "$(questions)"; typed test
expect_answers "later than the app: it has its secret" "([0-9]+ s: locked )+[0-9]+ s: two"
start rounds ben; sleep 4; stopped; sleep 8; by_hand # KeePassXC: the person has closed it for a while
expect "gone for a while: then the desktop asks" 1 "$(questions)"; typed test; sleep 3; kill $pid
expect_answers "gone for a while: the app stays signed in" "([0-9]+ s: locked ?)+"
stopped; start app ben
expect_answers "none: after a minute the app signs out" "([0-9]+ s: locked )+6[0-9] s: signed out"
mv /tmp/services/*.service $services/

close; start read ben; sleep 5; typed test; wait $pid; picture "$out/end.png"
start rounds ben; sleep 4; pkill -f 'dbus-daemon.*--session'; sleep 3; kill $pid 2> /dev/null # the person signs out of the desktop
expect_answers "the session ends while an app reads: it stays signed in" "|([0-9]+ s: locked ?)+"
[ $failed = 0 ]
