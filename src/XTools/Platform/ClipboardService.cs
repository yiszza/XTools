using Microsoft.Extensions.Logging;
using XTools.Contracts;

namespace XTools.Platform;

internal interface IPasteSource
{
    bool HasInterceptableContent();
    Task<LauncherInput?> TryCreateInputAsync(string currentText);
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

    /// <summary>
    /// 按“文件、文件夹 &gt; 图片 &gt; 多行文本”的优先级读取剪贴板。
    /// 单行纯文本返回 <see langword="null"/>，由文本框执行默认粘贴；多行文本返回完整文本输入，
    /// 由宿主显示为输入块而不是塞进单行文本框。
    /// Reads the clipboard with the priority "files, folders &gt; image &gt; multi-line text".
    /// Single-line plain text returns <see langword="null"/> so the text box performs the default paste; multi-line
    /// text returns the complete text input so the host can show it as an input chip instead of squeezing it into
    /// the single-line text box.
    /// </summary>
    /// <param name="currentText">
    /// 当前搜索文本。
    /// The current search text.
    /// </param>
    /// <returns>
    /// 新的输入；没有可拦截的内容时为 <see langword="null"/>。
    /// The new input, or <see langword="null"/> when there is nothing to intercept.
    /// </returns>
    public async Task<LauncherInput?> TryCreateInputAsync(string currentText)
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
                    var items = new List<FileItem>(files.Length);
                    foreach (var path in files)
                    {
                        if (string.IsNullOrEmpty(path))
                        {
                            continue;
                        }

                        items.Add(new FileItem(path, Directory.Exists(path)));
                    }

                    if (items.Count > 0)
                    {
                        return LauncherInput.FromFiles(currentText, items);
                    }
                }
            }

            // 剪贴板读取必须在 UI 线程完成；图片解码/转码在后台线程完成，全程不落盘。
            // The clipboard must be read on the UI thread; image decoding/transcoding runs on a background thread and nothing touches the disk.
            if (Win32.HasClipboardImage() && Win32.TryReadClipboardImage(out var imageBytes, out var format))
            {
                var png = await Task.Run(() => EncodePng(imageBytes, format)).ConfigureAwait(true);
                if (png is not null)
                {
                    return LauncherInput.FromImage(currentText, png);
                }
            }

            var text = Win32.GetClipboardText();
            if (text is not null && MultilineText.IsMultiline(text))
            {
                return LauncherInput.FromPastedText(text);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "读取剪贴板失败。");
        }

        return null;
    }

    /// <summary>
    /// 同步判断剪贴板是否含有需要宿主拦截的粘贴内容（文件、图片或多行文本）。
    /// 单行文本返回 <see langword="false"/>，交给文本框默认粘贴。
    /// Synchronously checks whether the clipboard holds content the host must intercept (files, an image, or
    /// multi-line text). Single-line text returns <see langword="false"/> so the text box performs the default paste.
    /// </summary>
    /// <returns>
    /// 需要宿主处理时为 <see langword="true"/>。
    /// <see langword="true"/> when the host needs to handle the paste.
    /// </returns>
    public bool HasInterceptableContent()
    {
        try
        {
            return Win32.HasClipboardFiles()
                || Win32.HasClipboardImage()
                || MultilineText.IsMultiline(Win32.GetClipboardText());
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "读取剪贴板失败。");
            return false;
        }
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
