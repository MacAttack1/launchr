#!/usr/bin/bash
# Changes Bazzite's image into LAUNCHR's. Every change to one of its files checks that the file is as expected, so that
# a new Bazzite that works differently stops the build instead of making a system that does not start.
set -euxo pipefail
need() { command -v "$1" >/dev/null || { echo "missing: $1"; exit 1; }; }

# What the launcher uses.
missing=()
for p in webkit2gtk4.1 alsa-lib pipewire-alsa jq; do rpm -q "$p" >/dev/null || missing+=("$p"); done
(( ${#missing[@]} == 0 )) || dnf5 -y install "${missing[@]}"
for c in ffmpeg gamescope gamescopectl gamescope-session-plus kwin_wayland spectacle wpctl udisksctl bluetoothctl nmcli rfkill umu-run steam bootc inputplumber lsblk; do need $c; done
ls /usr/share/gamescope-session-plus/bootstrap_steam.tar.zst

# ---- The session
test -e /usr/share/wayland-sessions/plasma.desktop
test -e /usr/lib/systemd/user/gamescope-session-plus@.service
systemctl enable launchr-user.service launchr-boot.service launchr-update.timer launchr-update.path
# No BIOS or controller firmware update without being asked. Bazzite leaves Valve's two services off, and fwupd only fetches its
# lists by itself; this notices if that ever changes.
systemctl disable jupiter-biosupdate.service jupiter-controller-update.service
for s in jupiter-biosupdate.service jupiter-controller-update.service; do [[ $(systemctl is-enabled $s) == disabled ]]; done
if grep -rhsE '^Exec.*fwupdmgr.* (update|upgrade|install)' /usr/lib/systemd/system /etc/systemd/system ||
    grep -E 'systemctl (enable|unmask).*jupiter-(bios|controller-)update' /usr/libexec/bazzite-hardware-setup; then echo "Something updates firmware unasked"; exit 1; fi
# LAUNCHR answers the power key; the news and the updater of Steam's screen have no place here.
systemctl --global disable steamos-powerbuttond.service gamemode-news-hook.service || true
# Steam starts when a game needs it, not with the desktop.
rm -f /etc/xdg/autostart/steam.desktop

# ---- Controllers: InputPlumber gives every handheld, the Steam Deck too, the same Xbox controller without Steam
deck=/usr/share/inputplumber/devices/50-steam_deck.yaml
grep -q '^  auto_manage: false' $deck
sed -i 's/^  auto_manage: false/  auto_manage: true/' $deck
grep -q 'auto_manage: true' /usr/share/inputplumber/devices/50-legion_go_s.yaml
setup=/usr/libexec/bazzite-hardware-setup
grep -A6 'if /usr/libexec/hwsupport/valve-hardware' $setup | grep -q 'mask inputplumber.service'
python3 - $setup <<'P'
import sys
path = sys.argv[1]; text = open(path).read()
start = text.index("if /usr/libexec/hwsupport/valve-hardware; then\n      echo"); end = text.index("systemctl enable --now vpower.service", start)
part = text[start:end]
for line in ("systemctl stop inputplumber.service", "systemctl mask inputplumber.service"):
    assert part.count(line) == 1, line
    part = part.replace(line, line.replace("stop", "start").replace(" mask", " unmask"))
open(path, "w").write(text[:start] + part + text[end:])
P
bash -n $setup
ls /usr/lib/udev/rules.d | grep -i steam

# ---- The name of the system, for its menus. ID stays, because Bazzite's own tools ask for it.
sed -i 's/^PRETTY_NAME=.*/PRETTY_NAME="LAUNCHR"/' /usr/lib/os-release
chmod -R a+rX /usr/lib/launchr
chmod 755 /usr/lib/launchr/Nightglass.{Launcher,Session,SignIn,Installer}.Linux
mkdir -p /usr/share/doc/launchr
cp /usr/lib/launchr/LICENSES.md /usr/share/doc/launchr/ 2>/dev/null || true
rm -rf /var/cache/* /var/log/dnf* /var/lib/dnf
