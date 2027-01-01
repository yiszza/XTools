using AwAUI.Imaging;
using XTools.Contracts;

namespace XTools.Platform;

internal static class SearchImages
{
    public static bool IsCandidate(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".png" or ".jpg" or ".jpeg" or ".jfif" or ".bmp" or ".gif" or ".webp" or ".ico"
        or ".avif" or ".heic" or ".heif" or ".tif" or ".tiff" or ".wbmp";

    public static ImageItem? ReadImage(string path)
    {
        try
        {
            var fullPath = Path.GetFullPath(path);
            if (fullPath.StartsWith(@"\\", StringComparison.Ordinal) || !File.Exists(fullPath))
            {
                return null;
            }

            using var stream = File.OpenRead(fullPath);
            var header = new byte[32];
            var read = stream.Read(header, 0, header.Length);
            return ImageDecoder.DetectFormat(header.AsSpan(0, read)) == ImageFormat.Unknown ? null : new ImageItem(fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
