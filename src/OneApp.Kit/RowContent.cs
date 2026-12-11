using OneUI.Components;

namespace OneApp.Kit;

/// <summary>Mounts the component a row was given. Without markup, since all it does is put an existing component into the row. Internal to the kit.</summary>
internal sealed class RowContent : Component
{
    private Component? _content;

    /// <summary>The component to show; read once, when the row is built.</summary>
    [Param]
    public Component? Content
    {
        get => _content;
        set => SetState(ref _content, value, 0);
    }

    protected override void Build(Scope scope, int parent, int before)
    {
        if (_content is not null)
        {
            scope.Child(_content, parent, before);
        }
    }
}
