using OneUI.Components;

namespace Jotter;

/// <summary>One editable line; the page keeps the data and the history.</summary>
public partial class JotRow
{
    [Param]
    public partial int Id { get; set; }

    [Param]
    public partial string Text { get; set; }

    [Param]
    public partial Action<int, string>? OnEdit { get; set; }

    [Param]
    public partial Action<int>? OnRemove { get; set; }

    [Param]
    public partial Action<KeyboardEvent>? OnKey { get; set; }

    public JotRow() => Text = "";

    private void Typed(InputEvent e) => OnEdit?.Invoke(Id, e.Value);

    private void Key(KeyboardEvent e) => OnKey?.Invoke(e);

    private void Remove() => OnRemove?.Invoke(Id);
}
