using RecursiveAI.OneLite;

namespace Jotter;

/// <summary>One line of the list.</summary>
/// <param name="Id">Never reused while the page is open; the row's key.</param>
/// <param name="Text">What the line says.</param>
public sealed record JotItem(int Id, string Text);

/// <summary>A saved line as the database returns it.</summary>
[OneLiteRow]
public sealed record SavedLine(long Id, string Text);

/// <summary>
/// The jotter's saved document in an OneLite database: a title and the lines in order. The same class runs natively (a file in the
/// per-user data folder) and in the browser (a file in the page's private file system); only how the database is opened differs.
/// </summary>
public sealed class JotStore : IAsyncDisposable
{
    private readonly Database _db;

    /// <summary>Wraps an open database and makes sure its tables exist.</summary>
    /// <param name="db">The database; the store disposes it.</param>
    public static async Task<JotStore> OpenAsync(Database db)
    {
        await db.ExecuteScriptAsync("create table if not exists item(id integer primary key, pos integer not null, text text not null); create table if not exists meta(k text primary key, v text not null);");
        return new JotStore(db);
    }

    private JotStore(Database db) => _db = db;

    /// <summary>Reads the saved document.</summary>
    /// <returns>The title (empty if none was saved) and the lines in order.</returns>
    public async Task<(string Title, List<JotItem> Items)> LoadAsync()
    {
        var title = await _db.ScalarAsync<string>($"select v from meta where k = 'title'") ?? "";
        var rows = await _db.QueryAsync<SavedLine>($"select id as Id, text as Text from item order by pos");
        return (title, [.. rows.Select(r => new JotItem((int)r.Id, r.Text))]);
    }

    /// <summary>Replaces the saved document with this one, in one transaction: a crash leaves the old document or the new one, never half.</summary>
    /// <param name="title">The title.</param>
    /// <param name="items">The lines in order.</param>
    public Task SaveAsync(string title, IReadOnlyList<JotItem> items) =>
        _db.WriteAsync(async tx =>
        {
            await tx.ExecuteAsync($"delete from item");
            for (var i = 0; i < items.Count; i++)
            {
                await tx.ExecuteAsync($"insert into item(id, pos, text) values ({items[i].Id}, {i}, {items[i].Text})");
            }

            await tx.ExecuteAsync($"insert or replace into meta(k, v) values ('title', {title})");
        });

    /// <summary>Closes the database.</summary>
    public ValueTask DisposeAsync() => _db.DisposeAsync();
}
