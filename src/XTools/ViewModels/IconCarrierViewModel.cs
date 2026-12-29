using CommunityToolkit.Mvvm.ComponentModel;
using AwAUI.UI;
using XTools.Contracts;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 带图标的列表项基类：图片、表情符号与默认字形三者取其一。
/// Base class for list items that carry an icon; exactly one of image, emoji or default glyph is shown.
/// </summary>
public abstract partial class IconCarrierViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImage))]
    private ImageSource? _image;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEmoji))]
    private string? _emoji;

    [ObservableProperty]
    private string _glyph = "\uE8A5";

    /// <summary>
    /// 是否有图片。
    /// Whether an image is present.
    /// </summary>
    public bool HasImage => Image is not null;

    /// <summary>
    /// 是否有表情符号。
    /// Whether an emoji is present.
    /// </summary>
    public bool HasEmoji => !string.IsNullOrEmpty(Emoji);

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isHovered;

    private int _iconVersion;

    /// <summary>
    /// 按图标描述加载图片。
    /// Loads an image from the supplied icon spec.
    /// </summary>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    /// <param name="spec">
    /// 插件提供的图标描述。
    /// Icon spec supplied by the plugin.
    /// </param>
    /// <param name="fallbackPath">
    /// 没有描述时使用的路径。
    /// Path used when no spec is supplied.
    /// </param>
    /// <param name="size">
    /// 像素尺寸。
    /// Pixel size.
    /// </param>
    /// <returns>
    /// 表示加载完成的任务。
    /// A task that represents the load.
    /// </returns>
    protected async Task LoadIconAsync(IconService icons, IconSpec? spec, string? fallbackPath, uint size)
    {
        // A reused result may change its icon while an earlier file is still loading.
        var version = ++_iconVersion;
        if (spec?.Kind == IconKind.Emoji)
        {
            Image = null;
            Emoji = spec.Value;
            return;
        }

        Emoji = null;
        var path = spec is { Kind: IconKind.File, Value: { } value } ? value : fallbackPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            Image = icons.GetDefaultIcon();
            return;
        }

        if (icons.TryGetCached(path, size, out var cached))
        {
            Image = cached;
            return;
        }

        var load = icons.GetAsync(path, size);
        if (!load.IsCompleted) Image = null;
        var image = await load;
        if (version == _iconVersion) Image = image;
    }
}
