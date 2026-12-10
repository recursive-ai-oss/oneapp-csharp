using OneApp.Browser.Internal;
using OneUI.Components;

namespace OneApp.Browser.Tests;

/// <summary>The bridge's event details become the payload classes, and what handlers decided goes back.</summary>
public sealed class RichEventTests
{
    [Fact]
    public void APointerEventKeepsItsTypeAndPressure()
    {
        var e = Assert.IsType<PointerEvent>(RichEvents.Build("pointerdown", 7, 2, "{\"pointerType\":\"pen\",\"pressure\":0.75,\"buttons\":1,\"clientX\":3,\"tiltX\":-20,\"isPrimary\":false}"));
        Assert.Equal("pen", e.PointerType);
        Assert.Equal(0.75, e.Pressure);
        Assert.Equal(1, e.Buttons);
        Assert.Equal(-20, e.TiltX);
        Assert.False(e.IsPrimary);
        Assert.True(e.CtrlKey);
        Assert.Equal(7, e.Target);
    }

    [Fact]
    public void AResizeCarriesTheViewportAndAVisibilityChangeCarriesHidden()
    {
        var resize = Assert.IsType<ResizeEvent>(RichEvents.Build("resize", ChangeSetProtocol.WindowNode, 0, "{\"innerWidth\":640,\"innerHeight\":400.5}"));
        Assert.Equal((640.0, 400.5), (resize.InnerWidth, resize.InnerHeight));
        Assert.Equal(ChangeSetProtocol.WindowNode, resize.Target);
        var visibility = Assert.IsType<VisibilityChangeEvent>(RichEvents.Build("visibilitychange", ChangeSetProtocol.DocumentNode, 0, "{\"hidden\":true}"));
        Assert.True(visibility.Hidden);
        Assert.False(Assert.IsType<VisibilityChangeEvent>(RichEvents.Build("visibilitychange", ChangeSetProtocol.DocumentNode, 0, "{}")).Hidden);
    }

    [Fact]
    public void AWheelEventKeepsItsDeltaMode()
    {
        var e = Assert.IsType<WheelEvent>(RichEvents.Build("wheel", 1, 1, "{\"deltaX\":4,\"deltaY\":-100,\"deltaMode\":1}"));
        Assert.Equal(WheelDeltaMode.Line, e.DeltaMode);
        Assert.True(e.ShiftKey);
        Assert.Equal(-100, e.DeltaY);
    }

    [Fact]
    public void APasteCarriesItsClipboardData()
    {
        var e = Assert.IsType<ClipboardEvent>(RichEvents.Build("paste", 1, 0, "{\"clipboardData\":{\"data\":{\"text/plain\":\"hi\",\"text/html\":\"<b>hi</b>\"},\"files\":[{\"name\":\"a.png\",\"type\":\"image/png\",\"size\":12}]}}"));
        Assert.Equal("hi", e.ClipboardData.GetData("text/plain"));
        Assert.Equal("<b>hi</b>", e.ClipboardData.GetData("text/html"));
        var file = Assert.Single(e.ClipboardData.Files);
        Assert.Equal(("a.png", "image/png", 12L), (file.Name, file.MimeType, file.Size));
    }

    [Fact]
    public void ADroppedFileCanBeReadInsideTheDropAndALaterDragOnlySaysFilesAreComing()
    {
        RichEvents.FileSource = static handle => handle == 41 ? "hello"u8.ToArray() : [];
        try
        {
            var drop = Assert.IsType<DragEvent>(RichEvents.Build("drop", 1, 0, "{\"dataTransfer\":{\"data\":{},\"files\":[{\"name\":\"a.txt\",\"type\":\"text/plain\",\"size\":5,\"handle\":41},{\"name\":\"big.bin\",\"type\":\"\",\"size\":9,\"handle\":0}]}}"));
            Assert.Equal(2, drop.DataTransfer.Files.Count);
            using (var reader = new StreamReader(drop.DataTransfer.Files[0].Open()))
            {
                Assert.Equal("hello", reader.ReadToEnd());
            }

            Assert.Throws<NotSupportedException>(() => drop.DataTransfer.Files[1].Open());
        }
        finally
        {
            RichEvents.FileSource = null;
        }

        var over = Assert.IsType<DragEvent>(RichEvents.Build("dragover", 1, 0, "{\"dataTransfer\":{\"data\":{},\"files\":[],\"hasFiles\":true}}"));
        Assert.Contains("Files", over.DataTransfer.Types);
    }

    [Fact]
    public void ACopyHandlerTheDataGoesBack()
    {
        var e = Assert.IsType<ClipboardEvent>(RichEvents.Build("copy", 1, 0, "{\"clipboardData\":{\"data\":{}}}"));
        e.ClipboardData.SetData("text/plain", "mine");
        e.PreventDefault();
        Assert.Equal("{\"f\":2,\"d\":{\"text/plain\":\"mine\"},\"drop\":\"none\",\"allowed\":\"all\"}", RichEvents.Answer(e));
    }

    [Fact]
    public void ADragOverAnswersWithTheDropEffect()
    {
        var e = Assert.IsType<DragEvent>(RichEvents.Build("dragover", 1, 0, "{\"dataTransfer\":{\"data\":{},\"effectAllowed\":\"copyMove\",\"dropEffect\":\"none\"}}"));
        e.DataTransfer.DropEffect = DragEffects.Move;
        e.PreventDefault();
        var answer = RichEvents.Answer(e);
        Assert.Contains("\"drop\":\"move\"", answer, StringComparison.Ordinal);
        Assert.Contains("\"allowed\":\"copyMove\"", answer, StringComparison.Ordinal);
    }

    [Fact]
    public void BeforeInputKeepsItsInputTypeAndComposingFlag()
    {
        var e = Assert.IsType<InputEvent>(RichEvents.Build("beforeinput", 1, 0, "{\"inputType\":\"insertCompositionText\",\"data\":\"你\",\"isComposing\":true}"));
        Assert.Equal("insertCompositionText", e.InputType);
        Assert.Equal("你", e.Data);
        Assert.True(e.IsComposing);
    }

    [Fact]
    public void TouchesAreCapped()
    {
        var points = string.Join(",", Enumerable.Range(0, 100).Select(i => "{\"identifier\":" + i + "}"));
        var e = Assert.IsType<TouchEvent>(RichEvents.Build("touchstart", 1, 0, "{\"touches\":[" + points + "]}"));
        Assert.Equal(32, e.Touches.Count);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"clipboardData\":")]
    public void MalformedDetailsAreDropped(string detail) => Assert.Null(RichEvents.Build("paste", 1, 0, detail));

    [Fact]
    public void WrongTypedFieldsFallBackToDefaults()
    {
        var e = Assert.IsType<PointerEvent>(RichEvents.Build("pointermove", 1, 0, "{\"pressure\":\"high\",\"pointerType\":5,\"clientX\":1e999}"));
        Assert.Equal(0, e.Pressure);
        Assert.Equal("mouse", e.PointerType);
        Assert.Equal(0, e.ClientX);
    }
}
