using OneApp.Device;

namespace OneApp.Core.Tests;

public class ShareContentTests
{
    [Fact]
    public void ASharePlansAtLeastOneThingAndChecksTheAddress()
    {
        Assert.Throws<ArgumentException>(() => new ShareContent().Validate());
        Assert.Throws<ArgumentException>(() => new ShareContent { Text = "" }.Validate());
        Assert.Throws<ArgumentException>(() => new ShareContent { Url = "not a url" }.Validate());
        Assert.Throws<ArgumentException>(() => new ShareContent { Url = "file:///etc/passwd" }.Validate());
        Assert.Throws<ArgumentException>(() => new ShareContent { Url = "javascript:alert(1)" }.Validate());
        new ShareContent { Text = "hi" }.Validate();
        new ShareContent { Url = "https://example.com/a?b=c" }.Validate();
        new ShareContent { Files = [DeviceFile.FromBytes("a.txt", "text/plain", "x"u8)] }.Validate();
    }

    [Fact]
    public void FilesAreLimitedInCountAndSize()
    {
        var files = Enumerable.Range(0, ShareContent.MaxFiles + 1).Select(i => DeviceFile.FromBytes($"f{i}.txt", "text/plain", "x"u8)).ToArray();
        Assert.Throws<ArgumentException>(() => new ShareContent { Files = files }.Validate());
        new ShareContent { Files = files[..ShareContent.MaxFiles] }.Validate();
        Assert.ThrowsAny<ArgumentException>(() => new ShareContent { Files = [null!] }.Validate());
    }

    [Fact]
    public void AFileMadeFromBytesReadsBackAndDropsFoldersFromItsName()
    {
        using var file = DeviceFile.FromBytes("../x/notes.txt", " text/plain ", "hello"u8);
        Assert.Equal("notes.txt", file.Name);
        Assert.Equal("text/plain", file.MimeType);
        Assert.Equal(5, file.Length);
        using var read = new StreamReader(file.OpenRead());
        Assert.Equal("hello", read.ReadToEnd());
        Assert.Throws<ArgumentException>(() => DeviceFile.FromBytes("", "text/plain", default));
        Assert.Throws<ArgumentException>(() => DeviceFile.FromBytes("a", " ", default));
    }
}
