using OneApp.Editing;

namespace OneApp.Core.Tests;

public sealed class UndoTests
{
    // A document of one string, edited through a stack.
    private sealed class Doc
    {
        public string Text = "";
        public readonly UndoHistory Stack = new();

        public void Type(string add, string label = "Typing")
        {
            var before = Text;
            Text += add;
            Stack.Record(new ValueEdit<string>(label, before, Text, v => Text = v, this));
        }
    }

    [Fact]
    public void RecordedEditsUndoAndRedoInOrder()
    {
        var log = new List<string>();
        var s = new UndoHistory();
        s.Record("a", () => log.Add("-a"), () => log.Add("+a"));
        s.Record("b", () => log.Add("-b"), () => log.Add("+b"));
        Assert.Equal("b", s.UndoLabel);
        Assert.True(s.Undo());
        Assert.True(s.Undo());
        Assert.False(s.Undo());
        Assert.Equal("a", s.RedoLabel);
        Assert.True(s.Redo());
        Assert.True(s.Redo());
        Assert.False(s.Redo());
        Assert.Equal("-b -a +a +b", string.Join(' ', log));
    }

    [Fact]
    public void DoRunsTheEditThenRecordsIt()
    {
        var n = 0;
        var s = new UndoHistory();
        s.Do("inc", () => n++, () => n--);
        Assert.Equal(1, n);
        s.Undo();
        Assert.Equal(0, n);
        s.Redo();
        Assert.Equal(1, n);
    }

    [Fact]
    public void ANewEditClearsRedo()
    {
        var d = new Doc();
        d.Type("a");
        d.Stack.Seal();
        d.Type("b");
        d.Stack.Undo();
        Assert.True(d.Stack.CanRedo);
        d.Type("c");
        Assert.False(d.Stack.CanRedo);
        Assert.Equal(0, d.Stack.RedoCount);
        Assert.Equal("ac", d.Text);
    }

    [Fact]
    public void TypingMergesIntoOneStepUntilSealedOrUndone()
    {
        var d = new Doc();
        d.Type("h");
        d.Type("i");
        d.Type("!");
        Assert.Equal(1, d.Stack.UndoCount);
        d.Stack.Seal();
        d.Type(" there");
        Assert.Equal(2, d.Stack.UndoCount);
        d.Stack.Undo();
        Assert.Equal("hi!", d.Text);
        d.Stack.Undo();
        Assert.Equal("", d.Text);
        d.Stack.Redo();
        d.Stack.Redo();
        Assert.Equal("hi! there", d.Text);
    }

    [Fact]
    public void AnEditAfterAnUndoDoesNotMergeIntoTheOlderStep()
    {
        var d = new Doc();
        d.Type("a");
        d.Stack.Seal();
        d.Type("b");
        d.Stack.Undo();
        d.Type("c");
        Assert.Equal(2, d.Stack.UndoCount);
        d.Stack.Undo();
        Assert.Equal("a", d.Text);
    }

    [Fact]
    public void EditsWithDifferentKeysDoNotMerge()
    {
        var s = new UndoHistory();
        var a = "";
        var b = "";
        s.Record(new ValueEdit<string>("a", "", "x", v => a = v, "A"));
        s.Record(new ValueEdit<string>("b", "", "y", v => b = v, "B"));
        s.Record(new ValueEdit<string>("none", "", "z", v => b = v));
        s.Record(new ValueEdit<string>("none", "z", "w", v => b = v));
        Assert.Equal(4, s.UndoCount);
        Assert.Equal("", a + b);
    }

    [Fact]
    public void AGroupIsOneStepUndoneInReverse()
    {
        var log = new List<string>();
        var s = new UndoHistory();
        using (s.BeginGroup("Paste"))
        {
            s.Do("one", () => log.Add("+1"), () => log.Add("-1"));
            s.Do("two", () => log.Add("+2"), () => log.Add("-2"));
            Assert.False(s.CanUndo);
        }

        Assert.Equal(1, s.UndoCount);
        Assert.Equal("Paste", s.UndoLabel);
        s.Undo();
        s.Redo();
        Assert.Equal("+1 +2 -2 -1 +1 +2", string.Join(' ', log));
    }

    [Fact]
    public void GroupsNestAndAnEmptyGroupRecordsNothing()
    {
        var n = 0;
        var s = new UndoHistory();
        using (s.BeginGroup("empty"))
        {
        }

        Assert.Equal(0, s.UndoCount);
        using (s.BeginGroup("outer"))
        {
            s.Do("a", () => n += 1, () => n -= 1);
            using (s.BeginGroup("inner"))
            {
                s.Do("b", () => n += 10, () => n -= 10);
            }
        }

        Assert.Equal(1, s.UndoCount);
        s.Undo();
        Assert.Equal(0, n);
        s.Redo();
        Assert.Equal(11, n);
    }

    [Fact]
    public void ChangedIsRaisedOncePerGroup()
    {
        var count = 0;
        var s = new UndoHistory();
        s.Changed += () => count++;
        using (s.BeginGroup("g"))
        {
            s.Record("a", () => { }, () => { });
            s.Record("b", () => { }, () => { });
        }

        Assert.Equal(1, count);
        s.Undo();
        s.Redo();
        s.MarkClean();
        s.Clear();
        Assert.Equal(5, count);
    }

    [Fact]
    public void GroupsMustEndInReverseOrder()
    {
        var s = new UndoHistory();
        var outer = s.BeginGroup("o");
        var inner = s.BeginGroup("i");
        Assert.Throws<InvalidOperationException>(outer.Dispose);
        inner.Dispose();
        outer.Dispose();
    }

    [Fact]
    public void TheLimitDropsTheOldest()
    {
        var s = new UndoHistory { Limit = 3 };
        for (var i = 0; i < 5; i++)
        {
            var label = "e" + i;
            s.Record(label, () => { }, () => { });
        }

        Assert.Equal(3, s.UndoCount);
        s.Undo();
        s.Undo();
        Assert.Equal("e3", s.RedoLabel);
        s.Limit = 1;
        Assert.Equal(1, s.UndoCount);
        Assert.Equal("e3", s.RedoLabel);
        Assert.Throws<ArgumentOutOfRangeException>(() => s.Limit = 0);
    }

    [Fact]
    public void TheCleanMarkFollowsUndoAndRedo()
    {
        var d = new Doc();
        Assert.True(d.Stack.IsClean);
        d.Type("a");
        Assert.False(d.Stack.IsClean);
        d.Stack.MarkClean();
        Assert.True(d.Stack.IsClean);
        d.Type("b");
        Assert.False(d.Stack.IsClean);
        d.Stack.Undo();
        Assert.True(d.Stack.IsClean);
        d.Stack.Undo();
        Assert.False(d.Stack.IsClean);
        d.Stack.Redo();
        Assert.True(d.Stack.IsClean);
    }

    [Fact]
    public void ASavedStepIsNotMergedInto()
    {
        var d = new Doc();
        d.Type("a");
        d.Stack.MarkClean();
        d.Type("b");
        Assert.Equal(2, d.Stack.UndoCount);
        d.Stack.Undo();
        Assert.True(d.Stack.IsClean);
        Assert.Equal("a", d.Text);
    }

    [Fact]
    public void TheCleanStateIsLostWhenRedoIsDiscardedOrTheLimitDropsIt()
    {
        var d = new Doc();
        d.Type("a");
        d.Stack.Seal();
        d.Type("b");
        d.Stack.MarkClean();
        d.Stack.Undo();
        d.Stack.Undo();
        d.Type("x");
        Assert.False(d.Stack.IsClean);
        d.Stack.Undo();
        Assert.False(d.Stack.IsClean);

        var s = new UndoHistory { Limit = 2 };
        s.Record("a", () => { }, () => { });
        s.MarkClean();
        s.Record("b", () => { }, () => { });
        s.Record("c", () => { }, () => { });
        s.Undo();
        s.Undo();
        // The saved step itself fell off, but the state after it is what is left once both are undone.
        Assert.True(s.IsClean);

        var z = new UndoHistory { Limit = 2 };
        z.Record("a", () => { }, () => { });
        z.Record("b", () => { }, () => { });
        z.Record("c", () => { }, () => { });
        // The state before any edit fell off the history.
        z.Undo();
        z.Undo();
        Assert.False(z.IsClean);
    }

    [Fact]
    public void ClearForgetsEverythingAndIsClean()
    {
        var d = new Doc();
        d.Type("a");
        d.Stack.Clear();
        Assert.False(d.Stack.CanUndo);
        Assert.True(d.Stack.IsClean);
    }

    [Fact]
    public void EditsRecordedWhileReplayingAreIgnored()
    {
        var s = new UndoHistory();
        s.Record("a", () => s.Record("echo", () => { }, () => { }), () => { });
        s.Undo();
        Assert.Equal(0, s.UndoCount);
        Assert.Equal(1, s.RedoCount);
        Assert.False(s.IsReplaying);
    }

    [Fact]
    public void ACommandThatThrowsLeavesTheStepWhereItWas()
    {
        var s = new UndoHistory();
        s.Record("a", () => throw new IOException("no"), () => { });
        Assert.Throws<IOException>(() => s.Undo());
        Assert.Equal(1, s.UndoCount);
        Assert.False(s.IsReplaying);
    }

    [Theory]
    [InlineData("z", true, false, false, false, false, UndoShortcut.Undo)]
    [InlineData("Z", true, false, true, false, false, UndoShortcut.Redo)]
    [InlineData("y", true, false, false, false, false, UndoShortcut.Redo)]
    [InlineData("z", false, true, false, false, true, UndoShortcut.Undo)]
    [InlineData("z", false, true, true, false, true, UndoShortcut.Redo)]
    [InlineData("y", false, true, false, false, true, UndoShortcut.None)]
    [InlineData("z", true, false, false, false, true, UndoShortcut.None)]
    [InlineData("z", true, false, false, true, false, UndoShortcut.None)]
    [InlineData("z", false, false, false, false, false, UndoShortcut.None)]
    [InlineData("Enter", true, false, false, false, false, UndoShortcut.None)]
    public void ShortcutsReadTheChord(string key, bool ctrl, bool meta, bool shift, bool alt, bool mac, UndoShortcut expected) =>
        Assert.Equal(expected, UndoShortcuts.Match(key, ctrl, meta, shift, alt, mac));
}
