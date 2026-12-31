"""An Xbox controller made of software. Reads lines such as "a", "guide+a" or "wait 3" and presses the buttons."""
import fcntl, struct, sys, time
CODES = {"a": 0x130, "b": 0x131, "x": 0x133, "y": 0x134, "lb": 0x136, "rb": 0x137, "back": 0x13A, "start": 0x13B, "guide": 0x13C, "ls": 0x13D, "rs": 0x13E}
HATS = {"left": (16, -1), "right": (16, 1), "up": (17, -1), "down": (17, 1)}
f = open("/dev/uinput", "wb", buffering=0)
for bit in (1, 3): fcntl.ioctl(f, 0x40045564, bit)
for code in CODES.values(): fcntl.ioctl(f, 0x40045565, code)
for axis in (0, 1, 2, 3, 4, 5, 16, 17):
    fcntl.ioctl(f, 0x40045567, axis)
    most = 1 if axis > 15 else 255 if axis in (2, 5) else 32767
    fcntl.ioctl(f, 0x401C5504, struct.pack("<HHiiiiii", axis, 0, 0, 0 if axis in (2, 5) else -most, most, 0, 0, 0))
fcntl.ioctl(f, 0x405C5503, struct.pack("<HHHH80sI", 3, 0x045E, 0x028E, 1, b"Microsoft X-Box 360 pad", 0))
fcntl.ioctl(f, 0x5501)
def send(kind, code, value): f.write(struct.pack("<qqHHi", 0, 0, kind, code, value)); f.write(struct.pack("<qqHHi", 0, 0, 0, 0, 0))
def press(name, down): send(3, HATS[name][0], HATS[name][1] if down else 0) if name in HATS else send(1, CODES[name], int(down))
for line in sys.stdin:
    line = line.strip()
    if line.startswith("wait "): time.sleep(float(line[5:])); continue
    names = line.split("+")
    for n in names: press(n, True); time.sleep(0.12)
    for n in reversed(names): press(n, False); time.sleep(0.05)
    time.sleep(0.4)
