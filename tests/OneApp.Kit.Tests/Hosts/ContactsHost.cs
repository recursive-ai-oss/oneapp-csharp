using System.Collections.ObjectModel;
using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class ContactsHost
{
    public ContactsHost()
    {
        People = new ObservableCollection<Contact>(Enumerable.Range(0, 100_000).Select(i => new Contact(i, $"Contact {i}", $"contact{i}@example.com")));
        Contacts = new VirtualListModel<Contact>(People);
        Contacts.KeyBy(c => c.Id);
        Contacts.Selection = ListSelection.Many;
        Row = Contacts.Template(c => new ContactRow { Contact = c });
    }

    public ObservableCollection<Contact> People { get; }

    public VirtualListModel<Contact> Contacts { get; }

    public Func<int, Component> Row { get; }
}
