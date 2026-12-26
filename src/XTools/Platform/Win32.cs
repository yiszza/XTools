using System.Runtime.InteropServices;
using System.Text;

namespace XTools.Platform;

/// <summary>
/// Win32 调用封装。Avalonia 负责窗口与渲染，这里只保留热键、剪贴板、图标提取与窗口焦点等系统能力。
/// Wrapper for Win32 calls. Avalonia handles windows and rendering; this class keeps only system
/// capabilities such as hotkeys, the clipboard, icon extraction, and window focus.
/// </summary>
internal static class Win32
{
    /// <summary>
    /// 热键消息。
    /// The WM_HOTKEY message.
    /// </summary>
    public const uint WmHotkey = 0x0312;

    private const int MonitorDefaultToNearest = 2;
    private const uint CfUnicodeText = 13;
    private const uint CfDib = 8;
    private const uint CfDibV5 = 17;
    private const uint CfHDrop = 15;
    private const uint GmemMoveable = 0x0042;
    private const uint ShgfiIcon = 0x000000100;
    private const uint ShgfiLargeIcon = 0x000000000;
    private const uint ShgfiSysIconIndex = 0x000004000;
    private const uint IldTransparent = 0x000000001;
    private const int ShilLarge = 0x0;
    private const int ShilExtraLarge = 0x2;
    private const int ShilJumbo = 0x4;

    /// <summary>
    /// 注册全局热键。
    /// Registers a global hotkey (RegisterHotKey).
    /// </summary>
    public static bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint virtualKey) =>
        RegisterHotKeyNative(hwnd, id, modifiers, virtualKey);

    /// <summary>
    /// 注销全局热键。
    /// Unregisters a global hotkey (UnregisterHotKey).
    /// </summary>
    public static void UnregisterHotKey(nint hwnd, int id) => UnregisterHotKeyNative(hwnd, id);

    /// <summary>
    /// 获取鼠标位置（屏幕像素）。
    /// Gets the cursor position in screen pixels (GetCursorPos).
    /// </summary>
    public static (int X, int Y) GetCursorPosition() =>
        GetCursorPos(out var point) ? (point.X, point.Y) : (0, 0);

    /// <summary>
    /// 获取指定屏幕坐标所在显示器的工作区。
    /// Gets the monitor work area containing the given screen coordinates (MonitorFromPoint / GetMonitorInfo).
    /// </summary>
    public static (int Left, int Top, int Right, int Bottom) GetWorkArea(int screenX, int screenY)
    {
        var monitor = MonitorFromPoint(new NativePoint { X = screenX, Y = screenY }, MonitorDefaultToNearest);
        var info = new NativeMonitorInfo { Size = Marshal.SizeOf<NativeMonitorInfo>() };
        if (monitor == 0 || !GetMonitorInfo(monitor, ref info))
        {
            return (0, 0, 1920, 1080);
        }

        return (info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom);
    }

    /// <summary>
    /// 获取前台窗口句柄。
    /// Gets the foreground window handle (GetForegroundWindow).
    /// </summary>
    public static nint GetForegroundWindow() => GetForegroundWindowNative();

    /// <summary>
    /// 把窗口设为前台。
    /// Brings a window to the foreground (SetForegroundWindow).
    /// </summary>
    public static void SetForegroundWindow(nint hwnd) => SetForegroundWindowNative(hwnd);

    /// <summary>
    /// 判断窗口句柄是否仍然有效。
    /// Checks whether a window handle is still valid (IsWindow).
    /// </summary>
    public static bool IsWindow(nint hwnd) => IsWindowNative(hwnd);

    /// <summary>
    /// 模拟按下并释放 Ctrl+V。
    /// Simulates pressing and releasing Ctrl+V (keybd_event).
    /// </summary>
    public static void SendPasteShortcut()
    {
        const byte VkControl = 0x11;
        const byte VkV = 0x56;
        const uint KeyUp = 0x0002;
        keybd_event(VkControl, 0, 0, 0);
        keybd_event(VkV, 0, 0, 0);
        keybd_event(VkV, 0, KeyUp, 0);
        keybd_event(VkControl, 0, KeyUp, 0);
    }

    /// <summary>
    /// 获取剪贴板序列号；每次剪贴板内容变化时递增。
    /// Gets the clipboard sequence number, which increments on every clipboard change (GetClipboardSequenceNumber).
    /// </summary>
    /// <returns>
    /// 序列号；无法读取时为 0。
    /// The sequence number, or 0 when it cannot be read.
    /// </returns>
    public static uint GetClipboardSequenceNumber() => GetClipboardSequenceNumberNative();

    /// <summary>
    /// 剪贴板是否含文件/文件夹，不需要打开剪贴板取数据。
    /// Whether the clipboard holds files or folders, without opening it to read data.
    /// </summary>
    /// <returns>
    /// 含文件时为 <see langword="true"/>。
    /// <see langword="true"/> when files are present.
    /// </returns>
    public static bool HasClipboardFiles() => IsClipboardFormatAvailable(CfHDrop);

    /// <summary>
    /// 剪贴板是否含位图，不需要真正解码。
    /// Whether the clipboard holds a bitmap, without decoding it.
    /// </summary>
    /// <returns>
    /// 含位图时为 <see langword="true"/>。
    /// <see langword="true"/> when a bitmap is present.
    /// </returns>
    public static bool HasClipboardImage() => HasClipboardImage(IsClipboardFormatAvailable);

    internal static bool HasClipboardImage(Func<uint, bool> isAvailable)
    {
        if (isAvailable(CfDibV5) || isAvailable(CfDib))
            return true;
        foreach (var format in RegisteredImages.Formats)
            if (format.Id != 0 && isAvailable(format.Id))
                return true;
        return false;
    }

    /// <summary>
    /// 读取剪贴板中的文件与文件夹路径。
    /// Reads file and folder paths from the clipboard (CF_HDROP).
    /// </summary>
    /// <returns>
    /// 路径数组；没有文件时为 <see langword="null"/>。
    /// The paths, or <see langword="null"/> when no files are present.
    /// </returns>
    public static string[]? GetClipboardFiles()
    {
        if (!OpenClipboard(0))
        {
            return null;
        }

        try
        {
            var handle = GetClipboardData(CfHDrop);
            if (handle == 0)
            {
                return null;
            }

            var count = DragQueryFile(handle, 0xFFFFFFFF, null, 0);
            if (count == 0)
            {
                return null;
            }

            var files = new List<string>((int)count);
            for (uint index = 0; index < count; index++)
            {
                var length = DragQueryFile(handle, index, null, 0);
                if (length == 0)
                {
                    continue;
                }

                var buffer = new StringBuilder((int)length + 1);
                if (DragQueryFile(handle, index, buffer, (uint)buffer.Capacity) > 0)
                {
                    files.Add(buffer.ToString());
                }
            }

            return files.Count > 0 ? files.ToArray() : null;
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>
    /// 读取剪贴板文本。
    /// Reads text from the clipboard (CF_UNICODETEXT).
    /// </summary>
    /// <returns>
    /// 文本；没有文本时为 <see langword="null"/>。
    /// The text, or <see langword="null"/> when no text is present.
    /// </returns>
    public static string? GetClipboardText()
    {
        if (!OpenClipboard(0))
        {
            return null;
        }

        try
        {
            var handle = GetClipboardData(CfUnicodeText);
            if (handle == 0)
            {
                return null;
            }

            var pointer = GlobalLock(handle);
            if (pointer == 0)
            {
                return null;
            }

            try
            {
                return Marshal.PtrToStringUni(pointer);
            }
            finally
            {
                GlobalUnlock(handle);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>
    /// 把文本写入剪贴板。
    /// Writes text to the clipboard (CF_UNICODETEXT).
    /// </summary>
    /// <param name="text">
    /// 文本。
    /// The text.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="true"/>。
    /// <see langword="true"/> on success.
    /// </returns>
    public static bool SetClipboardText(string text)
    {
        if (!OpenClipboard(0))
        {
            return false;
        }

        try
        {
            if (!EmptyClipboard())
            {
                return false;
            }

            var bytes = Encoding.Unicode.GetBytes(text + '\0');
            var handle = GlobalAlloc(GmemMoveable, (nuint)bytes.Length);
            if (handle == 0)
            {
                return false;
            }

            var pointer = GlobalLock(handle);
            if (pointer == 0)
            {
                GlobalFree(handle);
                return false;
            }

            try
            {
                Marshal.Copy(bytes, 0, pointer, bytes.Length);
            }
            finally
            {
                GlobalUnlock(handle);
            }

            if (SetClipboardData(CfUnicodeText, handle) == 0)
            {
                GlobalFree(handle);
                return false;
            }

            return true;
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>
    /// 把文件或文件夹路径写入剪贴板（CF_HDROP），供资源管理器粘贴。
    /// Writes file or folder paths to the clipboard (CF_HDROP) for Explorer paste.
    /// </summary>
    /// <param name="paths">
    /// 文件或文件夹路径。
    /// File or folder paths.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="true"/>。
    /// <see langword="true"/> on success.
    /// </returns>
    public static bool SetClipboardFiles(IReadOnlyList<string> paths)
    {
        var existing = paths
            .Where(static path =>
                !string.IsNullOrWhiteSpace(path) && (File.Exists(path) || Directory.Exists(path)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (existing.Length == 0)
        {
            return false;
        }

        if (!OpenClipboard(0))
        {
            return false;
        }

        try
        {
            if (!EmptyClipboard())
            {
                return false;
            }

            var headerSize = Marshal.SizeOf<DropFiles>();
            var payload = Encoding.Unicode.GetBytes(string.Join('\0', existing) + "\0\0");
            var handle = GlobalAlloc(GmemMoveable, (nuint)(headerSize + payload.Length));
            if (handle == 0)
            {
                return false;
            }

            var pointer = GlobalLock(handle);
            if (pointer == 0)
            {
                GlobalFree(handle);
                return false;
            }

            try
            {
                var header = new DropFiles { pFiles = (uint)headerSize, fWide = 1 };
                Marshal.StructureToPtr(header, pointer, false);
                Marshal.Copy(payload, 0, pointer + headerSize, payload.Length);
            }
            finally
            {
                GlobalUnlock(handle);
            }

            if (SetClipboardData(CfHDrop, handle) == 0)
            {
                GlobalFree(handle);
                return false;
            }

            return true;
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>
    /// 把 PNG 图片写入剪贴板（CF_DIB，32 位 BI_RGB）。不保留透明通道，适合截图类内容。
    /// Writes a PNG image to the clipboard (CF_DIB, 32-bit BI_RGB). The alpha channel is not preserved; suitable for screenshot-style content.
    /// </summary>
    /// <param name="pngBytes">
    /// PNG 字节。
    /// PNG bytes.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="true"/>。
    /// <see langword="true"/> on success.
    /// </returns>
    public static bool SetClipboardImage(byte[] pngBytes)
    {
        byte[] dib;
        try
        {
            using var stream = new MemoryStream(pngBytes, writable: false);
            using var bitmap = new System.Drawing.Bitmap(stream);
            var width = bitmap.Width;
            var height = bitmap.Height;
            if (width <= 0 || height <= 0)
            {
                return false;
            }

            var data = bitmap.LockBits(
                new System.Drawing.Rectangle(0, 0, width, height),
                System.Drawing.Imaging.ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                var stride = Math.Abs(data.Stride);
                var imageSize = stride * height;
                dib = new byte[40 + imageSize];
                BitConverter.TryWriteBytes(dib.AsSpan(0), 40);
                BitConverter.TryWriteBytes(dib.AsSpan(4), width);
                BitConverter.TryWriteBytes(dib.AsSpan(8), height);
                BitConverter.TryWriteBytes(dib.AsSpan(12), (short)1);
                BitConverter.TryWriteBytes(dib.AsSpan(14), (short)32);
                BitConverter.TryWriteBytes(dib.AsSpan(16), 0);
                BitConverter.TryWriteBytes(dib.AsSpan(20), imageSize);

                for (var y = 0; y < height; y++)
                {
                    // DIB 使用 bottom-up 行序；源 Bitmap 可能是 top-down，需要翻转。
                    // DIB rows are bottom-up; the source bitmap may be top-down and needs flipping.
                    var sourceRow = data.Stride > 0 ? height - 1 - y : y;
                    Marshal.Copy(data.Scan0 + (sourceRow * data.Stride), dib, 40 + (y * stride), stride);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }
        catch (Exception)
        {
            return false;
        }

        if (!OpenClipboard(0))
        {
            return false;
        }

        try
        {
            if (!EmptyClipboard())
            {
                return false;
            }

            var handle = GlobalAlloc(GmemMoveable, (nuint)dib.Length);
            if (handle == 0)
            {
                return false;
            }

            var pointer = GlobalLock(handle);
            if (pointer == 0)
            {
                GlobalFree(handle);
                return false;
            }

            try
            {
                Marshal.Copy(dib, 0, pointer, dib.Length);
            }
            finally
            {
                GlobalUnlock(handle);
            }

            if (SetClipboardData(CfDib, handle) == 0)
            {
                GlobalFree(handle);
                return false;
            }

            return true;
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>
    /// 剪贴板图片的原始格式。
    /// Raw formats of clipboard images.
    /// </summary>
    public enum ClipboardImageFormat
    {
        /// <summary>
        /// CF_DIB / CF_DIBV5 转换后的 BMP。
        /// A BMP converted from CF_DIB / CF_DIBV5.
        /// </summary>
        Bmp,

        /// <summary>
        /// PNG 原始字节。
        /// Raw PNG bytes.
        /// </summary>
        Png,

        /// <summary>
        /// JPEG/JFIF 原始字节。
        /// Raw JPEG/JFIF bytes.
        /// </summary>
        Jpeg,

        /// <summary>
        /// GIF 原始字节。
        /// Raw GIF bytes.
        /// </summary>
        Gif,
    }

    // Detection and decoding must agree even if the producer does not supply a DIB.
    private static class RegisteredImages
    {
        internal static readonly (uint Id, byte[] Signature, ClipboardImageFormat Format)[] Formats =
        [
            (RegisterClipboardFormat("PNG"), [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], ClipboardImageFormat.Png),
            (RegisterClipboardFormat("BMP"), [0x42, 0x4D], ClipboardImageFormat.Bmp),
            (RegisterClipboardFormat("JFIF"), [0xFF, 0xD8, 0xFF], ClipboardImageFormat.Jpeg),
            (RegisterClipboardFormat("JPEG"), [0xFF, 0xD8, 0xFF], ClipboardImageFormat.Jpeg),
            (RegisterClipboardFormat("GIF"), [0x47, 0x49, 0x46, 0x38], ClipboardImageFormat.Gif),
        ];
    }

    /// <summary>
    /// 读取剪贴板图片原始数据：优先 CF_DIBV5/CF_DIB，再尝试 PNG、BMP、JFIF/JPEG、GIF 注册格式。
    /// 调用方按 <paramref name="format"/> 决定直接写盘还是解码后转 PNG。
    /// Reads raw clipboard image data: CF_DIBV5/CF_DIB first, then the PNG, BMP, JFIF/JPEG, and GIF registered formats.
    /// The caller uses <paramref name="format"/> to decide whether to write the bytes directly or decode and convert them to PNG.
    /// </summary>
    /// <param name="imageBytes">
    /// 图片原始字节。
    /// Raw image bytes.
    /// </param>
    /// <param name="format">
    /// 图片格式。
    /// The image format.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="true"/>。
    /// <see langword="true"/> on success.
    /// </returns>
    public static bool TryReadClipboardImage(out byte[] imageBytes, out ClipboardImageFormat format)
    {
        imageBytes = [];
        format = ClipboardImageFormat.Bmp;
        if (!OpenClipboard(0))
        {
            return false;
        }

        try
        {
            var dibHandle = GetClipboardData(CfDibV5);
            if (dibHandle == 0)
            {
                dibHandle = GetClipboardData(CfDib);
            }

            if (dibHandle != 0 && TryReadDibImage(dibHandle, out imageBytes))
            {
                format = ClipboardImageFormat.Bmp;
                return true;
            }

            foreach (var registered in RegisteredImages.Formats)
            {
                if (TryReadRegisteredImage(registered.Id, registered.Signature, out imageBytes))
                {
                    format = registered.Format;
                    return true;
                }
            }

            return false;
        }
        catch (Exception)
        {
            imageBytes = [];
            return false;
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>
    /// 读取注册剪贴板格式的 HGLOBAL 字节并校验文件签名。
    /// Reads HGLOBAL bytes for a registered clipboard format and validates the file signature.
    /// </summary>
    private static bool TryReadRegisteredImage(uint format, ReadOnlySpan<byte> signature, out byte[] bytes)
    {
        bytes = [];
        if (format == 0)
        {
            return false;
        }

        var handle = GetClipboardData(format);
        if (handle == 0)
        {
            return false;
        }

        var size = GlobalSize(handle);
        if (size < (nuint)signature.Length || size > int.MaxValue)
        {
            return false;
        }

        var pointer = GlobalLock(handle);
        if (pointer == 0)
        {
            return false;
        }

        try
        {
            var buffer = new byte[(int)size];
            Marshal.Copy(pointer, buffer, 0, buffer.Length);

            // 部分应用（例如 .NET DataObject）会在注册格式前加一小段序列化头。
            // 签名只需在开头附近查找，找到后从签名位置截取真正的图片数据。
            // Some applications (for example .NET DataObject) prepend a short serialization header.
            // The signature only needs to be found near the start; the real image data is sliced from its position.
            var probeLength = Math.Min(buffer.Length, 4096);
            var index = buffer.AsSpan(0, probeLength).IndexOf(signature);
            if (index < 0)
            {
                return false;
            }

            bytes = index == 0 ? buffer : buffer[index..];
            return true;
        }
        finally
        {
            GlobalUnlock(handle);
        }
    }

    /// <summary>
    /// 把 CF_DIB/CF_DIBV5 的 HGLOBAL 转成含 14 字节文件头的 BMP。
    /// Converts a CF_DIB/CF_DIBV5 HGLOBAL into a BMP with a 14-byte file header.
    /// </summary>
    private static bool TryReadDibImage(nint handle, out byte[] bmpBytes)
    {
        bmpBytes = [];
        var allocated = GlobalSize(handle);
        if (allocated < 40)
        {
            return false;
        }

        var pointer = GlobalLock(handle);
        if (pointer == 0)
        {
            return false;
        }

        try
        {
            // 有些应用把带 "BM" 文件头的完整 BMP 放进 CF_DIB。
            // 已有文件头时直接返回，不能再补 14 字节。
            // Some applications place a full BMP with a "BM" file header into CF_DIB.
            // When that header is already present, return it as is; do not prepend another 14 bytes.
            if (allocated >= 14 && Marshal.ReadInt16(pointer) == 0x4D42)
            {
                if (allocated > int.MaxValue)
                {
                    return false;
                }

                var fileBuffer = new byte[(int)allocated];
                Marshal.Copy(pointer, fileBuffer, 0, fileBuffer.Length);
                bmpBytes = fileBuffer;
                return true;
            }

            var headerSize = Marshal.ReadInt32(pointer);
            if (headerSize < 40 || (long)headerSize > (long)allocated)
            {
                return false;
            }

            var width = Marshal.ReadInt32(pointer, 4);
            var height = Math.Abs(Marshal.ReadInt32(pointer, 8));
            var bitCount = Marshal.ReadInt16(pointer, 14);
            var compression = Marshal.ReadInt32(pointer, 16);
            var imageSize = Marshal.ReadInt32(pointer, 20);
            var paletteEntries = Marshal.ReadInt32(pointer, 32);

            if (width <= 0 || width > 32768 || height <= 0 || height > 32768)
            {
                return false;
            }

            if (bitCount is not (1 or 4 or 8 or 16 or 24 or 32) || compression is not (0 or 3))
            {
                return false;
            }

            if (paletteEntries < 0 || paletteEntries > 256)
            {
                return false;
            }

            if (paletteEntries == 0 && bitCount <= 8)
            {
                paletteEntries = 1 << bitCount;
            }

            var paletteSize = (long)paletteEntries * 4;
            var maskSize = compression == 3 && headerSize == 40 ? 12 : 0;

            // CF_DIB/CF_DIBV5 的 HGLOBAL 从 BITMAPINFOHEADER 开始，不含 14 字节 BMP 文件头。
            // 这里只扣除头、调色板和掩码，14 字节文件头是随后自己补上的。
            // The CF_DIB/CF_DIBV5 HGLOBAL starts at BITMAPINFOHEADER and has no 14-byte BMP file header.
            // Only the header, palette, and masks are subtracted here; the 14-byte file header is added afterwards.
            var maxPixelBytes = (long)allocated - headerSize - paletteSize - maskSize;
            if (maxPixelBytes <= 0)
            {
                return false;
            }

            long pixelBytes;
            if (imageSize > 0)
            {
                if (imageSize > maxPixelBytes)
                {
                    return false;
                }

                pixelBytes = imageSize;
            }
            else
            {
                pixelBytes = (((long)width * bitCount + 31) / 32 * 4) * height;
                if (pixelBytes > maxPixelBytes)
                {
                    return false;
                }
            }

            var total = 14 + (long)headerSize + paletteSize + maskSize + pixelBytes;
            if (total > int.MaxValue)
            {
                return false;
            }

            var buffer = new byte[total];
            buffer[0] = (byte)'B';
            buffer[1] = (byte)'M';
            BitConverter.TryWriteBytes(buffer.AsSpan(2, 4), (int)total);
            BitConverter.TryWriteBytes(
                buffer.AsSpan(10, 4),
                (int)(14 + (long)headerSize + paletteSize + maskSize));

            // 读取长度已经由 GlobalSize 与头部字段共同校验，不会越过 HGLOBAL。
            // The read length is validated by GlobalSize and the header fields, so it cannot overrun the HGLOBAL.
            Marshal.Copy(pointer, buffer, 14, (int)(headerSize + paletteSize + maskSize + pixelBytes));

            bmpBytes = buffer;
            return true;
        }
        finally
        {
            GlobalUnlock(handle);
        }
    }

    /// <summary>
    /// 提取文件或快捷方式的系统图标并编码为 PNG 字节。
    /// Extracts the system icon of a file or shortcut and encodes it as PNG bytes (SHGetFileInfo / SHGFI_ICON).
    /// </summary>
    /// <param name="path">
    /// 文件路径。
    /// The file path.
    /// </param>
    /// <param name="size">
    /// 期望尺寸。
    /// The desired size.
    /// </param>
    /// <returns>
    /// PNG 字节；失败时为 <see langword="null"/>。
    /// The PNG bytes, or <see langword="null"/> on failure.
    /// </returns>
    public static byte[]? ExtractIconPng(string path, int size)
    {
        var handle = nint.Zero;
        try
        {
            // 优先按目标尺寸取系统图像列表里的图标（48/256px），避免把 32px 图标放大后发虚。
            // Prefer the shell image list entry that matches the target size (48/256 px) instead of upscaling a 32 px
            // icon, which looks blurry on high-DPI displays.
            if (!TryGetShellIcon(path, size, out handle))
            {
                var info = new ShFileInfo();
                var result = SHGetFileInfo(
                    path,
                    0,
                    ref info,
                    (uint)Marshal.SizeOf<ShFileInfo>(),
                    ShgfiIcon | ShgfiLargeIcon);
                if (result == 0 || info.Icon == 0)
                {
                    return null;
                }

                handle = info.Icon;
            }

            return EncodeIconPng(handle, size);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (handle != 0)
            {
                DestroyIcon(handle);
            }
        }
    }

    /// <summary>
    /// 从 shell 图像列表取指定尺寸的图标句柄；失败时返回 <see langword="false"/> 由调用方退回 32px 路径。
    /// Gets an icon handle of the requested size from the shell image list; returns false so the caller can fall back
    /// to the 32 px path.
    /// </summary>
    private static bool TryGetShellIcon(string path, int size, out nint handle)
    {
        handle = nint.Zero;

        // 快捷方式让 shell 解析出目标图标（SYSICONINDEX 对 .lnk 常返回“快捷方式箭头”，图标语义不对）。
        // Shortcuts keep the shell-resolved target icon: SYSICONINDEX often returns the shortcut overlay arrow for a .lnk.
        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var info = new ShFileInfo();
        var result = SHGetFileInfo(
            path,
            0,
            ref info,
            (uint)Marshal.SizeOf<ShFileInfo>(),
            ShgfiSysIconIndex);
        if (result == 0)
        {
            return false;
        }

        // 原生 SHFILEINFO 里 hIcon 与 iIcon 是两个相邻字段（不是联合体）：只请求序号时从 iIcon 读。
        // Native SHFILEINFO keeps hIcon and iIcon as two adjacent fields (not a union); when only the index is
        // requested, read it from iIcon.
        var index = info.IconIndex;
        // 100% 缩放下 48px 以内沿用 32px 系统图标（与旧行为一致，避免只带 16px 资源的旧式卸载程序显得更小）；
        // 只有真正需要更大像素（高 DPI 缩放、或显式请求 256px）时才取 48/256px 图像列表。
        // At 100% scaling, 32 px system icons are kept for requests up to 48 px (same as before, so legacy uninstallers
        // with only 16 px art do not look smaller); the 48/256 px lists are used only when more pixels are really needed
        // (high-DPI scaling, or an explicit 256 px request).
        var preferred = size switch
        {
            > 64 => ShilJumbo,
            > 48 => ShilExtraLarge,
            _ => ShilLarge,
        };

        foreach (var list in new[] { preferred, ShilExtraLarge, ShilLarge })
        {
            if (!TryGetImageList(list, out var imageList))
            {
                continue;
            }

            try
            {
                if (imageList!.GetIcon(index, IldTransparent, out handle) == 0 && handle != 0)
                {
                    return true;
                }
            }
            finally
            {
                Marshal.ReleaseComObject(imageList!);
            }
        }

        handle = nint.Zero;
        return false;
    }

    private static bool TryGetImageList(int list, out IImageList? imageList)
    {
        imageList = null;
        var iid = typeof(IImageList).GUID;
        return SHGetImageList(list, ref iid, out imageList) == 0 && imageList is not null;
    }

    private static byte[]? EncodeIconPng(nint handle, int size)
    {
        using var icon = System.Drawing.Icon.FromHandle(handle);
        using var bitmap = icon.ToBitmap();
        if (bitmap.Width == size && bitmap.Height == size)
        {
            using var direct = new MemoryStream();
            bitmap.Save(direct, System.Drawing.Imaging.ImageFormat.Png);
            return direct.ToArray();
        }

        using var resized = new System.Drawing.Bitmap(size, size);
        using (var graphics = System.Drawing.Graphics.FromImage(resized))
        {
            // 缩小用 Bilinear（图标场景足够且更便宜），放大才用 Bicubic。
            // Downscaling uses Bilinear (enough for icons and cheaper); only upscaling uses Bicubic.
            graphics.InterpolationMode = size > bitmap.Width
                ? System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic
                : System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            graphics.DrawImage(bitmap, 0, 0, size, size);
        }

        using var stream = new MemoryStream();
        resized.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        return stream.ToArray();
    }

    /// <summary>
    /// 在资源管理器中定位文件。
    /// Selects and reveals a file in File Explorer (explorer.exe /select).
    /// </summary>
    public static bool ShowInFolder(string path)
    {
        var result = ShellExecuteW(0, "open", "explorer.exe", $"/select,\"{path}\"", null, 1);
        return result != 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public nint Icon;
        public int IconIndex;
        public uint Attributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    /// <summary>
    /// <c>IImageList</c> 只声明到 <c>GetIcon</c> 为止；前置方法必须按原生 vtable 顺序保留。
    /// <c>IImageList</c> declares members up to <c>GetIcon</c>; the preceding methods must keep the native vtable order.
    /// </summary>
    [ComImport]
    [Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageList
    {
        [PreserveSig]
        int Add(nint hbmImage, nint hbmMask, out int index);

        [PreserveSig]
        int ReplaceIcon(int index, nint hicon, out int result);

        [PreserveSig]
        int SetOverlayImage(int imageIndex, int overlayIndex);

        [PreserveSig]
        int Replace(int index, nint hbmImage, nint hbmMask);

        [PreserveSig]
        int AddMasked(nint hbmImage, int crMask, out int index);

        [PreserveSig]
        int Draw(nint drawParams);

        [PreserveSig]
        int Remove(int index);

        [PreserveSig]
        int GetIcon(int index, uint flags, out nint icon);
    }

    [DllImport("user32.dll", EntryPoint = "RegisterHotKey", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKeyNative(nint hwnd, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", EntryPoint = "UnregisterHotKey", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKeyNative(nint hwnd, int id);

    [StructLayout(LayoutKind.Sequential)]
    private struct DropFiles
    {
        public uint pFiles;
        public int x;
        public int y;
        public int fNC;
        public int fWide;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(NativePoint point, int flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(nint monitor, ref NativeMonitorInfo info);

    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
    private static extern nint GetForegroundWindowNative();

    [DllImport("user32.dll", EntryPoint = "SetForegroundWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindowNative(nint hwnd);

    [DllImport("user32.dll", EntryPoint = "IsWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowNative(nint hwnd);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, nuint extraInfo);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetClipboardData(uint format);

    [DllImport("user32.dll", EntryPoint = "GetClipboardSequenceNumber")]
    private static extern uint GetClipboardSequenceNumberNative();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterClipboardFormat(string format);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetClipboardData(uint format, nint handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GlobalAlloc(uint flags, nuint bytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GlobalLock(nint handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(nint handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GlobalFree(nint handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nuint GlobalSize(nint handle);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint DragQueryFile(nint handle, uint index, StringBuilder? file, uint length);

    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfo(string path, uint attributes, ref ShFileInfo info, uint size, uint flags);

    [DllImport("shell32.dll", EntryPoint = "SHGetImageList")]
    private static extern int SHGetImageList(int imageList, ref Guid iid, out IImageList? imageListPointer);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint icon);

    /// <summary>
    /// 通过 <c>IShellItemImageFactory</c> 提取 <c>shell:AppsFolder\</c> 商店应用图标并编码为 PNG。
    /// Extracts a <c>shell:AppsFolder\</c> Store app icon via <c>IShellItemImageFactory</c> and encodes it as PNG.
    /// </summary>
    public static byte[]? ExtractShellItemIconPng(string parsingPath, int size)
    {
        if (size <= 0 || string.IsNullOrWhiteSpace(parsingPath))
        {
            return null;
        }

        IShellItemImageFactory? factory = null;
        var hBitmap = nint.Zero;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(parsingPath, 0, ref iid, out factory) != 0 || factory is null)
            {
                return null;
            }

            // SIIGBF_RESIZETOFIT | SIIGBF_BIGGERSIZEOK：取到带完整 Alpha 通道的高清方形应用图标。
            const int SiigbfResizeToFit = 0x00;
            const int SiigbfBiggerSizeOk = 0x01;
            if (factory.GetImage(new NativeSize { Width = size, Height = size }, SiigbfResizeToFit | SiigbfBiggerSizeOk, out hBitmap) != 0 ||
                hBitmap == 0)
            {
                return null;
            }

            return EncodeBitmapPng(hBitmap, size);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (hBitmap != 0)
            {
                DeleteObject(hBitmap);
            }

            if (factory is not null && Marshal.IsComObject(factory))
            {
                Marshal.ReleaseComObject(factory);
            }
        }
    }

    private static byte[]? EncodeBitmapPng(nint hBitmap, int targetSize)
    {
        if (GetObject(hBitmap, Marshal.SizeOf<NativeBitmap>(), out var nativeBitmap) == 0 ||
            nativeBitmap.Width <= 0 || nativeBitmap.Height <= 0)
        {
            return null;
        }

        var width = nativeBitmap.Width;
        var height = nativeBitmap.Height;
        var stride = width * 4;
        var pixels = new byte[stride * height];
        var header = new NativeBitmapInfoHeader
        {
            Size = (uint)Marshal.SizeOf<NativeBitmapInfoHeader>(),
            Width = width,
            Height = -height, // top-down DIB
            Planes = 1,
            BitCount = 32,
            Compression = 0, // BI_RGB
        };

        var hdc = GetDC(0);
        try
        {
            var scanLines = GetDIBits(hdc, hBitmap, 0, (uint)height, pixels, ref header, 0);
            if (scanLines == 0)
            {
                return null;
            }
        }
        finally
        {
            ReleaseDC(0, hdc);
        }

        var hasAlpha = false;
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0)
            {
                hasAlpha = true;
                break;
            }
        }

        var pixelFormat = hasAlpha
            ? System.Drawing.Imaging.PixelFormat.Format32bppArgb
            : System.Drawing.Imaging.PixelFormat.Format32bppRgb;
        using var bitmap = new System.Drawing.Bitmap(width, height, pixelFormat);
        var rect = new System.Drawing.Rectangle(0, 0, width, height);
        var data = bitmap.LockBits(rect, System.Drawing.Imaging.ImageLockMode.WriteOnly, pixelFormat);
        try
        {
            var rowBytes = width * 4;
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(pixels, y * stride, data.Scan0 + (y * data.Stride), rowBytes);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        if (width == targetSize && height == targetSize)
        {
            using var direct = new MemoryStream();
            bitmap.Save(direct, System.Drawing.Imaging.ImageFormat.Png);
            return direct.ToArray();
        }

        using var resized = new System.Drawing.Bitmap(targetSize, targetSize);
        using (var graphics = System.Drawing.Graphics.FromImage(resized))
        {
            graphics.InterpolationMode = targetSize > width
                ? System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic
                : System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            graphics.DrawImage(bitmap, 0, 0, targetSize, targetSize);
        }

        using var stream = new MemoryStream();
        resized.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        return stream.ToArray();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Width;
        public int Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeBitmap
    {
        public int Type;
        public int Width;
        public int Height;
        public int WidthBytes;
        public ushort Planes;
        public ushort BitsPixel;
        public nint Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeBitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, int flags, out nint phbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string pszPath, nint pbc, ref Guid riid, out IShellItemImageFactory? ppv);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint hObject);

    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
    private static extern int GetObject(nint hgdiobj, int cbBuffer, out NativeBitmap lpvObject);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(nint hdc, nint hbm, uint start, uint cLines, [Out] byte[] lpvBits, ref NativeBitmapInfoHeader lpbmi, uint usage);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hWnd, nint hDC);

    [DllImport("shell32.dll", EntryPoint = "ShellExecuteW", CharSet = CharSet.Unicode)]
    private static extern nint ShellExecuteW(nint hwnd, string? operation, string file, string? parameters, string? directory, int show);
}
