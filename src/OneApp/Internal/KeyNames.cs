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

        return key switch
        {
            Key.Digit0 => "0",
            Key.Space => " ",
            Key.Enter or Key.KeypadEnter => "Enter",
            Key.Escape => "Escape",
            Key.Tab => "Tab",
            Key.Backspace => "Backspace",
            Key.Delete => "Delete",
            Key.Insert => "Insert",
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
}
