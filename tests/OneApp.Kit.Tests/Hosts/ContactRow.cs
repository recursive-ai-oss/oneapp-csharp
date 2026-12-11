using OneUI.Components;

namespace OneApp.Kit.Tests;

public sealed record Contact(int Id, string Name, string Email);

public partial class ContactRow
{
    [Param(Required = true)]
    public partial Contact Contact { get; set; }

    public ContactRow() => Contact = new Contact(0, "", "");
}
