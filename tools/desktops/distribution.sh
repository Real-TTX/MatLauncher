#!/bin/bash
# distribution.sh: inside a container of a distribution (.github/workflows/verify-desktops.yml, input "distributions"): installs its GNOME – with it come the libraries and
# fonts that its users have, nothing more is added for the apps – and runs every package of /packages through scripts/smoke-linux.sh: installed, started, its window
# there, removed. Pictures and what the apps wrote lie in /out. Ends with 1 when an app failed.
set -uo pipefail
. /etc/os-release
echo "$PRETTY_NAME"
case " $ID ${ID_LIKE:-} " in
  *" fedora "*) install="dnf install -y -q --setopt=install_weak_deps=False"
    packages="gnome-shell default-fonts-core-sans default-fonts-core-mono xorg-x11-server-Xvfb dbus-daemon xwininfo ImageMagick openbox desktop-file-utils procps-ng glibc-langpack-de tar gzip findutils which util-linux";;
  *" debian "*) export DEBIAN_FRONTEND=noninteractive; apt-get update -qq; install="apt-get install -y -qq --no-install-recommends"
    packages="gnome-shell fonts-dejavu-core xvfb dbus dbus-daemon x11-utils imagemagick openbox desktop-file-utils procps";;
  *suse*) install="zypper -n -q install --no-recommends"
    packages="gnome-shell google-noto-sans-fonts google-noto-sans-mono-fonts xorg-x11-server-Xvfb dbus-1-daemon xwininfo ImageMagick openbox desktop-file-utils procps tar gzip findutils which util-linux glibc-locale";;
  *" arch "*) install="pacman -Syu --noconfirm --needed --quiet"
    packages="gnome-shell xorg-server-xvfb xorg-xwininfo imagemagick openbox desktop-file-utils procps-ng dbus which";;
  *) echo "unknown distribution"; exit 1;;
esac
for attempt in 1 2 3; do # a mirror sometimes hangs
  timeout 600 $install $packages > /tmp/install.txt 2>&1 && break
  echo "attempt $attempt: the packages did not come"; tail -5 /tmp/install.txt; [ $attempt -lt 3 ] || exit 1
done
command -v import > /dev/null || { printf '#!/bin/sh\nexec magick import "$@"\n' > /usr/local/bin/import; chmod +x /usr/local/bin/import; }
echo "sans-serif: $(fc-match sans-serif), monospace: $(fc-match monospace)"

useradd -m tester; chown tester /out
Xvfb :99 -screen 0 1440x900x24 > /dev/null 2>&1 & sleep 2
failed=0
for package in /packages/*.tar.gz; do
  exe="$(basename "$package" -linux-x64.tar.gz)"
  if su tester -c "cd ~ && SMOKE_INSIDE=1 DISPLAY=:99 LANG=C.UTF-8 timeout 180 dbus-run-session -- bash /src/scripts/smoke-linux.sh $package /out" > /tmp/$exe.txt 2>&1; then
    echo "ok      $exe  $(grep -oE '"[^"]+": \(' /tmp/$exe.txt | head -1 | tr -d '(:')  $(grep -A9 'missing libraries' /tmp/$exe.txt | grep 'not found' | awk '{ print $(NF-3) }' | sort -u | tr '\n' ' ')"
  else
    echo "FAILED  $exe"; sed 's/^/        /' /tmp/$exe.txt | tail -25; failed=1
  fi
  pkill -KILL -u tester; sleep 1
done
exit $failed
