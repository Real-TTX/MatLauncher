#!/bin/bash
# users.sh <packages> <out>: two people with an account of their own on one computer (.github/workflows/verify-desktops.yml, input "users"). anna installs and starts an
# app and leaves it open, then ben does the same. Both must get their window: what the app of anna keeps outside of her home, above all in /tmp, must not be in ben's
# way. The pictures show ben's screen, the texts what the apps wrote. Ends with 1 when an app failed.
set -uo pipefail
packages=$1; out=$2
for user in anna ben; do
  sudo useradd -m -s /bin/bash $user
  sudo loginctl enable-linger $user # /run/user/<id> and a D-Bus of its own without a login
done
Xvfb :98 -ac -screen 0 1440x900x24 > /dev/null 2>&1 &
Xvfb :99 -ac -screen 0 1440x900x24 > /dev/null 2>&1 &
sleep 3
DISPLAY=:98 openbox > /dev/null 2>&1 &
DISPLAY=:99 openbox > /dev/null 2>&1 &

screen_of() { [ "$1" = anna ] && echo :98 || echo :99; }

as() { # <user> <command>, in the home of the user
  local id; id=$(id -u "$1")
  sudo -u "$1" -H env DISPLAY="$(screen_of "$1")" XDG_RUNTIME_DIR="/run/user/$id" DBUS_SESSION_BUS_ADDRESS="unix:path=/run/user/$id/bus" XDG_SESSION_TYPE=x11 \
    LANG=C.UTF-8 bash -c "cd ~; $2"
}

window_of() {
  DISPLAY="$(screen_of "$1")" timeout 10 xwininfo -root -tree 2> /dev/null | grep -E '^ +0x' | grep -vE 'has no name|"[Oo]penbox"|[^0-9]1x1\+|10x10\+' |
    sed -E 's/^ +0x[0-9a-f]+ //' | cut -c1-90 | head -1
}

names_in_tmp() { sudo ls -A /tmp | grep -vE '^(clr-debug-pipe|dotnet-diagnostic)-' | sort; } # .NET's own, one per process

failed=0
for package in "$packages"/*.tar.gz; do
  exe="$(basename "$package" -linux-x64.tar.gz)"
  install -m 644 "$package" /var/tmp/package.tar.gz
  names_in_tmp > /var/tmp/before
  for user in anna ben; do
    as $user "rm -rf package && mkdir package && tar -C package -xzf /var/tmp/package.tar.gz && package/$exe/install.sh" > "$out/$exe-$user-install.txt" 2>&1
    as $user "exec ~/.local/opt/$exe/$exe" > "$out/$exe-$user.txt" 2>&1 &
    for _ in $(seq 40); do [ -n "$(window_of $user)" ] && break; sleep 1; done
    sleep 5 # a start that ends again shows its window, too
    window="$(window_of $user)"
    if [ -n "$window" ] && pgrep -u $user -x "${exe:0:15}" > /dev/null; then
      echo "ok      $exe $user  $window"
    else
      echo "FAILED  $exe $user  window: ${window:-none}"; tail -n 8 "$out/$exe-$user-install.txt" "$out/$exe-$user.txt" | cut -c1-300 | sed 's/^/          /'; failed=1
    fi
  done
  DISPLAY=:99 import -window root "$out/$exe.png"
  echo "        new in /tmp: $(names_in_tmp | comm -13 /var/tmp/before - | tr '\n' ' ')"
  for user in anna ben; do sudo pkill -TERM -u $user -x "${exe:0:15}"; done; sleep 2
  for user in anna ben; do
    sudo pkill -KILL -u $user -x "${exe:0:15}"
    as $user "~/.local/opt/$exe/install.sh --remove < /dev/null" > /dev/null 2>&1
  done
done
exit $failed
