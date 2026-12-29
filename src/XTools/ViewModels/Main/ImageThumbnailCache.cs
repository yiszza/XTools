using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AwAUI.UI;
using XTools.Contracts;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 按图片输入项缓存缩略图，重建输入块时复用。
/// Caches a thumbnail per image input so rebuilding the chips does not decode it again.
/// </summary>
internal static class ImageThumbnailCache
{
    private const int MaxEdge = 120;
    private static readonly ConditionalWeakTable<ImageItem, Lazy<Task<ImageSource?>>> Entries = new();

    public static Task<ImageSource?> GetOrLoadAsync(ImageItem item) =>
        Entries.GetValue(item, static image => new Lazy<Task<ImageSource?>>(
            () => Task.Run(() => Decode(image)))).Value;

    private static ImageSource? Decode(ImageItem item)
    {
        try
        {
            using var stream = MemoryMarshal.TryGetArray(item.PngData, out var segment) && segment.Array is not null
                ? new MemoryStream(segment.Array, segment.Offset, segment.Count, writable: false)
                : item.OpenRead();
            return IconService.DecodeThumbnail(stream, MaxEdge);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
