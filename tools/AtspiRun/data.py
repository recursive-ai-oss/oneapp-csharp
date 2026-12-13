#!/usr/bin/python3
"""Drives the AccessibleData sample (started with --serve) the way a screen reader does, through libatspi: finds the table, asks how many rows it has,
reads the last row, presses Add row, Edit cell and Remove row, and prints what the client saw and how long each step took.

  data.py START_EPOCH     START_EPOCH is the time the app was started (seconds since the epoch), so the first look is timed from it
"""
import sys, time, gi
gi.require_version('Atspi', '2.0')
from gi.repository import Atspi, GLib

start = float(sys.argv[1]) if len(sys.argv) > 1 else time.time()


def now():
    return time.time() - start


def find_app(timeout=300):
    end = time.time() + timeout
    while time.time() < end:
        d = Atspi.get_desktop(0)
        for i in range(d.get_child_count()):
            a = d.get_child_at_index(i)
            if 'accessible' in (a.get_name() or '').lower():
                return a
        time.sleep(0.05)
    raise SystemExit('the app never appeared')


def walk_small(o, want, depth=0):
    """Finds an object by role and name without going into the table (which can have a hundred thousand rows)."""
    role = o.get_role_name()
    if role in want[0] and (o.get_name() or '') == want[1]:
        return o
    if role == 'table' or depth > 8:
        return None
    for i in range(o.get_child_count()):
        c = o.get_child_at_index(i)
        f = walk_small(c, want, depth + 1)
        if f is not None:
            return f
    return None


def find_table(o, depth=0):
    if o.get_role_name() == 'table':
        return o
    if depth > 4:
        return None
    for i in range(o.get_child_count()):
        f = find_table(o.get_child_at_index(i), depth + 1)
        if f is not None:
            return f
    return None


def press(app, name):
    b = walk_small(app, (('push button', 'button'), name))
    assert b is not None, 'no button ' + name
    try:
        Atspi.Action.do_action(b, 0)
    except GLib.Error:
        # The press runs the page's handler and the page's layout before it answers, which can take longer than a client waits on a page this big;
        # what it did is read back from the table, so the client goes on once the app is idle again.
        time.sleep(3)



def rows(t):
    return Atspi.Table.get_n_rows(t)


def cell(t, r, c):
    try:
        o = Atspi.Table.get_accessible_at(t, r, c)
        return o.get_name() if o is not None else None
    except GLib.Error as e:
        return 'error: ' + e.message[:60]


def wait_for(t, want_rows, timeout=60):
    t0 = time.time()
    while time.time() - t0 < timeout:
        if rows(t) == want_rows:
            return time.time() - t0
        time.sleep(0.005)
    raise SystemExit('rows never became %d (are %d)' % (want_rows, rows(t)))


app = find_app()
print('app appeared at %.2f s' % now(), flush=True)
table = None
while table is None and now() < 400:
    try:
        table = find_table(app)
    except GLib.Error:
        # The app is busy making its objects and has not answered yet.
        pass
    time.sleep(0.05)
assert table is not None, 'no table'
n = rows(table)
print('FIRST-LOOK %.2f s: table %d rows x %d columns' % (now(), n, Atspi.Table.get_n_columns(table)), flush=True)
t0 = time.time()
last = cell(table, n - 1, 0), cell(table, n - 1, 1)
print('last row read in %.0f ms: %r' % ((time.time() - t0) * 1000, last), flush=True)
print('first body row: %r' % ((cell(table, 1, 0), cell(table, 1, 1)),), flush=True)
c = Atspi.Table.get_accessible_at(table, n - 1, 1)
print('last cell: index in parent %d, parent child count %d, role %s' % (c.get_index_in_parent(), c.get_parent().get_child_count(), c.get_role_name()), flush=True)

for step in range(3):
    n = rows(table)
    t0 = time.time()
    press(app, 'Add row')
    took = wait_for(table, n + 1)
    print('ADD    %d -> %d rows in %.0f ms; last row %r' % (n, n + 1, took * 1000, (cell(table, n, 0), cell(table, n, 1))), flush=True)
    t0 = time.time()
    press(app, 'Edit cell')
    time.sleep(0.5 + n / 20000)
    print('EDIT   first body cell now %r, last row %r' % (cell(table, 1, 1), (cell(table, n, 0), cell(table, n, 1))), flush=True)
    press(app, 'Remove row')
    took = wait_for(table, n)
    print('REMOVE %d -> %d rows in %.0f ms; last row %r' % (n + 1, n, took * 1000, (cell(table, n - 1, 0), cell(table, n - 1, 1))), flush=True)
print('DONE', flush=True)
