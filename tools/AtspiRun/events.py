#!/usr/bin/python3
"""Listens for accessibility events the way a screen reader does, through libatspi, and prints one line per event. usage: events.py SECONDS"""
import sys, time, gi
gi.require_version('Atspi', '2.0')
from gi.repository import Atspi, GLib
secs = float(sys.argv[1]) if len(sys.argv) > 1 else 20
def on_event(e):
    src = e.source
    try:
        app = src.get_application().get_name(); role = src.get_role_name(); name = src.get_name()
    except Exception as ex:
        app, role, name = '?', '?', '?'
    extra = ''
    if e.type.startswith('object:text-changed') or e.type.startswith('object:children-changed'):
        extra = ' any=%r' % (e.any_data.get_string() if e.any_data is not None and e.any_data.holds(str) else None) if False else ''
    print('%7.2f %-42s detail1=%d detail2=%d  %s %r %r%s' % (time.time() - t0, e.type, e.detail1, e.detail2, app, role, name, extra), flush=True)
t0 = time.time()
l = Atspi.EventListener.new(on_event)
for t in ('object:state-changed:focused', 'object:state-changed:active', 'focus:', 'window:activate', 'window:create', 'window:destroy', 'object:children-changed:add',
          'object:children-changed:remove', 'object:property-change:accessible-name', 'object:text-changed:insert', 'object:text-changed:delete',
          'object:text-caret-moved', 'object:state-changed:showing', 'object:selection-changed', 'object:state-changed:selected',
          'object:state-changed:enabled', 'object:state-changed:sensitive'):
    l.register(t)
loop = GLib.MainLoop()
GLib.timeout_add(int(secs * 1000), loop.quit)
print('listening', flush=True)
loop.run()
