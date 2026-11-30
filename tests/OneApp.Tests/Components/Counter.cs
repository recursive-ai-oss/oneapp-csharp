using OneUI.Components;

namespace OneApp.Tests;

public partial class Counter
{
    [State]
    public partial int Count { get; set; }

    private void Increment() => Count++;
}
