#if ONEAPP_HARNESS
using OnePlatform.Shell;

namespace OneApp.Tests;

/// <summary>On a phone a select and the date and time inputs open the system's pickers; the answer reaches the page as its own input and change events.</summary>
[Collection("Harness listeners")]
public sealed class PhonePickerTests : IDisposable
{
    private const string Page = """
        <body style="margin:0;font:16px/20px sans-serif">
        <select id="plan"><option value="free">Free</option><optgroup label="Paid"><option value="pro">Pro</option><option value="team" disabled>Team</option></optgroup></select>
        <select id="many" multiple size="3" style="width:80px"><option>A</option><option selected>B</option><option>C</option></select>
        <input id="day" type="date" value="2026-03-14" min="2026-03-01" max="2026-03-31">
        <input id="at" type="time" step="300">
        <input id="stamp" type="datetime-local" value="2026-03-14T09:30">
        <input id="mon" type="month" value="2026-03">
        <input id="wk" type="week" value="2026-W11">
        <p id="log">-</p>
        </body>
        """;

    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    private sealed class Fake : AppWindow.IPickerBackend
    {
        public bool IsAvailable => true;

        public DateTimePickerOptions? Date;
        public OptionPickerOptions? Items;
        public DateTime? DateAnswer;
        public IReadOnlyList<int>? ItemsAnswer;

        public async Task<DateTime?> PickDateTimeAsync(DateTimePickerOptions options)
        {
            Date = options;
            await Task.Yield();
            return DateAnswer;
        }

        public async Task<IReadOnlyList<int>?> PickOptionsAsync(OptionPickerOptions options)
        {
            Items = options;
            await Task.Yield();
            return ItemsAnswer;
        }
    }

    [Fact]
    public void ASelectAndTheDateAndTimeInputsTakeTheSystemsAnswer()
    {
        using var host = _harness.Start(html: Page);
        var fake = new Fake();
        host.MainWindow.PickerOverride = fake;
        HarnessTests.Drive(host, null, async s =>
        {
            async Task<string> Value(string id) => (await s.Call("query", $$"""{"selector":"#{{id}}"}""")).Json.GetProperty("matches")[0].GetProperty("value").GetString()!;
            async Task<string> Checked(string id) => (await s.Call("query", $$"""{"selector":"#{{id}}"}""")).Json.GetProperty("matches")[0].GetProperty("selectedIndex").GetInt32().ToString();

            // The indicator at the right end of a date or time field opens its picker, as the calendar icon does in a browser.
            async Task Indicator(string id)
            {
                var b = (await s.Call("query", $$"""{"selector":"#{{id}}"}""")).Json.GetProperty("matches")[0].GetProperty("bounds");
                var x = b.GetProperty("x").GetDouble() + b.GetProperty("width").GetDouble() - 10;
                var y = b.GetProperty("y").GetDouble() + (b.GetProperty("height").GetDouble() / 2);
                var r = await s.Call("click", FormattableString.Invariant($$"""{"x":{{x}},"y":{{y}}}"""));
                Assert.False(r.IsError, r.Json.ToString());
            }

            // A select: the options come as the page has them (the disabled one marked), the chosen one lands, and backing out leaves it.
            fake.ItemsAnswer = [1];
            await s.Call("click", """{"selector":"#plan"}""");
            await WaitFor(() => fake.Items is not null);
            Assert.Equal(["Free", "Pro", "Team"], fake.Items!.Items.Select(i => i.Label));
            Assert.Equal([false, false, true], fake.Items.Items.Select(i => i.Disabled));
            Assert.Equal("Paid", fake.Items.Items[1].Group);
            Assert.Equal([0], fake.Items.Selected);
            Assert.Equal("1", await WaitForText(() => Checked("plan"), "1"));

            fake.Items = null;
            fake.ItemsAnswer = null;
            await s.Call("click", """{"selector":"#plan"}""");
            await WaitFor(() => fake.Items is not null);
            await Task.Delay(100);
            Assert.Equal("1", await Checked("plan"));

            // A multiple select answers with every chosen index.
            fake.Items = null;
            fake.ItemsAnswer = [0, 2];
            await s.Call("click", """{"selector":"#many"}""");
            await WaitFor(() => fake.Items is not null);
            Assert.True(fake.Items!.Multiple);
            Assert.Equal([1], fake.Items.Selected);
            Assert.Equal("0", await WaitForText(() => Checked("many"), "0"));

            // A date: the limits and the current value reach the picker, the answer is written the way the input's value is.
            fake.DateAnswer = new DateTime(2026, 3, 20);
            await Indicator("day");
            await WaitFor(() => fake.Date is not null);
            Assert.Equal(DateTimePickerKind.Date, fake.Date!.Kind);
            Assert.Equal(new DateTime(2026, 3, 14), fake.Date.Initial);
            Assert.Equal(new DateTime(2026, 3, 1), fake.Date.Min);
            Assert.Equal(new DateTime(2026, 3, 31), fake.Date.Max);
            Assert.Equal("2026-03-20", await WaitForText(() => Value("day"), "2026-03-20"));

            // Cancel leaves the value.
            fake.Date = null;
            fake.DateAnswer = null;
            await Indicator("day");
            await WaitFor(() => fake.Date is not null);
            await Task.Delay(100);
            Assert.Equal("2026-03-20", await Value("day"));

            fake.Date = null;
            fake.DateAnswer = new DateTime(2026, 1, 1, 15, 45, 0);
            await Indicator("at");
            await WaitFor(() => fake.Date is not null);
            Assert.Equal(DateTimePickerKind.Time, fake.Date!.Kind);
            Assert.Equal(300, fake.Date.StepSeconds);
            Assert.Equal("15:45", await WaitForText(() => Value("at"), "15:45"));

            fake.Date = null;
            fake.DateAnswer = new DateTime(2026, 4, 2, 18, 5, 0);
            await Indicator("stamp");
            await WaitFor(() => fake.Date is not null);
            Assert.Equal("2026-04-02T18:05", await WaitForText(() => Value("stamp"), "2026-04-02T18:05"));

            fake.Date = null;
            fake.DateAnswer = new DateTime(2026, 6, 1);
            await Indicator("mon");
            await WaitFor(() => fake.Date is not null);
            Assert.Equal("2026-06", await WaitForText(() => Value("mon"), "2026-06"));

            fake.Date = null;
            fake.DateAnswer = new DateTime(2026, 3, 16);
            await Indicator("wk");
            await WaitFor(() => fake.Date is not null);
            Assert.Equal(new DateTime(2026, 3, 9), fake.Date!.Initial);
            Assert.Equal("2026-W12", await WaitForText(() => Value("wk"), "2026-W12"));
            return 0;
        });

        static async Task WaitFor(Func<bool> done)
        {
            for (var i = 0; i < 200 && !done(); i++)
            {
                await Task.Delay(10);
            }

            Assert.True(done());
        }

        static async Task<string> WaitForText(Func<Task<string>> read, string want)
        {
            var got = await read();
            for (var i = 0; i < 200 && got != want; i++)
            {
                await Task.Delay(10);
                got = await read();
            }

            return got;
        }
    }

    [Theory]
    [InlineData("date", "2026-03-14", "", "", "", true)]
    [InlineData("date", "not a date", "", "", "", false)]
    [InlineData("color", "", "", "", "", false)]
    [InlineData("time", "", "09:00", "17:00", "900", true)]
    [InlineData("time", "", "17:00", "09:00", "", true)]
    [InlineData("week", "2026-W54", "", "", "", false)]
    public void ARequestIsTakenOnlyWhenThePickerCanShowIt(string type, string value, string min, string max, string step, bool taken)
    {
        Assert.Equal(taken, PickerValues.TryOptions(type, value, min, max, step, new DateTime(2026, 5, 6, 10, 20, 0), null, out var options));
        if (taken && type == "time")
        {
            Assert.Equal(new DateTime(2026, 5, 6, 10, 0, 0), options.Initial);
        }
    }
}
#endif
