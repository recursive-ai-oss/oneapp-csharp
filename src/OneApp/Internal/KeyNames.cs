using System.Globalization;
using OnePlatform;

namespace OneApp;

/// <summary>Maps physical keys to the DOM <c>KeyboardEvent.key</c> strings OneRender's input expects (UI Events, "key" values).</summary>
internal static class KeyNames
{
    /// <summary>The DOM key string for a physical key. Letters are lower case unless <paramref name="shift"/> is set.</summary>
    public static string ToDomKey(Key key, bool shift)
    {
        if (key is >= Key.A and <= Key.Z)
        {
            return ((char)((shift ? 'A' : 'a') + (key - Key.A))).ToString();
        }

        if (key is >= Key.Digit1 and <= Key.Digit9)
        {
            return ((char)('1' + (key - Key.Digit1))).ToString();
        }

        if (key is >= Key.Keypad0 and <= Key.Keypad9)
        {
            return ((char)('0' + (key - Key.Keypad0))).ToString();
        }

        return key switch
        {
            Key.KeypadDecimal => ".",
            Key.KeypadAdd => "+",
            Key.KeypadSubtract => "-",
            Key.KeypadMultiply => "*",
            Key.KeypadDivide => "/",
            Key.Menu => "ContextMenu",
            Key.CapsLock => "CapsLock",
            Key.Digit0 => "0",
            Key.Space => " ",
            Key.Enter or Key.KeypadEnter => "Enter",
            Key.Escape => "Escape",
            Key.Tab => "Tab",
            Key.Backspace => "Backspace",
            Key.Delete => "Delete",
            Key.Insert => "Insert",
            Key.KanjiMode => "KanjiMode",
            Key.KanaMode => "KanaMode",
            Key.Convert => "Convert",
            Key.NonConvert => "NonConvert",
            Key.Lang1 => "HangulMode",
            Key.Lang2 => "HanjaMode",
            Key.Process => "Process",
            Key.Home => "Home",
            Key.End => "End",
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            Key.ArrowUp => "ArrowUp",
            Key.ArrowDown => "ArrowDown",
            Key.ArrowLeft => "ArrowLeft",
            Key.ArrowRight => "ArrowRight",
            Key.LeftShift or Key.RightShift => "Shift",
            Key.LeftControl or Key.RightControl => "Control",
            Key.LeftAlt or Key.RightAlt => "Alt",
            Key.LeftMeta or Key.RightMeta => "Meta",
            Key.Minus => "-",
            Key.Equal => "=",
            Key.Comma => ",",
            Key.Period => ".",
            Key.Slash => "/",
            Key.Semicolon => ";",
            Key.Quote => "'",
            Key.Backquote => "`",
            Key.BracketLeft => "[",
            Key.BracketRight => "]",
            Key.Backslash => "\\",
            >= Key.F1 and <= Key.F24 => "F" + (1 + (key - Key.F1)).ToString(CultureInfo.InvariantCulture),
            _ => key.ToString(),
        };
    }

    /// <summary>
    /// The UI Events <c>KeyboardEvent.code</c> value of a physical key ("KeyA", "Digit1", "ShiftLeft", "NumpadAdd", ...): the position of the key,
    /// whatever the layout types. Empty for <see cref="Key.Unknown"/>, as the specification says for a key without a code.
    /// </summary>
    public static string ToDomCode(Key key)
    {
        if (key is >= Key.A and <= Key.Z)
        {
            return "Key" + (char)('A' + (key - Key.A));
        }

        if (key is >= Key.Digit1 and <= Key.Digit9)
        {
            return "Digit" + (char)('1' + (key - Key.Digit1));
        }

        if (key is >= Key.Keypad0 and <= Key.Keypad9)
        {
            return "Numpad" + (char)('0' + (key - Key.Keypad0));
        }

        return key switch
        {
            Key.Digit0 => "Digit0",
            Key.Space => "Space",
            Key.Enter => "Enter",
            Key.KeypadEnter => "NumpadEnter",
            Key.Escape => "Escape",
            Key.Tab => "Tab",
            Key.CapsLock => "CapsLock",
            Key.Backspace => "Backspace",
            Key.Delete => "Delete",
            Key.Insert => "Insert",
            // The Japanese and Korean input keys: UI Events Code Values name Zenkaku/Hankaku Lang5, and Hangul and Hanja Lang1 and Lang2. A key an input method took (Process) has no physical name.
            Key.KanjiMode => "Lang5",
            Key.KanaMode => "KanaMode",
            Key.Convert => "Convert",
            Key.NonConvert => "NonConvert",
            Key.Lang1 => "Lang1",
            Key.Lang2 => "Lang2",
            Key.Home => "Home",
            Key.End => "End",
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            Key.ArrowUp => "ArrowUp",
            Key.ArrowDown => "ArrowDown",
            Key.ArrowLeft => "ArrowLeft",
            Key.ArrowRight => "ArrowRight",
            Key.LeftShift => "ShiftLeft",
            Key.RightShift => "ShiftRight",
            Key.LeftControl => "ControlLeft",
            Key.RightControl => "ControlRight",
            Key.LeftAlt => "AltLeft",
            Key.RightAlt => "AltRight",
            Key.LeftMeta => "MetaLeft",
            Key.RightMeta => "MetaRight",
            Key.Menu => "ContextMenu",
            Key.Minus => "Minus",
            Key.Equal => "Equal",
            Key.Comma => "Comma",
            Key.Period => "Period",
            Key.Slash => "Slash",
            Key.Semicolon => "Semicolon",
            Key.Quote => "Quote",
            Key.Backquote => "Backquote",
            Key.BracketLeft => "BracketLeft",
            Key.BracketRight => "BracketRight",
            Key.Backslash => "Backslash",
            Key.IntlBackslash => "IntlBackslash",
            Key.PrintScreen => "PrintScreen",
            Key.ScrollLock => "ScrollLock",
            Key.Pause => "Pause",
            Key.NumLock => "NumLock",
            Key.KeypadDecimal => "NumpadDecimal",
            Key.KeypadAdd => "NumpadAdd",
            Key.KeypadSubtract => "NumpadSubtract",
            Key.KeypadMultiply => "NumpadMultiply",
            Key.KeypadDivide => "NumpadDivide",
            >= Key.F1 and <= Key.F24 => "F" + (1 + (key - Key.F1)).ToString(CultureInfo.InvariantCulture),
            _ => "",
        };
    }
}
