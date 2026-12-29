using System.Drawing;
using XTools.Platform;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class ShellIconTests
{
    private static string ExplorerPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    [Theory]
    [InlineData(48)]
    [InlineData(256)]
    public void 系统图标按目标尺寸输出(int size)
    {
        var png = Win32.ExtractIconPng(ExplorerPath, size);
        Assert.NotNull(png);
        using var stream = new MemoryStream(png!, writable: false);
        using var bitmap = new Bitmap(stream);
        Assert.Equal(size, bitmap.Width);
        Assert.Equal(size, bitmap.Height);
    }
}
