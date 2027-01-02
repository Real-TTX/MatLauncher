#!/bin/bash
# Installs a package of an old build, lets the app replace itself with the published version and looks whether that one runs.
#
#   update-linux.sh <package.tar.gz> <folder for the pictures and the output>
set -euo pipefail

package="$(realpath "$1")"
mkdir -p "$2"
out="$(realpath "$2")"
if [ -z "${SMOKE_INSIDE:-}" ]; then
  exec env SMOKE_INSIDE=1 xvfb-run -a -s '-screen 0 1440x900x24' dbus-run-session -- "$0" "$package" "$out"
fi

export HOME="$(mktemp -d)"
unset XDG_DATA_HOME XDG_CONFIG_HOME XDG_CACHE_HOME XDG_STATE_HOME
work="$(mktemp -d)"
tar -C "$work" -xzf "$package"
exe="$(basename "$(ls -d "$work"/*/)")"
timeout 60 "$work/$exe/install.sh" > /dev/null
folder="$HOME/.local/opt/$exe"
program="$folder/$exe"

version() { sed -n 's/.*"version" *: *"\([^"]*\)".*/\1/p' "$folder/linux-app.json" 2>/dev/null | head -1; }
running() { for p in /proc/[0-9]*; do [ "$(readlink "$p/exe" 2>/dev/null)" != "$program" ] || echo "${p#/proc/}"; done; }
picture() { timeout 20 import -window root "$out/$exe-$1.png" || true; }
close_windows() { wmctrl -l | awk '{print $1}' | xargs -r -n1 wmctrl -i -c || true; }
report() {
  find "$HOME/.local" "$HOME/.config" -name '*.log' -size +0 2>/dev/null | while read -r log; do echo "--- $log"; tail -n 40 "$log"; done
  cp -r "$HOME/.local/share" "$out/$exe-share" 2>/dev/null || true
}

old="$(version)"
[ -n "$old" ] || { echo "::error::$exe: no version in the installed package"; exit 1; }
openbox > /dev/null 2>&1 &
sleep 1
options=(--automatic-updates=yes)
[ "$exe" != ThixMail ] || options+=(--minimize-to-tray=no) # else closing its window only hides it, and it installs an update when it ends
case "$exe" in
  MatBu|MatCan|MatFamily|MatStudy|MatHealth|MatOS) ;; # on without a word, and no such option
  *) timeout 60 "$program" --configure "${options[@]}" > "$out/$exe-configure.txt" 2>&1 || { echo "::warning::$exe --configure ended with $?"; cat "$out/$exe-configure.txt"; } ;;
esac
[ -z "$(running)" ] || { echo "::error::$exe still runs after --configure"; exit 1; }

started=$SECONDS
loaded=''
closed=''
"$program" > "$out/$exe.txt" 2>&1 &
echo "$exe $old: started"
while [ "$(version)" = "$old" ] || [ -z "$(version)" ]; do
  waited=$((SECONDS - started))
  if [ $waited -gt 480 ]; then
    picture stuck
    cat "$out/$exe.txt"
    report
    echo "::error::$exe did not update itself within 8 minutes (still $old)"
    exit 1
  fi
  if [ -z "$loaded" ] && [ -n "$(find "$HOME" -path "$work" -prune -o -name '*-linux-x64.tar.gz' -size +1M -print 2>/dev/null | head -1)" ]; then
    loaded=$waited
    echo "$exe: package loaded after $waited s"
  fi
  # some apps install when they are closed, MatBu, MatFamily, MatStudy, MatHealth and MatOS only while no window is open, TapSale while nobody has used its window for 10 minutes
  if [ -z "$closed" ] && { [[ "$exe" = MatBu || "$exe" = MatFamily || "$exe" = MatStudy || "$exe" = MatHealth || "$exe" = MatOS || "$exe" = TapSale ]] && [ $waited -gt 20 ] || [ -n "$loaded" ] && [ $((waited - loaded)) -gt 25 ]; }; then
    picture before
    closed=1
    echo "$exe: closing its windows after $waited s"
    close_windows
  fi
  [ -z "$closed" ] || [ $((waited % 20)) -ne 0 ] || close_windows
  sleep 1
done
new="$(version)"
echo "$exe: $old was replaced by $new after $((SECONDS - started)) s"

how='itself'
for _ in $(seq 1 45); do [ -z "$(running)" ] || break; sleep 1; done
if [ -z "$(running)" ]; then
  how='by hand'
  "$program" > "$out/$exe-new.txt" 2>&1 &
fi
sleep 15
picture after
grep -h "" "$(find "$HOME/.local" "$HOME/.config" -name update.log | head -1)" 2>/dev/null | tail -5 || true
if [ -z "$(running)" ]; then
  report
  echo "::error::$exe $new does not run after the update"
  exit 1
fi
running | xargs -r kill -TERM
for _ in $(seq 1 20); do [ -n "$(running)" ] || break; sleep 0.5; done
running | xargs -r kill -KILL
echo "RESULT $exe: $old -> $new, started $how, runs"
