using System.Collections.ObjectModel;
using System.Globalization;
using OneUI.Components;

namespace Contacts;

public partial class ContactsApp
{
    private static readonly string[] Teams = ["Design", "Platform", "Growth", "Support", "Finance"];
    private readonly List<Person> _sorted;

    public ContactsApp(int rows)
    {
        var people = new ObservableCollection<Person>();
        for (int i = 0; i < rows; i++)
        {
            people.Add(Make(i));
        }

        People = people;
        _sorted = [.. people];
        List = new VirtualListModel<Person>(People) { Selection = ListSelection.Many };
        List.KeyBy(p => p.Id);
        Row = List.Template(p => new ContactRow { Person = p });
        NoteRow = List.Template(p => new ContactRow { Person = p, Notes = true });
        Table = new VirtualListModel<Person>(_sorted) { Selection = ListSelection.One };
        Columns =
        [
            new DataColumn("Name", i => _sorted[i].Name) { Id = "name", Width = "2fr", Sortable = true },
            new DataColumn("Email", i => _sorted[i].Email) { Id = "email", Width = "3fr", Sortable = true },
            new DataColumn("Team", i => _sorted[i].Team) { Id = "team", Width = "8rem" },
            new DataColumn("Score", i => _sorted[i].Score.ToString(CultureInfo.InvariantCulture)) { Id = "score", Width = "6rem", Align = CellAlign.End, Sortable = true },
        ];
        PlainPeople = people.Take(20_000).ToList();
    }

    public ObservableCollection<Person> People { get; }

    public IReadOnlyList<Person> PlainPeople { get; }

    public VirtualListModel<Person> List { get; }

    public VirtualListModel<Person> Table { get; }

    public Func<int, Component> Row { get; }

    public Func<int, Component> NoteRow { get; }

    private Func<int, Component> CurrentRow => Mode == "variable" ? NoteRow : Row;

    public IReadOnlyList<DataColumn> Columns { get; }

    [State]
    public partial string Mode { get; set; }

    [State]
    public partial bool Dark { get; set; }

    private bool Variable => Mode == "variable";

    private string Title => Mode switch { "table" => "Orders table", "plain" => "Plain list (every row built)", "variable" => "Rows of different heights", _ => "Contacts" };

    // New people get negative ids, so they never collide with the ones made at the start.
    private static Person Make(int i) =>
        new(i, $"Person {i}", $"person{i}@example.com", Teams[Math.Abs(i) % Teams.Length], Math.Abs(i * 7919) % 1000, (Math.Abs(i) % 5) switch { 0 => "", 1 => "Prefers email.", 2 => "On leave until the end of the quarter, back after the review.", 3 => "Owns the billing migration. Ask before changing the schedule or the owner of the rota.", _ => "New." });

    private void ShowList() => Mode = "list";

    private void ShowTable() => Mode = "table";

    private void ShowVariable() => Mode = "variable";

    private void ShowPlain() => Mode = "plain";

    private void ToggleDark() => Dark = !Dark;

    private void InsertAbove()
    {
        int at = Math.Max(0, List.FirstVisible > 20 ? List.FirstVisible - 10 : 0);
        for (int i = 0; i < 5; i++)
        {
            People.Insert(at, Make(-(People.Count + 1)));
        }
    }

    private void Remove() => People.RemoveAt(0);

    private void GoMiddle() => (Mode == "table" ? Table : List).ScrollToIndex(((Mode == "table" ? Table : List).Count) / 2, ScrollAlignment.Start);

    private void GoEnd() => (Mode == "table" ? Table : List).ScrollToIndex(((Mode == "table" ? Table : List).Count) - 1, ScrollAlignment.End);

    private void Sorted(DataColumn column, ColumnSort direction)
    {
        int sign = direction == ColumnSort.Ascending ? 1 : -1;
        _sorted.Sort(column.Id switch
        {
            "name" => (a, b) => sign * a.Id.CompareTo(b.Id),
            "email" => (a, b) => sign * string.CompareOrdinal(a.Email, b.Email),
            _ => (a, b) => sign * a.Score.CompareTo(b.Score),
        });
        Table.Invalidate();
    }
}
