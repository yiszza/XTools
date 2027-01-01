using Microsoft.Extensions.Logging;
using XTools.Contracts;

namespace XTools.Platform;

internal interface IPasteSource
{
    Task<LauncherInput?> TryCreateInputAsync();
}

/// <summary>
/// 剪贴板读取与写入。所有方法都必须在 UI 线程调用。
/// Clipboard reads and writes. Every method must be called on the UI thread.
/// </summary>
public sealed class ClipboardService : IPasteSource
{
    private readonly ILogger<ClipboardService> _logger;

    /// <summary>
    /// 创建剪贴板服务。
    /// Creates the clipboard service.
    /// </summary>
    /// <param name="logger">
    /// 日志记录器。
    /// The logger.
    /// </param>
    public ClipboardService(ILogger<ClipboardService> logger)
    {
        _logger = logger;
    }

    /// <summary>启动器一次只接收一项。 Read one item for the launcher.</summary>
    public Task<LauncherInput?> TryCreateInputAsync() => ReadAsync(forHistory: false);

    // Preserve the original clipboard snapshot when recording history.
    internal Task<LauncherInput?> ReadForHistoryAsync() => ReadAsync(forHistory: true);

    private async Task<LauncherInput?> ReadAsync(bool forHistory)
    {
        try
        {
            // 先按可用格式分类：纯文本或纯文件时不必进入图片解码（最大 8 MB，还要重新编码 PNG）。
            // Classify by available format first: a text-only or file-only clipboard never reaches image decoding
            // (up to 8 MB, plus a PNG re-encode).
            if (Win32.HasClipboardFiles())
            {
                var files = Win32.GetClipboardFiles();
                if (files is { Length: > 0 })
                {
                    var items = forHistory ? new List<FileItem>(files.Length) : null;
                    foreach (var path in files)
                    {
                        if (string.IsNullOrEmpty(path)) continue;
                        var file = new FileItem(path, Directory.Exists(path));
                        if (items is not null) items.Add(file);
                        else if (!file.IsDirectory) return LauncherInput.FromFiles(string.Empty, [file]);
                    }

                    return items is { Count: > 0 } ? LauncherInput.FromFiles(string.Empty, items) : null;
                }
            }

            // 剪贴板读取必须在 UI 线程完成；图片解码/转码在后台线程完成，全程不落盘。
            // The clipboard must be read on the UI thread; image decoding/transcoding runs on a background thread and nothing touches the disk.
            if (Win32.HasClipboardImage() && Win32.TryReadClipboardImage(out var imageBytes, out var format))
            {
                var png = await Task.Run(() => EncodePng(imageBytes, format)).ConfigureAwait(true);
                if (png is not null)
                {
                    return LauncherInput.FromImage(string.Empty, png);
                }
            }

            var text = Win32.GetClipboardText();
            if (!string.IsNullOrEmpty(text)) return LauncherInput.FromPastedText(text);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "读取剪贴板失败。");
        }

        return null;
    }

    private static byte[]? EncodePng(byte[] imageBytes, Win32.ClipboardImageFormat format)
    {
        try
        {
            // PNG 格式的剪贴板数据本身已经是目标格式，直接复用。
            // PNG clipboard data is already in the target format, so it is reused as is.
            if (format == Win32.ClipboardImageFormat.Png)
            {
                return imageBytes;
            }

            using var input = new MemoryStream(imageBytes, writable: false);
            using var bitmap = new System.Drawing.Bitmap(input);
            using var output = new MemoryStream();
            bitmap.Save(output, System.Drawing.Imaging.ImageFormat.Png);
            return output.ToArray();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 读取剪贴板文本。
    /// Reads the clipboard text.
    /// </summary>
    /// <returns>
    /// 文本；没有文本时为 <see langword="null"/>。
    /// The text, or <see langword="null"/> when there is none.
    /// </returns>
    public Task<string?> GetTextAsync() => Task.FromResult(Win32.GetClipboardText());

    /// <summary>
    /// 把文本写入剪贴板。
    /// Writes text to the clipboard.
    /// </summary>
    /// <param name="text">
    /// 文本。
    /// The text.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="true"/>。
    /// <see langword="true"/> on success.
    /// </returns>
    public bool SetText(string text)
    {
        if (!Win32.SetClipboardText(text))
        {
            _logger.LogWarning("写入剪贴板失败。");
            return false;
        }

        return true;
    }

    /// <summary>
    /// 把文件或文件夹路径写入剪贴板。
    /// Writes file or folder paths to the clipboard.
    /// </summary>
    /// <param name="paths">
    /// 路径列表。
    /// The paths.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="true"/>。
    /// <see langword="true"/> on success.
    /// </returns>
    public bool SetFiles(IReadOnlyList<string> paths) => Win32.SetClipboardFiles(paths);

    /// <summary>
    /// 把 PNG 图片写入剪贴板。
    /// Writes a PNG image to the clipboard.
    /// </summary>
    /// <param name="pngBytes">
    /// PNG 字节。
    /// PNG bytes.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="true"/>。
    /// <see langword="true"/> on success.
    /// </returns>
    public bool SetImage(byte[] pngBytes) => Win32.SetClipboardImage(pngBytes);
}
