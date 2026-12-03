# Mobile

How a OneApp page behaves on a phone or tablet. Both mobile hosts share this part; platform sections follow.

## Touch

A finger drives the page the way a touch browser does. `OneApp.AppHost` turns the platform's touch events into DOM pointer events with `pointerType: "touch"`; the first finger acts, a second one cancels what the first began.

| Finger | Page sees |
|---|---|
| Press and release within 8 CSS px | `pointermove`, `pointerdown`, `pointerup`, then `click`; `:hover` and `:active` apply while it is down and end when it lifts |
| Move past 8 CSS px | `pointercancel`, then the box under the finger scrolls with it (scroll chains to the parent at the end, as wheel scrolling does) |
| Lift while moving | a fling: the speed of the last 100 ms (50 to 8000 CSS px/s) decays with a 325 ms time constant and stops at the end of the box |
| Touch during a fling | stops it, nothing else |

A fling draws frames only while it runs; an idle page stays at zero wakeups. The logic is `OneApp.Mobile.TouchGestures` and is tested without a window.

## Back

The system's back gesture or button reaches `AppWindow.BackHandler` first. If that is unset or returns false, an open dialog, menu or list box (`[aria-modal="true"]`, `[role=menu]`, `[role=listbox]`) gets Escape, which closes it for a keyboard user too. With none open, the window closes, and closing the last main window ends the app.

## Soft keyboard

When a text field takes focus the host asks the platform to show the keyboard; the window shrinks to make room and the focused field is scrolled into view.
