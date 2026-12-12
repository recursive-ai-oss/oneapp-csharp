#!/usr/bin/python3
"""Uses a sample the way a screen-reader user does, through libatspi and real keyboard input into the nested compositor, and prints what the client sees.

  drive.py APP_NAME            Jotter: Tab to the new-line field, type a line, Enter (a row appears), Tab to its Delete button, Enter (the row goes)
"""
import os, subprocess, sys, time, gi
gi.require_version('Atspi', '2.0')
from gi.repository import Atspi

HERE = os.path.dirname(os.path.abspath(__file__))
INPUT = os.path.join(HERE, '..', 'linux-input.py')
want = sys.argv[1].lower()


def app():
    d = Atspi.get_desktop(0)
    for i in range(d.get_child_count()):
        a = d.get_child_at_index(i)
        if want in (a.get_name() or '').lower():
            return a
    return None


def walk(o, f, depth=0):
    f(o, depth)
    for i in range(o.get_child_count()):
        walk(o.get_child_at_index(i), f, depth + 1)


def focused():
    out = []
    def f(o, d):
        if o.get_state_set().contains(Atspi.StateType.FOCUSED):
            out.append(o)
    walk(app(), f)
    return out


def describe(o):
    s = '%s %r' % (o.get_role_name(), o.get_name())
    if 'Text' in o.get_interfaces():
        s += ' text=%r caret=%d' % (Atspi.Text.get_text(o, 0, -1), Atspi.Text.get_caret_offset(o))
    return s


def tree():
    lines = []
    def f(o, d):
        lines.append('  ' * d + describe(o) + ('  [focused]' if o.get_state_set().contains(Atspi.StateType.FOCUSED) else ''))
    walk(app(), f)
    return lines


def key(*k): subprocess.run([sys.executable, INPUT, 'key', *k], check=True); time.sleep(0.6)
def typ(t): subprocess.run([sys.executable, INPUT, 'type', t], check=True); time.sleep(0.6)
def say(t): print('\n### ' + t, flush=True)


for _ in range(100):
    if app() is not None: break
    time.sleep(0.2)
else:
    sys.exit('the app never appeared on the accessibility bus')
time.sleep(2)
subprocess.run([sys.executable, INPUT, 'grant'], check=True)
if want.startswith('big'):
    # The long page: the client follows typing in the focused field; the tree has a thousand-odd objects and the field is the only one that changes.
    n = []
    walk(app(), lambda o, d: n.append(o))
    say('objects on the bus: %d' % len(n))
    print('focus:', [describe(o) for o in focused()], flush=True)
    say('type "xyz"'); typ('xyz'); print('focus:', [describe(o) for o in focused()], flush=True)
    say('Backspace'); key('BackSpace'); print('focus:', [describe(o) for o in focused()], flush=True)
    sys.exit(0)
if want.startswith('scroll parts'):
    # The scroll container: the client lists the tab list, its tabs and the two buttons; Tab reaches the Down button (the tabs and the disabled Up button
    # come first), Enter scrolls a page and the selected tab follows; then the Four tab is activated through its action.
    def parts():
        out = []
        def f(o, d):
            if o.get_role_name() in ('page tab list', 'page tab', 'push button', 'landmark', 'link'):
                st = o.get_state_set()
                out.append('%s%s %r%s%s%s' % ('  ' * (1 if o.get_role_name() == 'page tab' else 0), o.get_role_name(), o.get_name(),
                    ' selected' if st.contains(Atspi.StateType.SELECTED) else '', ' enabled' if st.contains(Atspi.StateType.ENABLED) else ' DISABLED',
                    ' focused' if st.contains(Atspi.StateType.FOCUSED) else ''))
        walk(app(), f)
        return out
    def find(role, name):
        hit = []
        walk(app(), lambda o, d: hit.append(o) if o.get_role_name() == role and o.get_name() == name else None)
        return hit[0] if hit else None
    say('parts at start'); print('\n'.join(parts()), flush=True)
    say('Tab x5 reaches the Down button')
    for n in range(5):
        key('Tab')
    print('focus:', [describe(o) for o in focused()], flush=True)
    say('Enter on Down scrolls one page'); key('Return'); time.sleep(1); print('\n'.join(parts()), flush=True)
    say('do the click action of the Four tab')
    Atspi.Action.do_action(find('page tab', 'Four'), 0); time.sleep(1); print('\n'.join(parts()), flush=True)
    sys.exit(0)
if want.startswith('accessible data'):
    # The table, the links and the labelled field: a button for each edit, pressed with the keyboard; the client reads the tree after each.
    def press(name):
        for n in range(12):
            key('Tab')
            f = focused()
            if f and f[0].get_name() == name:
                break
        else:
            sys.exit('no button named ' + name)
        key('Return')
        time.sleep(1)
        print('pressed %r' % name, flush=True)
    say('tree at start'); print('\n'.join(tree()), flush=True)
    for name in ('Edit cell', 'Add row', 'Remove row', 'Add link', 'Rename label'):
        say(name); press(name); print('\n'.join(tree()), flush=True)
    sys.exit(0)
say('tree at start'); print('\n'.join(tree()), flush=True)
say('Tab to the new-line field')
for n in range(8):
    key('Tab')
    f = focused()
    print('Tab %d -> focus: %s' % (n + 1, [describe(o) for o in f]), flush=True)
    if f and f[0].get_name() == 'New line': break
say('type "milk"'); typ('milk'); print('focus:', [describe(o) for o in focused()], flush=True)
say('Enter adds a row'); key('Return'); time.sleep(1); print('\n'.join(tree()), flush=True)
say('Tab to the new row\'s Delete button')
for n in range(6):
    key('Tab'); f = focused(); print('Tab %d -> focus: %s' % (n + 1, [describe(o) for o in f]), flush=True)
    if f and f[0].get_name() == 'Delete line': break
say('Enter removes the row'); key('Return'); time.sleep(1); print('\n'.join(tree()), flush=True)
