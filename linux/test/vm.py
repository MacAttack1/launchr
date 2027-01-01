#!/usr/bin/env python3
"""Starts the ISO in a virtual machine, installs with the keys a person would press, starts the installed system and
takes pictures. Usage: vm.py <iso> <folder for pictures and logs> <folder with room for the disk>

A test unit goes in through the machine's firmware table (systemd credentials), so the image that is tested is the one
that people get. It gives a root shell on a socket."""
import base64, json, os, shutil, socket, subprocess, sys, time

iso, out, room = sys.argv[1:4]
os.makedirs(out, exist_ok=True)
disk = f"{room}/disk.raw"
UNIT = """[Unit]
Description=Shell for the test
DefaultDependencies=no
After=dev-virtio\\x2dports-ci.device
Requires=dev-virtio\\x2dports-ci.device
[Service]
ExecStart=/usr/bin/bash -c 'exec bash --noprofile --norc <>/dev/virtio-ports/ci >&0 2>&0'
Restart=always
RestartSec=1
"""
WANTS = "[Unit]\nWants=ci-shell.service\n"


def credential(name, text):
    return ["-smbios", f"type=11,value=io.systemd.credential.binary:{name}={base64.b64encode(text.encode()).decode()}"]


class Machine:
    def __init__(self, name, with_iso):
        self.name, self.count = name, 0
        for s in ("qmp", "ci"):
            if os.path.exists(f"{room}/{s}.sock"): os.remove(f"{room}/{s}.sock")
        if not os.path.exists(f"{room}/vars.fd"): shutil.copy("/usr/share/OVMF/OVMF_VARS_4M.fd", f"{room}/vars.fd")
        args = ["qemu-system-x86_64", "-machine", "q35,accel=kvm", "-cpu", "host", "-m", "8G", "-smp", "4", "-display", "none",
                "-drive", "if=pflash,format=raw,readonly=on,file=/usr/share/OVMF/OVMF_CODE_4M.fd", "-drive", f"if=pflash,format=raw,file={room}/vars.fd",
                "-device", "virtio-vga,xres=1280,yres=800", "-device", "qemu-xhci", "-device", "usb-tablet",
                "-drive", f"id=nvme,if=none,format=raw,file={disk},discard=unmap,cache=unsafe", "-device", "nvme,drive=nvme,serial=1",
                "-nic", "user,model=virtio-net-pci", "-audiodev", "none,id=a", "-device", "intel-hda", "-device", "hda-duplex,audiodev=a",
                "-device", "virtio-serial", "-chardev", f"socket,id=ci,path={room}/ci.sock,server=on,wait=off", "-device", "virtserialport,chardev=ci,name=ci",
                "-qmp", f"unix:{room}/qmp.sock,server=on,wait=off", "-serial", f"file:{out}/{name}-serial.txt"]
        args += credential("systemd.extra-unit.ci-shell.service", UNIT) + credential("systemd.unit-dropin.sysinit.target", WANTS)
        if with_iso: args += ["-drive", f"id=stick,if=none,format=raw,readonly=on,file={iso}", "-device", "usb-storage,drive=stick,removable=on,bootindex=0"]
        self.process = subprocess.Popen(args)
        self.qmp = self.connect("qmp"); self.qmp_file = self.qmp.makefile("rw")
        self.qmp_file.readline(); self.ask("qmp_capabilities")
        self.ci = self.connect("ci"); self.ci.settimeout(20)

    def connect(self, name):
        for _ in range(100):
            try:
                s = socket.socket(socket.AF_UNIX); s.connect(f"{room}/{name}.sock"); return s
            except OSError: time.sleep(0.2)
        raise SystemExit("The virtual machine did not start")

    def ask(self, command, **arguments):
        self.qmp_file.write(json.dumps({"execute": command, "arguments": arguments}) + "\n"); self.qmp_file.flush()
        while True:
            answer = json.loads(self.qmp_file.readline())
            if "event" not in answer: return answer

    def shot(self, what):
        self.count += 1
        file = f"{out}/{self.name}-{self.count:02}-{what}.png"
        print("picture", what, self.ask("screendump", filename=file, format="png").get("error", ""), flush=True); time.sleep(1)

    def key(self, *keys, wait=2.0):
        self.ask("send-key", keys=[{"type": "qcode", "data": k} for k in keys]); time.sleep(wait)

    def run(self, command, timeout=20):
        """The output of a command in the machine, or None when there is no answer yet."""
        mark = f"done{time.time_ns()}"
        try:
            self.ci.settimeout(0.05)
            try:
                while self.ci.recv(65536): pass
            except OSError: pass
            self.ci.settimeout(timeout)
            self.ci.sendall(f"( {command} ) 2>&1 </dev/null; echo {mark[:4]}''{mark[4:]} $?\n".encode())
            text, end = b"", time.time() + timeout
            while time.time() < end:
                text += self.ci.recv(65536)
                if f"{mark} ".encode() in text: return text.decode(errors="replace").split(mark)[0].strip()
        except OSError: pass
        return None

    def wait(self, command, seconds, every=5):
        end = time.time() + seconds
        while time.time() < end:
            if self.process.poll() is not None: raise SystemExit("The virtual machine stopped")
            if (self.run(command) or "").strip().endswith("yes"): return True
            time.sleep(every)
        return False

    def report(self):
        for name, command in {
            "journal": "journalctl -b --no-pager -o short-monotonic | tail -n 6000", "failed": "systemctl --failed --no-pager; runuser -u player -- env XDG_RUNTIME_DIR=/run/user/1000 systemctl --user --failed --no-pager",
            "launchr": "tail -n 200 /home/player/.local/share/Nightglass/logs/*", "processes": "ps axo user,pid,args | grep -v ' \\['", "bootc": "bootc status; df -h; lsblk -f; ls -la /etc/sddm.conf.d; cat /etc/sddm.conf.d/*",
        }.items():
            with open(f"{out}/{self.name}-{name}.txt", "w") as f: f.write(self.run(command, 60) or "no answer")

    def stop(self):
        self.run("sync; systemctl poweroff", 10)
        try: self.process.wait(90)
        except subprocess.TimeoutExpired: self.process.kill(); self.process.wait()


def running(program): return f"pgrep -f '^/usr/lib/launchr/Nightglass.{program}.Linux' >/dev/null && echo yes"


problems = []
def check(name, good):
    print(("ok      " if good else "PROBLEM ") + name, flush=True)
    if not good: problems.append(name)
    return good


subprocess.run(["truncate", "-s", "64G", disk], check=True)
m = Machine("iso", True)
if check("the installer starts", m.wait(running("Installer"), 420)):
    time.sleep(15); m.shot("welcome")
    m.key("ret", wait=4); m.shot("disk")
    m.key("ret", wait=3); m.shot("warning")
    m.key("down"); m.key("ret", wait=5); m.shot("work")
    log = "cat /home/player/.local/share/Nightglass/logs/installer*"
    # GitHub's machines differ: this took 11 minutes on one and more than 20 on another.
    for i in range(100):
        if m.wait(f"{log} | grep -q 'It ended with' && echo yes", 30): break
        if i in (2, 8): m.shot("work")
    time.sleep(3); m.shot("end")
    check("the installation ends well", "It ended with 0" in (m.run(log) or "")) or print("The last it said:", (m.run(f"{log} | tail -n 3; pgrep -a bootc") or "nothing"))
else: m.shot("nothing")
m.report(); m.stop()

if not problems:
    m = Machine("installed", False)
    if check("LAUNCHR starts from the disk", m.wait(running("Launcher"), 600)):
        time.sleep(25); m.shot("first-start")
        m.key("ctrl", "alt", "shift", "q", wait=5); m.shot("quick-menu"); m.key("esc", wait=3)
        m.run("systemctl start --no-block launchr-update.service")
        state = "jq -r .State /var/lib/launchr/updates/status.json"
        check("the update part answers", m.wait(f"{state} | grep -qxE 'UpToDate|Downloading|Ready' && echo yes", 180)); print(m.run("cat /var/lib/launchr/updates/status.json"))
        user = "runuser -u player -- env XDG_RUNTIME_DIR=/run/user/1000 DBUS_SESSION_BUS_ADDRESS=unix:path=/run/user/1000/bus"
        m.run("systemctl start launchr-session@desktop.service")
        check("Desktop Mode starts", m.wait("pgrep plasmashell >/dev/null && echo yes", 120)); time.sleep(25); m.shot("desktop")
        m.run("systemctl start launchr-session@game.service")
        check("LAUNCHR comes back", m.wait(running("Launcher"), 120)); time.sleep(15); m.shot("back")
        # From a service of the person, which is where gamescope's session runs LAUNCHR.
        power = m.run(f"{user} systemd-run --user --quiet --wait --pipe systemctl --no-ask-password start launchr-power@Balanced.service; echo $?; cat /run/launchr/power", 60) or "no answer"
        print(power); check("the person may choose a power profile", power.split() == ["0", "Balanced"])
        # The published system is usually older than this one, which the update part refuses. It still shows that downloading works.
        staged = "bootc status --json | jq -r '.status.staged.image.version // empty'"
        m.wait("[ $(systemctl show -P ActiveState launchr-update.service) = activating ] || echo yes", 1200)
        m.run(f"[ -n \"$({staged})\" ] || systemd-run --unit=try-upgrade bootc upgrade")
        check("an update can be downloaded", m.wait(f"[ -n \"$({staged})\" ] && echo yes", 1500, 10)); print(m.run(staged), m.run("journalctl -u try-upgrade -u launchr-update --no-pager | tail -n 5"))
    else: m.shot("nothing")
    m.report(); m.stop()
print("Problems: " + (", ".join(problems) or "none"))
sys.exit(1 if problems else 0)
