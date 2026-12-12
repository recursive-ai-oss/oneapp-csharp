#!/usr/bin/python3
"""Walks the accessibility tree the way an assistive technology does, through libatspi (a released client library). usage: dump.py [app-name-filter]"""
import sys, gi
gi.require_version('Atspi', '2.0')
from gi.repository import Atspi
want = sys.argv[1] if len(sys.argv) > 1 else None
def states(o):
    s = o.get_state_set()
    names = [t.value_nick for t in (Atspi.StateType.FOCUSED, Atspi.StateType.FOCUSABLE, Atspi.StateType.ACTIVE, Atspi.StateType.ENABLED, Atspi.StateType.SENSITIVE, Atspi.StateType.EDITABLE, Atspi.StateType.CHECKED, Atspi.StateType.SHOWING) if s.contains(t)]
    return ','.join(names)
def walk(o, depth):
    try:
        role = o.get_role_name(); name = o.get_name(); n = o.get_child_count()
        ifaces = [i for i in ('Action', 'Text', 'EditableText', 'Component', 'Value') if i in o.get_interfaces()]
    except Exception as e:
        print('  ' * depth + '(error %s)' % e); return
    extra = ''
    if 'Action' in ifaces:
        a = o.get_action_iface(); extra += ' actions=%s' % [a.get_action_name(i) for i in range(a.get_n_actions())]
    if 'Text' in ifaces and role not in ('static',):
        extra += " text=%r caret=%d" % (Atspi.Text.get_text(o, 0, -1), Atspi.Text.get_caret_offset(o))
    print('%s%s %r [%s]%s' % ('  ' * depth, role, name, states(o), extra))
    for i in range(n):
        walk(o.get_child_at_index(i), depth + 1)
desk = Atspi.get_desktop(0)
for i in range(desk.get_child_count()):
    app = desk.get_child_at_index(i)
    if want and want.lower() not in (app.get_name() or '').lower(): continue
    print('APP', app.get_name(), '(%s)' % app.get_toolkit_name() if hasattr(app, 'get_toolkit_name') else '')
    walk(app, 1)
