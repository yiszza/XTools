using System.Drawing;
using XTools.Contracts;
using XTools.Platform;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class ThumbnailTests
{
    [Fact]
    public async Task 同一输入项复用限尺寸缩略图任务()
    {
        var png = Encode(1920, 1080);
        var buffer = new byte[png.Length + 12];
        png.CopyTo(buffer, 8);
        var item = new ImageItem(buffer.AsMemory(8, png.Length));
        var first = ImageThumbnailCache.GetOrLoadAsync(item);
        var second = ImageThumbnailCache.GetOrLoadAsync(item);
        Assert.Same(first, second);
        var source = await first;
        Assert.NotNull(source);
        Assert.Equal(png, item.PngData.ToArray());
    }

    [Fact]
    public void 竖图按长边缩放且不放大小图()
    {
        using var tall = new MemoryStream(Encode(300, 600));
        using var small = new MemoryStream(Encode(12, 16));
        var tallPng = IconService.EncodeThumbnailPng(tall, 40);
        var smallPng = IconService.EncodeThumbnailPng(small, 40);
        Assert.NotNull(tallPng);
        Assert.NotNull(smallPng);
        using var tallBitmap = new Bitmap(new MemoryStream(tallPng!));
        using var smallBitmap = new Bitmap(new MemoryStream(smallPng!));
        Assert.Equal(new Size(20, 40), tallBitmap.Size);
        Assert.Equal(new Size(12, 16), smallBitmap.Size);
    }

    [Fact]
    public async Task 损坏图片返回空缩略图()
    {
        var item = new ImageItem(new byte[] { 0, 1, 2 });
        Assert.Null(await ImageThumbnailCache.GetOrLoadAsync(item));
    }

    private static byte[] Encode(int width, int height)
    {
        using var bitmap = new Bitmap(width, height);
        using (var graphics = Graphics.FromImage(bitmap)) graphics.Clear(Color.Navy);
        using var output = new MemoryStream();
        bitmap.Save(output, System.Drawing.Imaging.ImageFormat.Png);
        return output.ToArray();
    }
}
