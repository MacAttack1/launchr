#!/usr/bin/bash
# Runs inside the image, in a container without a screen: LAUNCHR in the real gamescope, drawn by the processor.
# Pictures and logs go to /out.
set -x
useradd -m -u 1000 player
export XDG_RUNTIME_DIR=/run/user/1000 HOME=/home/player
mkdir -p $XDG_RUNTIME_DIR /tmp/.X11-unix; chmod 1777 /tmp/.X11-unix; chown player $XDG_RUNTIME_DIR; chmod 700 $XDG_RUNTIME_DIR
cat > /tmp/inside <<'I'
#!/usr/bin/bash
env | grep -E 'DISPLAY|GAMESCOPE' 
/usr/lib/launchr/Nightglass.Session.Linux --software > /out/session.txt 2>&1 &
sleep 25
gamescopectl screenshot /out/gamescope-1.png; sleep 3
xprop -root > /out/xprop.txt 2>&1
ps axo pid,args > /out/ps.txt
I
chmod 755 /tmp/inside; chmod 777 /out
runuser -u player -- env HOME=$HOME XDG_RUNTIME_DIR=$XDG_RUNTIME_DIR dbus-run-session -- timeout 90 gamescope --backend headless -W 1280 -H 800 --xwayland-count 1 --steam -- /tmp/inside > /out/gamescope.txt 2>&1
cp -r $HOME/.local/share/Nightglass/logs /out/ || true
ls -la /out
