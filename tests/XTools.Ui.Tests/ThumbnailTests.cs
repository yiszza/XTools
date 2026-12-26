using Avalonia;
using Avalonia.Headless.XUnit;
using SkiaSharp;
using XTools.Contracts;
using XTools.Platform;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class ThumbnailTests
{
    [AvaloniaFact]
    public async Task 同一输入项复用限尺寸缩略图()
    {
        var png = Encode(1920, 1080);
        var buffer = new byte[png.Length + 12];
        png.CopyTo(buffer, 8);
        var item = new ImageItem(buffer.AsMemory(8, png.Length));
        var first = ImageThumbnailCache.GetOrLoadAsync(item);
        var second = ImageThumbnailCache.GetOrLoadAsync(item);
        Assert.Same(first, second);
        var bitmap = await first;
        Assert.NotNull(bitmap);
        Assert.Equal(120, bitmap.PixelSize.Width);
        Assert.InRange(bitmap.PixelSize.Height, 67, 68);
        Assert.Equal(png, item.PngData.ToArray());
    }

    [AvaloniaFact]
    public void 竖图按长边缩放且不放大小图()
    {
        using var tall = new MemoryStream(Encode(300, 600));
        using var small = new MemoryStream(Encode(12, 16));
        using var icon = IconService.DecodeThumbnail(tall, 40);
        using var original = IconService.DecodeThumbnail(small, 40);
        Assert.Equal(new PixelSize(20, 40), icon.PixelSize);
        Assert.Equal(new PixelSize(12, 16), original.PixelSize);
    }

    [AvaloniaFact]
    public async Task 损坏图片返回空缩略图()
    {
        var item = new ImageItem(new byte[] { 0, 1, 2 });
        Assert.Null(await ImageThumbnailCache.GetOrLoadAsync(item));
    }

    private static byte[] Encode(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Navy);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
