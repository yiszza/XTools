using System.Diagnostics;
using System.Runtime.InteropServices;

namespace XTools.Core.Apps;

/// <summary>
/// 通过 <c>shell:AppsFolder</c> 枚举到的一个应用入口（含 UWP / MSIX 商店应用与桌面应用）。
/// An app entry enumerated from <c>shell:AppsFolder</c>, covering Store (UWP / MSIX) and desktop apps.
/// </summary>
/// <param name="Name">
/// 显示名称。
/// Display name.
/// </param>
/// <param name="ParsingName">
/// 应用解析名称（UWP/MSIX 应用为 AppUserModelID）。
/// Shell parsing name (AppUserModelID for UWP/MSIX apps).
/// </param>
/// <param name="LaunchPath">
/// 可用于启动与图标提取的 <c>shell:AppsFolder\&lt;ParsingName&gt;</c> 路径。
/// The <c>shell:AppsFolder\&lt;ParsingName&gt;</c> path used for launching and icon extraction.
/// </param>
public sealed record AppsFolderEntry(string Name, string ParsingName, string LaunchPath);

/// <summary>
/// 枚举并启动 <c>shell:AppsFolder</c> 中的应用（主要补充开始菜单/桌面快捷方式之外的 UWP / MSIX 商店应用）。
/// Enumerates and launches apps from <c>shell:AppsFolder</c>, primarily complementing Start menu and desktop shortcuts
/// with UWP / MSIX Store apps.
/// </summary>
public static class AppsFolder
{
    /// <summary>
    /// <c>shell:AppsFolder\</c> 启动与图标路径前缀。
    /// Prefix for <c>shell:AppsFolder\</c> launch and icon paths.
    /// </summary>
    public const string LaunchPrefix = @"shell:AppsFolder\";

    private static readonly Guid FolderIdAppsFolder = new("1e87508d-89c2-42f0-8a7e-645a0f50ca58");
    private static readonly Guid BhidEnumItems = new("94f60519-2850-4924-aa5a-d15e84868039");
    private const uint SigdnNormalDisplay = 0x00000000;
    private const uint SigdnParsingName = 0x80018001;
    private const int SOk = 0;

    /// <summary>
    /// 判断路径是否为 <c>shell:AppsFolder\</c> 应用路径。
    /// Checks whether a path is a <c>shell:AppsFolder\</c> app path.
    /// </summary>
    public static bool IsLaunchPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) &&
        path.StartsWith(LaunchPrefix, StringComparison.OrdinalIgnoreCase) &&
        path.Length > LaunchPrefix.Length;

    /// <summary>
    /// 通过 <c>explorer.exe</c> 启动 <c>shell:AppsFolder\</c> 应用。
    /// Launches a <c>shell:AppsFolder\</c> app via <c>explorer.exe</c>.
    /// </summary>
    public static void Launch(string launchPath)
    {
        if (!IsLaunchPath(launchPath))
        {
            throw new ArgumentException("Invalid AppsFolder launch path.", nameof(launchPath));
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "explorer.exe",
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add(launchPath);
        Process.Start(startInfo);
    }

    /// <summary>
    /// 枚举当前系统 <c>shell:AppsFolder</c> 中的所有应用入口。
    /// 在非 Windows 平台或 COM 枚举失败时返回空列表。
    /// Enumerates all app entries in <c>shell:AppsFolder</c>.
    /// Returns an empty list on non-Windows platforms or if COM enumeration fails.
    /// </summary>
    public static IReadOnlyList<AppsFolderEntry> Enumerate()
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }

        var folderId = FolderIdAppsFolder;
        var shellItemIid = typeof(IShellItem).GUID;
        if (SHGetKnownFolderItem(ref folderId, 0, IntPtr.Zero, ref shellItemIid, out var folder) != SOk ||
            folder is null)
        {
            return [];
        }

        IEnumShellItems? enumerator = null;
        try
        {
            var bhid = BhidEnumItems;
            var enumIid = typeof(IEnumShellItems).GUID;
            if (folder.BindToHandler(IntPtr.Zero, ref bhid, ref enumIid, out var enumObj) != SOk ||
                enumObj is not IEnumShellItems typedEnum)
            {
                return [];
            }

            enumerator = typedEnum;
            var results = new List<AppsFolderEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            while (enumerator.Next(1, out var item, out var fetched) == SOk && fetched == 1 && item is not null)
            {
                try
                {
                    var name = GetDisplayName(item, SigdnNormalDisplay)?.Trim();
                    var parsingName = GetDisplayName(item, SigdnParsingName)?.Trim();
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(parsingName))
                    {
                        continue;
                    }

                    if (!seen.Add(parsingName))
                    {
                        continue;
                    }

                    results.Add(new AppsFolderEntry(name, parsingName, LaunchPrefix + parsingName));
                }
                finally
                {
                    if (Marshal.IsComObject(item))
                    {
                        Marshal.ReleaseComObject(item);
                    }
                }
            }

            return results;
        }
        catch (Exception)
        {
            return [];
        }
        finally
        {
            if (enumerator is not null && Marshal.IsComObject(enumerator))
            {
                Marshal.ReleaseComObject(enumerator);
            }

            if (Marshal.IsComObject(folder))
            {
                Marshal.ReleaseComObject(folder);
            }
        }
    }

    private static string? GetDisplayName(IShellItem item, uint sigdn)
    {
        if (item.GetDisplayName(sigdn, out var ptr) != SOk || ptr == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(ptr);
        }
        finally
        {
            Marshal.FreeCoTaskMem(ptr);
        }
    }

    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHGetKnownFolderItem(
        ref Guid rfid,
        uint flags,
        IntPtr hToken,
        ref Guid riid,
        out IShellItem? ppv);

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    private interface IShellItem
    {
        [PreserveSig]
        int BindToHandler(
            IntPtr pbc,
            ref Guid bhid,
            ref Guid riid,
            [MarshalAs(UnmanagedType.IUnknown)] out object? ppv);

        [PreserveSig]
        int GetParent(out IShellItem? ppsi);

        [PreserveSig]
        int GetDisplayName(uint sigdnName, out IntPtr ppszName);

        [PreserveSig]
        int GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);

        [PreserveSig]
        int Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("70629033-e363-4a28-a567-0db78006e6d7")]
    private interface IEnumShellItems
    {
        [PreserveSig]
        int Next(uint celt, out IShellItem? rgelt, out uint pceltFetched);

        [PreserveSig]
        int Skip(uint celt);

        [PreserveSig]
        int Reset();

        [PreserveSig]
        int Clone(out IEnumShellItems? ppenum);
    }
}
