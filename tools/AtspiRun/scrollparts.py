#!/usr/bin/python3
"""Reads a scroll container's parts the way a screen reader does, through libatspi: the tree (roles, names, selected, enabled) before and after the Down button
and the last marker are activated.  usage: scrollparts.py APP_NAME"""
import sys, time, gi
gi.require_version('Atspi', '2.0')
from gi.repository import Atspi
want = sys.argv[1].lower()


def app():
    d = Atspi.get_desktop(0)
    for i in range(d.get_child_count()):
        a = d.get_child_at_index(i)
        if want in (a.get_name() or '').lower():
            return a


def lines():
    out = []
    def walk(o, depth):
        s = o.get_state_set()
        flags = [n for n, t in (('selected', Atspi.StateType.SELECTED), ('enabled', Atspi.StateType.ENABLED), ('focusable', Atspi.StateType.FOCUSABLE)) if s.contains(t)]
        out.append('%s%s %r [%s]' % ('  ' * depth, o.get_role_name(), o.get_name(), ','.join(flags)))
        for i in range(o.get_child_count()):
            walk(o.get_child_at_index(i), depth + 1)
    walk(app(), 0)
    return out


def find(name):
    hit = []
    def walk(o):
        if o.get_name() == name and 'Action' in o.get_interfaces():
            hit.append(o)
        for i in range(o.get_child_count()):
            walk(o.get_child_at_index(i))
    walk(app())
    return hit[0]


def act(name):
    print('\n### do_action on %r' % name, flush=True)
    Atspi.Action.do_action(find(name), 0)
    time.sleep(1.0)


for _ in range(100):
    if app() is not None: break
    time.sleep(0.3)
time.sleep(1.5)
print('### initial'); print('\n'.join(lines()), flush=True)
act('Down'); print('\n'.join(lines()), flush=True)
act('Four'); print('\n'.join(lines()), flush=True)
