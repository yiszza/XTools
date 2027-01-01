using XTools.Contracts;
using XTools.Localization;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 搜索框中的一个输入块。
/// An input chip in the search box.
/// </summary>
public sealed class InputChipViewModel : SearchChipViewModel
{
    /// <summary>
    /// 创建文本输入块。
    /// Creates a text input chip.
    /// </summary>
    /// <param name="text">
    /// 完整的文本。
    /// The complete text.
    /// </param>
    public InputChipViewModel(string text)
    {
        Text = text;
        DisplayName = MultilineText.BuildPreview(text.Length > 256 ? text[..256] : text);
        ToolTip = text.Length <= MaxToolTipLength ? text : text[..MaxToolTipLength] + "…";
        IsTextChip = true;
        Glyph = string.Empty;
    }

    /// <summary>
    /// 创建输入块。
    /// Creates an input chip.
    /// </summary>
    /// <param name="item">
    /// 输入项。
    /// Input item.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    public InputChipViewModel(InputItem item, IconService icons)
    {
        Item = item;
        switch (item)
        {
            case ImageItem image:
                DisplayName = image.HasInMemoryData ? string.Empty : Path.GetFileName(image.ImagePath);
                ToolTip = image.HasInMemoryData ? Strings.chip_image_tip.CurrentValue : image.ImagePath;
                Glyph = "\uEB9F";
                if (image.HasInMemoryData)
                {
                    // 恢复窗口时复用同一张图片的缩略图。
                    // Reuse the thumbnail when the launcher restores this input.
                    _ = LoadImageDataAsync(image);
                }
                else
                {
                    _ = LoadIconAsync(
                        icons,
                        IconSpec.FromFile(image.ImagePath),
                        image.ImagePath,
                        28
                    );
                }

                break;

            case FileItem file:
                DisplayName = Path.GetFileName(file.Path.TrimEnd(Path.DirectorySeparatorChar));
                ToolTip = file.Path;
                Glyph = file.IsDirectory ? "\uE8B7" : "\uE8A5";
                _ = LoadIconAsync(icons, IconSpec.FromFile(file.Path), file.Path, 28);
                break;

            default:
                DisplayName = Strings.chip_input.CurrentValue;
                ToolTip = string.Empty;
                break;
        }
    }

    private const int MaxToolTipLength = 1024;

    /// <summary>
    /// 输入项；文本块为 <see langword="null"/>。
    /// The input item; <see langword="null"/> for a text chip.
    /// </summary>
    public InputItem? Item { get; }

    /// <summary>
    /// 文本块保存的完整文本；图片/文件块为 <see langword="null"/>。
    /// The complete text held by a text chip; <see langword="null"/> for image/file chips.
    /// </summary>
    public string? Text { get; }

    private async Task LoadImageDataAsync(ImageItem item)
    {
        var bitmap = await ImageThumbnailCache.GetOrLoadAsync(item).ConfigureAwait(true);
        if (bitmap is not null)
        {
            Image = bitmap;
        }
    }
}
