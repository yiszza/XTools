using Xunit;

namespace XTools.Contracts.Tests;

public sealed class LauncherInputTests
{
    [Fact]
    public void InputCollectionsCannotBeRewrittenByAnotherHandler()
    {
        var file = new FileItem("one.txt", false);
        var inputs = new[]
        {
            LauncherInput.FromFiles("", [file]),
            LauncherInput.FromImage("", "one.png"),
            LauncherInput.FromImage("", new byte[] { 1 }),
            LauncherInput.FromPastedText("", [file]),
        };
        foreach (var input in inputs)
        {
            var first = input.Items[0];
            if (input.Items is IList<InputItem> list)
                Assert.Throws<NotSupportedException>(() => list[0] = new FileItem("other", false));
            Assert.Same(first, input.Items[0]);
        }
    }

    [Fact]
    public void ImageSnapshotsOnlyTheSuppliedSliceBeforeTheProducerReusesItsBuffer()
    {
        byte[] buffer = [0, 1, 2, 3, 4];
        var image = new ImageItem(buffer.AsMemory(1, 3));
        Array.Clear(buffer);
        Assert.Equal(new byte[] { 1, 2, 3 }, image.PngData.ToArray());
        using var stream = image.OpenRead();
        Assert.Equal(1, stream.ReadByte());
        Assert.False(Assert.IsType<MemoryStream>(stream).TryGetBuffer(out _));
    }

    [Fact]
    public void MixedInputSnapshotsOrderAndPreservesInternalWhitespace()
    {
        var file = new FileItem("notes.txt", false);
        var image = new ImageItem(new byte[] { 1, 2, 3 });
        var items = new List<InputItem> { file, image, file };
        var input = LauncherInput.FromItems("  第一行\r\n  second  ", items);
        items.Clear();

        Assert.Equal("第一行\r\n  second", input.Text);
        Assert.Equal([file, image, file], input.Items);
        Assert.True(input.HasItem(InputType.File));
        Assert.True(input.HasItem(InputType.Image));
        Assert.False(input.HasItem(InputType.Folder));
        Assert.False(input.IsTextOnly);
    }

    [Fact]
    public void FilesAcceptFoldersButMixedInputRejectsThem()
    {
        var folder = new FileItem("folder", true);
        var files = new[] { folder };
        var input = LauncherInput.FromFiles("  query ", files);
        files[0] = new FileItem("other.txt", false);

        Assert.Equal("query", input.Text);
        Assert.Same(folder, Assert.Single(input.Items));
        Assert.True(input.HasItem(InputType.Folder));
        Assert.False(input.HasItem(InputType.File));
        Assert.Throws<ArgumentException>(() => LauncherInput.FromItems("", [files[0], folder]));
    }

    [Fact]
    public void EmptyMixedListProducesTextOnlyInput()
    {
        var input = LauncherInput.FromItems(null!, []);
        Assert.Empty(input.Text);
        Assert.True(input.IsTextOnly);
        Assert.Empty(input.Items);
    }

    [Fact]
    public void InvalidListsAndUnsupportedItemsFailAtConstruction()
    {
        Assert.Throws<ArgumentNullException>(() => LauncherInput.FromFiles("", null!));
        Assert.Throws<ArgumentNullException>(() => LauncherInput.FromItems("", null!));
        Assert.Throws<ArgumentException>(() => LauncherInput.FromFiles("", [new("a", false), null!]));
        Assert.Throws<ArgumentException>(() => LauncherInput.FromItems("", [null!]));
        Assert.Throws<ArgumentException>(() => LauncherInput.FromItems("", [new UnknownItem()]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t")]
    public void RejectsBlankImagePaths(string? path)
    {
        Assert.Throws<ArgumentException>(() => new ImageItem(path!));
        Assert.Throws<ArgumentException>(() => LauncherInput.FromImage("query", path!));
    }

    [Fact]
    public void RejectsEmptyImageBuffers()
    {
        Assert.Throws<ArgumentException>(() => new ImageItem(ReadOnlyMemory<byte>.Empty));
        Assert.Throws<ArgumentException>(() => LauncherInput.FromImage("", ReadOnlyMemory<byte>.Empty));
    }

    [Fact]
    public void InMemoryStreamsRespectSliceBoundariesAndHaveIndependentPositions()
    {
        byte[] bytes = [0, 137, 80, 78, 71, 0];
        var item = new ImageItem(bytes.AsMemory(1, 4));
        Assert.Equal(4, item.Length);
        using var first = item.OpenRead();
        using var second = item.OpenRead();
        Assert.False(first.CanWrite);
        Assert.Equal(137, first.ReadByte());
        Assert.Equal(0, second.Position);
        var read = new byte[4];
        second.ReadExactly(read);
        Assert.Equal(bytes[1..5], read);
        Assert.Equal(-1, second.ReadByte());
        Assert.Equal(80, first.ReadByte());
    }

    [Fact]
    public void FileImagesReadOnDemandAndReleaseTheFileAfterDisposal()
    {
        var directory = Directory.CreateTempSubdirectory("xtools-image-");
        try
        {
            var path = Path.Combine(directory.FullName, "图片.png");
            var item = new ImageItem(path);
            Assert.False(item.HasInMemoryData);
            Assert.Throws<FileNotFoundException>(() => item.OpenRead());
            byte[] content = [137, 80, 78, 71];
            File.WriteAllBytes(path, content);
            Assert.Equal(content.Length, item.Length);
            using (var stream = item.OpenRead())
            {
                Assert.False(stream.CanWrite);
                var actual = new byte[content.Length];
                stream.ReadExactly(actual);
                Assert.Equal(content, actual);
            }
            File.Delete(path);
            Assert.Throws<FileNotFoundException>(() => item.Length);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed record UnknownItem : InputItem;
}
