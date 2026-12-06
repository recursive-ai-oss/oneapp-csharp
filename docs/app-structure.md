# Structuring an app

A OneUI component is the view: markup, a little state, and handlers that turn input into intent. The app's data and rules belong in
plain C# classes that know nothing about OneUI. Components receive them as parameters and report what the person did through callbacks.
The `dotnet new oneapp` template follows this structure: `Greeter.cs` is its plain logic class and `Program.cs` passes it to `MainPage`.
Everything below is built and tested as one small notes app (a store, three components, a test project) against the released packages.

## Logic in a plain class

`NoteStore.cs` has no `using OneUI...`, no window, no timers; a test can create it with `new`.

```csharp
namespace Notes;

/// <summary>The app's data and rules. No OneUI types, so a plain test can drive it.</summary>
public sealed class NoteStore
{
    private readonly List<string> _notes = [];

    /// <summary>Raised on the UI thread after every change.</summary>
    public event Action? Changed;

    public IReadOnlyList<string> Notes => _notes;

    /// <summary>Adds a note; blank text is ignored.</summary>
    public bool Add(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
        {
            return false;
        }

        _notes.Add(text);
        Changed?.Invoke();
        return true;
    }

    public void Remove(int index)
    {
        if ((uint)index < (uint)_notes.Count)
        {
            _notes.RemoveAt(index);
            Changed?.Invoke();
        }
    }
}
```

## Components take it through `[Param]` and answer with callbacks

A list shows the store's data; a form reports intent through an `Action<string>`, so it works with any store, or none.

`NoteList.html`

```html
<ul id="notes">
  <template each="{Notes}" item="note" key="{note}">
    <li>{note}</li>
  </template>
</ul>
<p id="count">{Notes.Count} notes</p>
```

`NoteList.cs`

```csharp
using OneUI.Components;

namespace Notes;

/// <summary>Shows the store's notes and keeps up with it.</summary>
public partial class NoteList
{
    [Param(Required = true)]
    public partial NoteStore Store { get; set; }

    [State]
    private partial List<string> Notes { get; set; }

    public NoteList()
    {
        Notes = [];
    }

    protected override void OnMounted()
    {
        Store.Changed += Refresh;
        Refresh();
    }

    protected override void OnDisposed() => Store.Changed -= Refresh;

    // A new list each time: state compares by equality, so reassigning the same list would not re-render.
    private void Refresh() => Notes = [.. Store.Notes];
}
```

`NoteForm.html`

```html
<div>
  <input id="text" bind:value="{Text}" />
  <button id="add" on:click="Add">Add</button>
</div>
```

`NoteForm.cs`

```csharp
using OneUI.Components;

namespace Notes;

/// <summary>Collects text and reports the intent; it knows nothing about where notes go.</summary>
public partial class NoteForm
{
    [Param]
    public partial Action<string>? OnAdd { get; set; }

    [State]
    private partial string Text { get; set; }

    public NoteForm()
    {
        Text = "";
    }

    private void Add()
    {
        OnAdd?.Invoke(Text);
        Text = "";
    }
}
```

## One instance, shared

Create the service once, where the app starts, and pass it down: the root component gets it as a `[Param]`, and passes it (or the
callbacks that use it) to whichever children need it. Every component holding the same instance sees the same data.

`NotesPage.html`

```html
<main>
  <NoteForm OnAdd="{t => Store.Add(t)}" />
  <NoteList Store="{Store}" />
</main>
```

`NotesPage.cs`

```csharp
using OneUI.Components;

namespace Notes;

/// <summary>The root: owns nothing, receives the store.</summary>
public partial class NotesPage
{
    [Param(Required = true)]
    public partial NoteStore Store { get; set; }
}
```

`Program.cs`

```csharp
using OneApp;
using Notes;

var store = new NoteStore();
using var host = AppHost.Create(new AppOptions(new NotesPage { Store = store }) { Title = "Notes", AppId = "dev.example.notes" });
host.Run();
```

`samples/Relay` is the larger version: `RelayApp` owns one `DeploymentStore` and hands it to each screen.

## Re-rendering when the service changes

A component re-renders when its own `[State]` or `[Param]` values change. A service is not state, so it says when it changed and the
component copies what it shows into state: subscribe in `OnMounted`, unsubscribe in `OnDisposed`, and assign a new value to the
`[State]` property. State is compared by equality, so assigning the same list object again changes nothing; make a new list, as
`NoteList.Refresh` does. A binding that reads the service directly
(`{Store.Notes.Count}`) is only re-checked when some state of that component changes, not when the service does, so don't rely on it.

Components run on the UI thread. If the service changes on another thread (a download, a timer, a socket), raise `Changed` from
`host.Post(() => ...)` (`AppHost.Post`), which runs the action on the UI thread.

## Testing without a window

The service needs nothing but xUnit. A component can be mounted on OneUI's in-memory reference document, which has selectors, clicks and
typing, with no window, GPU or engine:

```csharp
using Notes;
using OneUI.Components;
using OneUI.Components.Reference;
using Xunit;

public class NoteStoreTests
{
    [Fact]
    public void BlankNotesAreIgnored()
    {
        var store = new NoteStore();
        int changes = 0;
        store.Changed += () => changes++;

        Assert.False(store.Add("   "));
        Assert.True(store.Add(" milk "));

        Assert.Equal(["milk"], store.Notes);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void TheListFollowsTheStore()
    {
        var store = new NoteStore();
        var dom = new ReferenceDocument();
        var ctx = new UiContext(dom);
        dom.Context = ctx;
        ctx.Mount(new NotesPage { Store = store });

        dom.Input("#text", "eggs");
        dom.Click("#add");
        store.Add("milk");

        Assert.Equal(2, dom.QueryAll("#notes li").Count);
        Assert.Equal("2 notes", dom.Text("#count"));
    }
}
```

`Tests.csproj` references the app project and `xunit.v3`; run it with `dotnet run` or `dotnet test`. To test the real window, use the
harness ([harness.md](harness.md)).

## Dependency injection containers

`Microsoft.Extensions.DependencyInjection` works with the **root** component, and not with child components in markup. Checked with a
small app that references the package (`PublishAot` on, zero warnings):

- **Root: constructor injection works.** You create the root yourself, so the container can: `provider.GetRequiredService<Root>()`
  with a constructor that takes `IGreeter` mounts and renders `Hello, World`.
- **Children: constructor injection does not.** A tag such as `<Child />` is compiled to `new Child()`. A child whose only constructor
  takes a service fails the build with `OUI0110` wrapping `CS7036: There is no argument given that corresponds to the required parameter
  'greeter' of 'Child.Child(IGreeter)'`. Components have no service provider and OneUI has no service-locator API.
- **So resolve at the root and pass down.** Register services as usual, resolve what the root needs, and give children `[Param]`s,
  as in the notes app above:

```csharp
var services = new ServiceCollection();
services.AddSingleton<IGreeter, Greeter>();
services.AddTransient<Root>();
using var provider = services.BuildServiceProvider();

var root = provider.GetRequiredService<Root>();   // constructor injection
```

```csharp
public partial class Root
{
    private readonly IGreeter _greeter;
    public Root(IGreeter greeter) { _greeter = greeter; }
}
```

```html
<main><Child Greeter="{_greeter}" /></main>
```

A container is optional: for most apps, `new` at startup as in `Program.cs` above is enough. Not checked: a NativeAOT publish of a
container-built app.

