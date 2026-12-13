#!/usr/bin/python3
"""Real pointer input into a nested KWin session, through org_kde_kwin_fake_input over the Wayland socket (no libraries; the compositor treats it as a device).
The compositor hands that interface only to programs a desktop entry names, matching the executable's path: `grant` writes that entry for this interpreter.

  linux-input.py grant                 write the desktop entry and the minimal applications menu under $XDG_DATA_HOME / $XDG_CONFIG_HOME
  linux-input.py offered               exit 0 when the compositor offers fake input to this interpreter
  linux-input.py move X Y | click [left|right] | click-at X Y [left|right]
  linux-input.py key COMBO...          press each combo such as ctrl+alt+d, Return, Escape, Tab (evdev keys, delivered to the focused window)
  linux-input.py type TEXT             type letters, digits and common punctuation
  linux-input.py output                print the output's size in pixels
  linux-input.py origin APP_INFO ONEAPP   find where the window's page starts on the output (by moving over it, read back through the harness's hovered flag) and print "X Y"
  linux-input.py click-on APP_INFO ONEAPP SELECTOR   move to the centre of the selector's element and press the left button there

Needs WAYLAND_DISPLAY and XDG_RUNTIME_DIR for the session. APP_INFO is the app's harness info file, ONEAPP the command that runs the `oneapp` tool (such as "dotnet cli/oneapp.dll").
"""
import json, os, shlex, socket, struct, subprocess, sys, time


IFACE = 'org_kde_kwin_fake_input'


def grant():
    exe = os.path.realpath(sys.executable)
    apps = os.path.join(os.environ['XDG_DATA_HOME'], 'applications')
    os.makedirs(apps, exist_ok=True)
    with open(os.path.join(apps, 'oneapp-input-helper.desktop'), 'w') as f:
        f.write('[Desktop Entry]\nType=Application\nName=Input helper\nExec=%s\nX-KDE-Wayland-Interfaces=%s\n' % (exe, IFACE))
    menus = os.path.join(os.environ['XDG_CONFIG_HOME'], 'menus')
    os.makedirs(menus, exist_ok=True)
    with open(os.path.join(menus, 'applications.menu'), 'w') as f:
        f.write('<!DOCTYPE Menu PUBLIC "-//freedesktop//DTD Menu 1.0//EN" "http://www.freedesktop.org/standards/menu-spec/menu-1.0.dtd">\n'
                '<Menu><Name>Applications</Name><DefaultAppDirs/><DefaultDirectoryDirs/><Include><All/></Include></Menu>\n')


class Wl:
    def __init__(self):
        self.s = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
        self.s.connect(os.environ['XDG_RUNTIME_DIR'] + '/' + os.environ['WAYLAND_DISPLAY'])
        self.buf = b''
        self.nid = 3
        self.globals = []
        self.seen = []
        self.send(1, 1, struct.pack('<I', 2))  # wl_display.get_registry -> 2
        self.roundtrip()

    @staticmethod
    def pad(b): return b + b'\0' * ((-len(b)) % 4)

    @staticmethod
    def string(v):
        b = v.encode() + b'\0'
        return struct.pack('<I', len(b)) + Wl.pad(b)

    def send(self, obj, op, args=b''):
        self.s.sendall(struct.pack('<II', obj, ((8 + len(args)) << 16) | op) + args)

    def events(self):
        while True:
            while len(self.buf) < 8:
                d = self.s.recv(65536)
                if not d: raise SystemExit('the compositor closed the connection')
                self.buf += d
            obj, w = struct.unpack('<II', self.buf[:8])
            size, op = w >> 16, w & 0xffff
            while len(self.buf) < size:
                self.buf += self.s.recv(65536)
            body, self.buf = self.buf[8:size], self.buf[size:]
            yield obj, op, body

    def roundtrip(self):
        cb = self.nid; self.nid += 1
        self.send(1, 0, struct.pack('<I', cb))
        for obj, op, body in self.events():
            if obj == cb and op == 0: return
            if obj == 2 and op == 0: self.globals.append(body)
            else: self.seen.append((obj, op, body))

    def bind_fake_input(self):
        for b in self.globals:
            n, = struct.unpack('<I', b[:4]); ln, = struct.unpack('<I', b[4:8])
            if b[8:8 + ln - 1].decode() == IFACE:
                v, = struct.unpack('<I', b[8 + ((ln + 3) & ~3):][:4])
                self.send(2, 0, struct.pack('<I', n) + self.string(IFACE) + struct.pack('<II', min(v, 5), self.nid))
                self.version = min(v, 5)
                self.fi = self.nid; self.nid += 1
                self.send(self.fi, 0, self.string('oneapp update proof') + self.string('drives the nested session'))
                self.roundtrip()
                return True
        return False

    def output_size(self):
        """The current mode of the first wl_output, in pixels, or None when the compositor shows none."""
        for b in self.globals:
            n, = struct.unpack('<I', b[:4]); ln, = struct.unpack('<I', b[4:8])
            if b[8:8 + ln - 1].decode() == 'wl_output':
                oid = self.nid; self.nid += 1
                self.send(2, 0, struct.pack('<I', n) + self.string('wl_output') + struct.pack('<II', 2, oid))
                self.seen = []
                self.roundtrip()
                for obj, op, body in self.seen:
                    if obj == oid and op == 1:       # mode(flags, width, height, refresh)
                        flags, w, h, _ = struct.unpack('<Iiii', body[:16])
                        if flags & 1: return w, h
        return None

    def move(self, x, y):
        if self.version >= 5:
            self.send(self.fi, 9, struct.pack('<ii', int(round(x * 256)), int(round(y * 256)))); self.roundtrip()
            return
        # Older compositors (KWin 5.27 offers version 4) have no absolute motion: run into the top-left corner, then move relatively.
        for dx, dy in ((-4000, -4000), (x, y)):
            self.send(self.fi, 1, struct.pack('<ii', int(round(dx * 256)), int(round(dy * 256)))); self.roundtrip()

    def click(self, btn=0x110):
        self.send(self.fi, 2, struct.pack('<II', btn, 1)); self.roundtrip(); time.sleep(0.06)
        self.send(self.fi, 2, struct.pack('<II', btn, 0)); self.roundtrip()


# Linux evdev key codes (input-event-codes.h); keyboard_key takes these, not X keysyms.
KEYS = {'esc': 1, 'escape': 1, 'minus': 12, 'backspace': 14, 'tab': 15, 'return': 28, 'enter': 28, 'ctrl': 29, 'shift': 42, 'slash': 53, 'period': 52,
        'comma': 51, 'alt': 56, 'space': 57, 'meta': 125, 'super': 125, 'up': 103, 'down': 108, 'left': 105, 'right': 106, 'home': 102, 'end': 107, 'delete': 111}
for _i, _c in enumerate('qwertyuiop'): KEYS[_c] = 16 + _i
for _i, _c in enumerate('asdfghjkl'): KEYS[_c] = 30 + _i
for _i, _c in enumerate('zxcvbnm'): KEYS[_c] = 44 + _i
for _i, _c in enumerate('1234567890'): KEYS[_c] = 2 + _i
for _i in range(12): KEYS['f%d' % (_i + 1)] = 59 + _i if _i < 10 else 87 + _i - 10
_PUNCT = {'/': 'slash', '.': 'period', ',': 'comma', '-': 'minus', ' ': 'space', '\n': 'return'}


def key_combo(w, combo):
    """Press the modifiers and the key in order, release in reverse."""
    codes = [KEYS[n.lower()] for n in combo.split('+')]
    for c in codes:
        w.send(w.fi, 10, struct.pack('<II', c, 1)); w.roundtrip(); time.sleep(0.03)
    for c in reversed(codes):
        w.send(w.fi, 10, struct.pack('<II', c, 0)); w.roundtrip(); time.sleep(0.03)


def type_text(w, text):
    for ch in text:
        if ch.isupper(): key_combo(w, 'shift+' + ch.lower())
        elif ch == '_': key_combo(w, 'shift+minus')
        elif ch in _PUNCT: key_combo(w, _PUNCT[ch])
        else: key_combo(w, ch)


def connect():
    w = Wl()
    if not w.bind_fake_input():
        raise SystemExit('the compositor does not offer %s to this program' % IFACE)
    return w


def harness(info, oneapp, *args):
    out = subprocess.run(shlex.split(oneapp) + list(args) + ['--app', info], capture_output=True, text=True).stdout
    try:
        return json.loads(out)
    except ValueError:
        return {}


def first_element(r):
    for key in ('matches', 'elements', 'results'):
        if isinstance(r.get(key), list) and r[key]:
            return r[key][0]
    return r if 'bounds' in r else None


def hovered(info, oneapp):
    """Whether the pointer is over the page. Asks for the hovered element itself: a plain query describes at most 200 elements in document order, so on a big page the one under the pointer was usually not among them."""
    r = harness(info, oneapp, 'query', '*', '--hovered', '--limit', '1')
    hit = r.get('count', 0) > 0
    if os.environ.get('ONEAPP_INPUT_DEBUG'):
        print('probe: hovered=%s' % hit, file=sys.stderr)
    return hit


def find_origin(w, info, oneapp):
    """Where the page's top-left corner is on the output: probe points (the middle first, then a grid) until one is over the page, then bisect each axis to the edge."""
    W, H = w.output_size() or (1280, 800)
    grid = sorted(((x, y) for x in range(60, W, 120) for y in range(60, H, 120)), key=lambda p: abs(p[0] - W / 2) + abs(p[1] - H / 2))
    seed = None
    for x, y in [(W // 2, H // 2)] + grid:
        w.move(x, y); time.sleep(0.15)
        if hovered(info, oneapp):
            seed = (x, y); break
    if seed is None:
        raise SystemExit('the pointer never reached the page: no window under the probes on a %dx%d output' % (W, H))

    def on_page(x, y):
        w.move(x, y); time.sleep(0.12)
        return hovered(info, oneapp)

    def edge(axis):
        at = lambda v: (v, seed[1]) if axis == 0 else (seed[0], v)
        if on_page(*at(0)): return 0
        lo, hi = 0, seed[axis]   # lo: off the page, hi: on it
        while hi - lo > 1:
            mid = (lo + hi) // 2
            if on_page(*at(mid)): hi = mid
            else: lo = mid
        return hi
    return edge(0), edge(1)


def main():
    cmd = sys.argv[1]
    if cmd == 'grant': return grant()
    if cmd == 'offered':
        w = Wl()
        sys.exit(0 if any(IFACE.encode() in b for b in w.globals) else 1)
    w = connect()
    if cmd == 'move': w.move(float(sys.argv[2]), float(sys.argv[3]))
    elif cmd == 'click-at':
        # move and click on one connection: a pointer that enters a surface and presses at once is not always taken by toolkit dialogs
        w.move(float(sys.argv[2]), float(sys.argv[3])); time.sleep(0.4); w.move(float(sys.argv[2]) + 1, float(sys.argv[3]) + 1); time.sleep(0.4); w.click({'left': 0x110, 'right': 0x111}[sys.argv[4] if len(sys.argv) > 4 else 'left'])
    elif cmd == 'click': w.click({'left': 0x110, 'right': 0x111}[sys.argv[2] if len(sys.argv) > 2 else 'left'])
    elif cmd == 'key':
        for combo in sys.argv[2:]: key_combo(w, combo)
    elif cmd == 'type': type_text(w, sys.argv[2])
    elif cmd == 'output': print(*(w.output_size() or ()))
    elif cmd == 'origin': print(*find_origin(w, sys.argv[2], sys.argv[3]))
    elif cmd == 'click-on':
        info, oneapp, selector = sys.argv[2:5]
        cache = os.path.join(os.environ['XDG_RUNTIME_DIR'], 'origin.json')
        if os.path.exists(cache):
            ox, oy = json.load(open(cache))
        else:
            ox, oy = find_origin(w, info, oneapp)
            json.dump([ox, oy], open(cache, 'w'))
        e = first_element(harness(info, oneapp, 'query', selector))
        if not e: raise SystemExit('no element matches ' + selector)
        b = e['bounds']
        x, y = ox + b['x'] + b['width'] / 2, oy + b['y'] + b['height'] / 2
        w.move(x, y); time.sleep(0.3)
        w.click()
        print('clicked %s at output %.0f,%.0f (page origin %d,%d)' % (selector, x, y, ox, oy))


if __name__ == '__main__':
    main()
