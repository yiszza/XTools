using System.Runtime.InteropServices;
using System.Text;

namespace XTools.Platform;

/// <summary>
/// 解析 Windows 快捷方式（.lnk）的目标与图标位置，用于提取真实应用图标。
/// Parses the target and icon location of a Windows shortcut (.lnk) to extract the real application icon.
/// </summary>
internal static class ShellShortcut
{
    private static readonly Guid ShellLinkClassId = new("00021401-0000-0000-C000-000000000046");

    private const uint SlrNoUi = 0x00000001;
    private const uint SlrNoUiForce = 0x00000800;

    /// <summary>
    /// 解析结果。
    /// The parse result.
    /// </summary>
    /// <param name="TargetPath">
    /// 快捷方式指向的可执行文件。
    /// The executable the shortcut points to.
    /// </param>
    /// <param name="IconPath">
    /// 快捷方式指定的图标位置，可能带索引后缀。
    /// The icon location specified by the shortcut, possibly with an index suffix.
    /// </param>
    internal sealed record Info(string TargetPath, string IconPath);

    /// <summary>
    /// 解析快捷方式；失败或目标路径为空时返回 <see langword="null"/>。
    /// Resolves a shortcut; returns <see langword="null"/> on failure or when the target path is empty.
    /// </summary>
    /// <param name="shortcutPath">
    /// 快捷方式路径。
    /// The shortcut path.
    /// </param>
    /// <returns>
    /// 解析结果。
    /// The parse result.
    /// </returns>
    internal static Info? Resolve(string shortcutPath)
    {
        object? instance = null;
        try
        {
            var type = Type.GetTypeFromCLSID(ShellLinkClassId);
            if (type is null)
            {
                return null;
            }

            instance = Activator.CreateInstance(type);
            if (instance is not IShellLinkW link || instance is not IPersistFile persist)
            {
                return null;
            }

            persist.Load(shortcutPath, 0);
            link.Resolve(IntPtr.Zero, SlrNoUi | SlrNoUiForce);

            var target = new StringBuilder(1024);
            link.GetPath(target, target.Capacity, IntPtr.Zero, 0);
            var targetPath = target.ToString();
            if (string.IsNullOrWhiteSpace(targetPath))
            {
                return null;
            }

            var icon = new StringBuilder(1024);
            link.GetIconLocation(icon, icon.Capacity, out _);
            return new Info(targetPath, icon.ToString());
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (instance is not null && Marshal.IsComObject(instance))
            {
                Marshal.ReleaseComObject(instance);
            }
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    [ClassInterface(ClassInterfaceType.None)]
    private class ShellLink
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);

        void GetIDList(out IntPtr ppidl);

        void SetIDList(IntPtr pidl);

        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);

        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);

        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);

        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);

        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);

        void GetHotkey(out short pwHotkey);

        void SetHotkey(short pwHotkey);

        void GetShowCmd(out int piShowCmd);

        void SetShowCmd(int piShowCmd);

        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);

        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);

        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);

        void Resolve(IntPtr hwnd, uint fFlags);

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);

        [PreserveSig]
        int IsDirty();

        void Load([MarshalAs(UnmanagedType.LPWStr)] string fileName, uint mode);

        void Save([MarshalAs(UnmanagedType.LPWStr)] string? fileName, [MarshalAs(UnmanagedType.Bool)] bool remember);

        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string fileName);

        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string fileName);
    }
}
