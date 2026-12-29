#!/bin/bash
# desktop.sh gnome|kde <folder> [scale]: starts the desktop without a screen and the published apps on it, one after the other (.github/workflows/verify-desktops.yml).
# APPS = "<program>=<repository>", separated by spaces (plan.mjs). Each app is installed, started and looked at (a picture in the folder), started a second time
# from a session of its own (its window is asked to show, no second program), and its tray icon must be back after the panel of the desktop started anew.
# Ends with 1 when an app failed one of these.
set -uo pipefail
kind=$1; out=$(realpath -m "$2"); scale=${3:-1}
if [ -z "${INSIDE:-}" ]; then
  # GitHub names the folders of its own account: D-Bus and what it starts (dconf) would write there
  unset XDG_DATA_HOME XDG_CONFIG_HOME XDG_CACHE_HOME XDG_STATE_HOME DISPLAY WAYLAND_DISPLAY DBUS_SESSION_BUS_ADDRESS
  mkdir -p "$out"; export HOME="$(mktemp -d)" XDG_RUNTIME_DIR="$(mktemp -d)"; chmod 700 "$XDG_RUNTIME_DIR"
  exec env INSIDE=1 dbus-run-session -- bash "$0" "$kind" "$out" "$scale"
fi
export XDG_SESSION_TYPE=wayland LANG=de_DE.UTF-8
width=$((1440 * scale)); height=$((900 * scale)); failed=0
fail() { echo "FAILED: $1"; failed=1; }

# --- the desktop
pipewire > /dev/null 2>&1 & wireplumber > /dev/null 2>&1 &
if [ "$kind" = gnome ]; then
  export XDG_CURRENT_DESKTOP=ubuntu:GNOME
  gsettings set org.gnome.shell enabled-extensions "['ubuntu-appindicators@ubuntu.com']"
  gsettings set org.gnome.shell disable-user-extensions false
  gsettings set org.gnome.shell welcome-dialog-last-shown-version '9999'
  gsettings set org.gnome.desktop.notifications show-banners false
  gnome-shell --headless --wayland --unsafe-mode --virtual-monitor ${width}x$height > "$out/desktop.txt" 2>&1 &
else
  export XDG_CURRENT_DESKTOP=KDE KDE_SESSION_VERSION=6 KDE_FULL_SESSION=true QT_QPA_PLATFORM=wayland
  kwin_wayland --virtual --width $width --height $height --xwayland --socket wayland-0 > "$out/desktop.txt" 2>&1 &
fi
desktop=$!
for _ in $(seq 60); do ls "$XDG_RUNTIME_DIR"/wayland-? > /dev/null 2>&1 && break; sleep 1; done; sleep 6
export WAYLAND_DISPLAY="$(basename "$(ls "$XDG_RUNTIME_DIR"/wayland-? | head -1)")"
for _ in $(seq 30); do n="$(ls /tmp/.X11-unix 2>/dev/null | sed 's/^X//' | sort -n | head -1)"; [ -n "$n" ] && break; sleep 1; done
export DISPLAY=":${n:-0}"
auth="$(ls "$XDG_RUNTIME_DIR"/.mutter-Xwaylandauth.* "$XDG_RUNTIME_DIR"/xauth_* 2>/dev/null | head -1)"; [ -z "$auth" ] || export XAUTHORITY="$auth"
dbus-update-activation-environment DISPLAY WAYLAND_DISPLAY XAUTHORITY XDG_CURRENT_DESKTOP XDG_SESSION_TYPE XDG_RUNTIME_DIR
if [ "$kind" = gnome ]; then
  /usr/libexec/gsd-xsettings > /dev/null 2>&1 &
  printf desk | gnome-keyring-daemon --replace --unlock --components=secrets > /dev/null 2>&1 # open, as after a sign-in with the password: else GNOME asks for a new one
  [ "$scale" = 1 ] || gdctl set --logical-monitor --primary --scale "$scale" --monitor Meta-0
  sleep 3; timeout 10 gdbus call --session --dest org.gnome.Shell --object-path /org/gnome/Shell --method org.gnome.Shell.Eval 'Main.overview.hide()' > /dev/null
else
  if [ "$scale" != 1 ]; then # not --scale of kwin_wayland: X11 programs are never told that one
    n="$(kscreen-doctor -o | sed 's/\x1b\[[0-9;]*m//g' | awk '/^Output:/ { print $2; exit }')"; timeout 20 kscreen-doctor "output.${n:-1}.scale.$scale"; sleep 2
  fi
  kded6 > /dev/null 2>&1 & sleep 3; plasmashell > "$out/panel.txt" 2>&1 & sleep 15
  timeout 20 kcminit kcm_fonts_init kcm_style_init > /dev/null 2>&1; sleep 2 # what startplasma-wayland does: it says X11 programs the scale
fi
echo "$kind at $((scale * 100)) %: $WAYLAND_DISPLAY, X11 $DISPLAY, $(timeout 10 xrdb -query 2>/dev/null | grep -i dpi | tr -d '\t')"
kill -0 $desktop 2>/dev/null || fail "the desktop did not start"

# --- what is looked at
items() { # the tray icons the desktop knows
  gdbus call --session --dest org.kde.StatusNotifierWatcher --object-path /StatusNotifierWatcher --method org.freedesktop.DBus.Properties.Get \
    org.kde.StatusNotifierWatcher RegisteredStatusNotifierItems 2>/dev/null | grep -oE "StatusNotifierItem-[0-9-]+|:[0-9.]+[@/][A-Za-z/_0-9]+" | tr '\n' ' '
}
restart_panel() { # the program that keeps the list of the tray icons ends and starts anew
  if [ "$kind" = gnome ]; then
    timeout 10 gnome-extensions disable ubuntu-appindicators@ubuntu.com; sleep 1; timeout 10 gnome-extensions enable ubuntu-appindicators@ubuntu.com
  else
    pkill -x kded6; for _ in $(seq 20); do pgrep -x kded6 > /dev/null || break; sleep 0.3; done; (setsid kded6 > /dev/null 2>&1 < /dev/null &)
  fi
}
shoot() { # GNOME: the screen; a KWin without a graphics card takes none, so the windows as Xwayland has them
  if [ "$kind" = gnome ]; then
    timeout 20 gdbus call --session --dest org.gnome.Shell.Screenshot --object-path /org/gnome/Shell/Screenshot \
      --method org.gnome.Shell.Screenshot.Screenshot false false "$out/$1.png" > /dev/null
  else
    n=0; timeout 10 wmctrl -l | cut -d' ' -f1 | while read -r id; do timeout 20 import -window "$id" "$out/$1$([ $n = 0 ] || echo "-$n").png"; n=$((n+1)); done
  fi
}

# --- the apps
number=0
for app in $APPS; do
  exe="${app%%=*}"; file="$exe-linux-x64.tar.gz"; home="$HOME/.local/opt/$exe"; work="$(mktemp -d)"; number=$((number + 1)); name="$(printf '%02d' $number)-$exe"
  curl -sfL --retry 3 --max-time 180 -o "$work/$file" "https://github.com/${app#*=}/releases/download/release-channel/$file" && tar -C "$work" -xzf "$work/$file" \
    && timeout 60 "$work/$exe/install.sh" > /dev/null || { fail "$exe was not installed"; continue; }
  rm -rf "$work"
  "$home/$exe" > "$out/$exe.txt" 2>&1 & pid=$!
  sleep 14; shoot "$name"
  version="$(grep -oE '"version": *"[^"]+' "$home/linux-app.json" | sed 's/.*"//')"
  windows="$(timeout 10 wmctrl -lG | awk '{ printf "%sx%s \"%s %s %s\"  ", $5, $6, $8, $9, $10 }')"
  echo "$exe $version: $windows tray: $(items)"
  kill -0 $pid 2>/dev/null || fail "$exe does not run any more"
  [ -n "$windows" ] || fail "$exe shows no window"
  grep -m3 -iE "exception|unhandled" "$out/$exe.txt" && fail "$exe wrote an exception"
  before=$(pgrep -fc "^$home/"); start=$(date +%s%N); setsid timeout 25 "$home/$exe" > "$out/$exe-second.txt" 2>&1; code=$?; after=$(pgrep -fc "^$home/")
  echo "$exe: a second start ends with $code after $(( ($(date +%s%N) - start) / 1000000 )) ms, $after running"
  [ "$code $after" = "0 $before" ] || { fail "$exe runs twice ($before before)"; shoot "$name-second"; }
  if [ -n "$(items)" ]; then
    restart_panel; for seconds in $(seq 12); do sleep 1; [ -n "$(items)" ] && break; done
    [ -n "$(items)" ] && echo "$exe: the tray icon is back after $seconds s" || fail "$exe lost its tray icon when the panel started anew"
  fi
  pkill -TERM -f "^$home/"; sleep 2; pkill -KILL -f "^$home/"; sleep 1
done
[ $number -gt 0 ] || fail "no app"
kill $desktop 2>/dev/null
exit $failed
