using OneUI.Components;

namespace Contacts;

public partial class ContactRow
{
    [Param(Required = true)]
    public partial Person Person { get; set; }

    /// <summary>Whether the row shows the person's note under the address, which makes rows of different heights.</summary>
    [Param]
    public partial bool Notes { get; set; }

    public ContactRow() => Person = new Person(0, "", "", "", 0, "");

    private string Initials => Person.Name.Length >= 2 ? Person.Name[..1] + Person.Name[Person.Name.IndexOf(' ', StringComparison.Ordinal) + 1] : "?";
}
