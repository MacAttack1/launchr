#!/usr/bin/bash
# Runs inside the image, in a container without a screen: LAUNCHR in the real gamescope, drawn by the processor, used with
# a controller made of software: start, a game, the quick menu over it, back. Pictures and logs go to /out.
set -x
useradd -m -u 1000 player
export XDG_RUNTIME_DIR=/run/user/1000 HOME=/home/player
mkdir -p $XDG_RUNTIME_DIR /tmp/.X11-unix; chmod 1777 /tmp/.X11-unix; chown player $XDG_RUNTIME_DIR; chmod 700 $XDG_RUNTIME_DIR
# A game in Steam's library, and a Steam that only starts it.
steam=$HOME/.local/share/Steam; game=$steam/steamapps/common/Kiln
mkdir -p "$game" "$HOME/.local/share/Nightglass" "$steam/config"
cp /usr/bin/kdialog "$game/kiln"
echo '"AppState" { "appid" "4242" "name" "Kiln" "StateFlags" "4" "installdir" "Kiln" "SizeOnDisk" "1000" }' > "$steam/steamapps/appmanifest_4242.acf"
echo "\"libraryfolders\" { \"0\" { \"path\" \"$steam\" \"apps\" { \"4242\" \"1000\" } } }" > "$steam/steamapps/libraryfolders.vdf"
echo '{"SetupDone":true,"SetupStep":9,"SeenVersion":"99","ShowPerformanceOverlay":true,"Language":"en"}' > "$HOME/.local/share/Nightglass/settings.json"
cat > /tmp/steam <<S
#!/usr/bin/bash
echo "\$*" >> /tmp/steam.log
case "\$*" in *rungameid*|*applaunch*) QT_QPA_PLATFORM=xcb exec "$game/kiln" --title Kiln --msgbox "This stands for a game" --geometry 900x600 ;; esac
S
chmod 755 /tmp/steam; mount --bind /tmp/steam /usr/bin/steam
# LAUNCHR takes this machine for a Legion Go S. Its upper left button, for the main menu, is Guide; the upper right one Guide and A.
echo '{"FrameLimit":45}' > "$HOME/.local/share/Nightglass/graphics.json" # set on an earlier day
mkdir -p $HOME/Pictures; cp /usr/share/pixmaps/*.png $HOME/Pictures/ || true
for f in "sys_vendor LENOVO" "product_name 83L3" "product_version Legion Go S 8APU1"; do echo "${f#* }" > "/tmp/dmi-${f%% *}"; mount --bind "/tmp/dmi-${f%% *}" "/sys/class/dmi/id/${f%% *}"; done
chown -R player $HOME; touch /tmp/steam.log; chmod 666 /tmp/steam.log
chmod 666 /dev/udmabuf /dev/uinput; ls -la /dev/udmabuf /dev/uinput /dev/dri
mkfifo /tmp/pad; chmod 666 /tmp/pad; python3 /test/pad.py <> /tmp/pad > /out/pad.txt 2>&1 &
sleep 1; chmod 666 /dev/input/event*
cat > /tmp/inside <<'I'
#!/usr/bin/bash
env | grep -E 'DISPLAY|GAMESCOPE'
python3 /test/player.py > /out/player.txt 2>&1 &
{ for t in gio busctl flatpak xdg-open coredumpctl journalctl; do command -v $t || echo "MISSING $t"; done; touch $HOME/old.txt; gio trash -- $HOME/old.txt; ls -A $HOME/.local/share/Trash/files; flatpak remotes; for k in video/mp4 application/pdf text/plain audio/mpeg; do echo "$k $(xdg-mime query default $k)"; done; } > /out/tools.txt 2>&1
/usr/lib/launchr/Nightglass.Session.Linux --software > /out/session.txt 2>&1 &
# 3 is everything that is on the screen, with the windows over the game.
shot() { rm -f /tmp/gamescope.png; xprop -root -f GAMESCOPECTRL_DEBUG_REQUEST_SCREENSHOT 32c -set GAMESCOPECTRL_DEBUG_REQUEST_SCREENSHOT 3; sleep 3; cp /tmp/gamescope.png "/out/gamescope-$1.png"
    # What each window has drawn itself. These are the ones to judge by: without a graphics card gamescope copies a window's
    # picture buffer once and shows that old copy again when the buffer comes back (vulkan_create_texture_from_wlr_buffer
    # behind s_BufferMemos), so its own pictures are right about places and order, not about the newest contents.
    n=0; xwininfo -root -children | grep -oE "^ +0x[0-9a-f]+" | while read -r id; do
        about=$(xwininfo -id "$id"); [[ $about == *IsViewable* && $about =~ Width:\ ([0-9]+) && ${BASH_REMATCH[1]} -gt 300 ]] || continue
        ffmpeg -nostdin -v error -y -f x11grab -window_id $((id)) -i "$DISPLAY" -frames:v 1 "/out/own-$1-$((++n)).png"
    done; }
pad() { echo "$1" > /tmp/pad; sleep "$2"; }
for i in {1..40}; do pgrep -f Nightglass.Launcher.Linux > /dev/null && break; sleep 1; done
sleep 14; shot 1-home
pad a 12; shot 2-game; ps axo pid,args | grep kiln
pad guide+a 6; xwininfo -root -tree > /out/tree.txt; shot 3-quick-menu-over-game
pad rb 3; shot 3b-music; pad down 1; pad a 2; pad right 1; pad a 2
pad b 4; shot 4-game-again
xprop -root > /out/xprop.txt 2>&1
# A launcher that crashes during a game starts again behind it, and comes back when the game ends.
pkill -KILL -f Nightglass.Launcher.Linux; sleep 14; shot 4b-game-after-crash
pad guide 4; shot 4c-main-menu-after-crash; pad guide 3
pad guide 3; for i in 1 2 3 4 5; do pad down .5; done; pad a 2; shot 4d-exit-game; pad a 8
pgrep -x kiln && { echo "The game did not close from the main menu"; pkill -x kiln; sleep 8; } > /out/exit.txt
shot 5-home-again
pad guide 4; shot 6-main-menu
for i in 1 2 3 4; do pad down .5; done; pad a 4; shot 6b-media
pad guide 3; for i in 1 2 3 4 5; do pad down .5; done; pad a 4; shot 6c-storage
pad guide 3; pad down .5; pad up .5; pad a 3; pad guide 2
pad b 3; for i in 1 2 3 4; do pad rb 1; done; sleep 2; shot 7-stores
# The second store is Epic: its sign-in page is a program of its own.
pad right 1; pad a 25; shot 8-sign-in; xwininfo -root -tree > /out/tree-sign-in.txt
pad b 4; shot 9-back
ps axo pid,args > /out/ps.txt
I
chmod 755 /tmp/inside; chmod 777 /out
runuser -u player -- env HOME=$HOME XDG_RUNTIME_DIR=$XDG_RUNTIME_DIR dbus-run-session -- timeout 430 gamescope --backend headless -W 1280 -H 800 --xwayland-count 1 --steam -- /tmp/inside > /out/gamescope.txt 2>&1
cp $HOME/.local/share/Nightglass/logs/*.log /tmp/steam.log /out/ || true
ls -la /out
