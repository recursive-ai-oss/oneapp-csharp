# Autofill and password managers

A window draws its own fields, so the system's autofill and the user's password manager know only what OneApp tells them. OneApp describes the form the person is in, applies what the system fills, and says when the form was submitted. What each system does with it is `Window.Autofill` in OnePlatform (Android gives suggestions and a save offer, iOS and macOS the keyboard's hints, Windows and Linux reach a password manager through accessibility).

## What is described

When a text field, text area, select or date input takes focus, every control of its form (the `form` attribute, else the nearest `form` ancestor, else the controls that have no form) goes to the system with its box in window pixels, its kind, its current value, a label (`aria-label`, a `label`, the placeholder or the name) and a hint. Disabled controls and `hidden`, button, `file`, `color` and `range` inputs are left out. The form stays described while focus moves among its controls and its buttons, and again whenever a value changes.

The hint is the `autocomplete` attribute where it says something (section, `shipping`/`billing`, contact and field names, `webauthn`; text that does not parse is ignored). Where it does not, OneApp infers as browsers do:

| Control | Hint |
|---|---|
| `type=password` | current password, or new password when the form has two password fields |
| `text`, `email` or `tel` right before a password field | username |
| `type=email`, `tel`, `url` | email, tel, url |
| `autocomplete=off` | off (a password field ignores `off`, as in browsers) |

The focused field's hint also goes to the soft keyboard (`TextInputOptions.Autofill`).

## What comes back

A fill the system writes arrives as typed input: the field's value is set, then `input` and `change` run on it, so listeners and bindings see an ordinary edit. Disabled and read-only fields and ids the page no longer has are left alone. Only text and date fields take fills.

## Submission

When the form's `submit` event reaches the window, the system is told the form was submitted (`CompleteAutofill`) so it can offer to save the credentials, whether or not the page cancelled the event to handle the login itself. The session stays closed until focus goes to another field. Moving focus to another form, or out of the form, calls `CancelAutofill`; so does replacing the page.

## Passwords and accessibility

A password field is AT-SPI password text (UI Automation `IsPassword`, macOS secure text field) with EditableText, so a password manager can set it; the set goes through the page's typing path. Its text is never readable: every place the page's accessibility picture is read gives one bullet per character, the harness's accessibility tree too, and copy and cut through accessibility are refused. Autofill itself hands the system the value of a password field as native apps do, because the system needs it to offer saving.

## Checking it from the harness

`autofill` shows what the window has described to the system (fields, hints, labels, boxes in CSS pixels; password values are redacted to their length), and `autofill_fill` delivers a fill into a described field by id or selector, through the same path as the system's own fill, so a fill for a field that is not focused is checked too. `oneapp autofill` and `oneapp autofill-fill` are the command-line forms.

## Checking it by hand

`samples/SignIn` is a sign-in page that handles the submission itself. On Android, `tools/android-autofill` builds it with a stand-in password manager that holds one made-up credential, boots an emulator, taps the email field, takes the suggestion and signs in, then accepts the system's offer to save (`run-all.sh`; the phases are separate scripts). On Windows, `tools/win-display/PasswordCheck.ps1` sets the Verify sample's password field from a UI Automation client. The session stays open while the system's own surfaces (the suggestion list, the save offer) take the window's focus.

When a fill or a save offer does not show up, switch the trace on: `AppOptions.Trace = "autofill"` (or `"input"`, or `"all"`), or the `ONEAPP_TRACE` environment variable. Each line says what the window took from the system (the suggestion list taking the window's focus, the fills, the focus coming back), what it described to it and when it ended the session as submitted or dropped. On Android the lines are in logcat (`adb logcat -s oneplatform`). Typed text and filled values are never written, only their length.

On Android the system can end a session on its own, for example when Google Play services pushes new autofill settings to a freshly booted emulator; the offer to save then never comes, whatever the app does. `tools/android-autofill/run-all.sh` waits for the emulator to settle first (`SETTLE`, 60 seconds) and `RUNS=3` repeats the walk-through on the same emulator.
