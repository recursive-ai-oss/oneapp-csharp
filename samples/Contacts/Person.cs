namespace Contacts;

/// <summary>One row of data: the same people feed the list, the table and the plain page.</summary>
public sealed record Person(int Id, string Name, string Email, string Team, int Score, string Note);
