// Built with the Windows .NET Framework C# compiler. Keep this file compatible with C# 5.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Linq;

internal static class Setup
{
    private const string PackageId = "XTools.Desktop";
    private static readonly Version Version = Assembly.GetExecutingAssembly().GetName().Version;
    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "XTools");

    private static string Text(string english, string chinese)
    {
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? chinese : english;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        bool silent = args.Length == 1 && (args[0] == "--silent" || args[0] == "-s");
        if (args.Length != 0 && !silent)
            return 2;

        try
        {
            bool created;
            using (var gate = new Mutex(true, @"Local\XTools.Desktop.Setup", out created))
            {
                if (!created)
                    throw new IOException(Text("Setup is already running.", "安装程序已在运行。"));
                return Install(silent);
            }
        }
        catch (Exception e)
        {
            if (!silent)
                MessageBox.Show(e.Message, "XTools", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static int Install(bool silent)
    {
        bool legacy;
        var installed = Inspect(out legacy);
        string backup = legacy ? Root + ".backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") : null;
        if (installed != null)
        {
            bool downgrade = installed > Version;
            if (downgrade && silent)
                return 3;

            if (!silent && (legacy || downgrade))
            {
                string message = downgrade
                    ? Text("Downgrade XTools from {0} to {1}? Some extensions may stop working.",
                           "确定将 XTools 从 {0} 降级到 {1} 吗？部分插件可能无法使用。")
                    : Text("Migrate XTools {0} to the new installer ({1})?", "将 XTools {0} 迁移至新版安装程序（{1}）吗？");
                message = String.Format(message, installed.ToString(3), Version.ToString(3));
                if (legacy)
                    message += Text("\n\nThe old installation will be backed up to:\n", "\n\n原程序目录将备份到：\n") + backup;
                if (MessageBox.Show(message, "XTools", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return 4;
            }
        }

        string payload = Path.Combine(Path.GetTempPath(), "XTools-" + Guid.NewGuid().ToString("N") + "-Setup.exe");
        try
        {
            using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("Setup.exe"))
            using (var output = new FileStream(payload, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                source.CopyTo(output);

            bool stillLegacy;
            if (Inspect(out stillLegacy) != installed || stillLegacy != legacy)
                throw new IOException(Text("The installation changed. Please retry.", "安装目录已发生变化，请重试。"));

            if (legacy)
                Directory.Move(Root, backup);

            try
            {
                // Only the wrapper selects the destination. Never forward arbitrary command-line options.
                var start = new ProcessStartInfo(payload, "--installto \"" + Root + "\"" + (silent ? " --silent" : ""))
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(payload)
                };
                using (var child = Process.Start(start))
                {
                    child.WaitForExit();
                    if (child.ExitCode != 0)
                        throw new IOException(Text("Installation failed. Error ", "安装失败，错误码 ") + child.ExitCode);
                }

                // Velopack can also return zero when the user cancels its repair dialog.
                if (!IsManaged() || ReadVersion(Path.Combine(Root, "current", "XTools.exe")) != Version)
                {
                    if (legacy)
                        throw new IOException(Text("The new installation is incomplete.", "新版安装未完成。"));
                    return 4;
                }
            }
            catch
            {
                if (legacy)
                    Restore(backup);
                throw;
            }

            return 0;
        }
        finally
        {
            try { File.Delete(payload); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void Restore(string backup)
    {
        // Keep a partial installation for diagnosis. Never recursively delete an existing directory.
        if (Directory.Exists(Root))
            Directory.Move(Root, Root + ".failed-" + Guid.NewGuid().ToString("N"));
        Directory.Move(backup, Root);
    }

    private static bool IsManaged()
    {
        var manifest = Path.Combine(Root, "current", "sq.version");
        if (!File.Exists(manifest) || !File.Exists(Path.Combine(Root, "Update.exe")) ||
            !File.Exists(Path.Combine(Root, "XTools.exe")))
            return false;

        var package = XDocument.Load(manifest).Root;
        var ns = package.Name.Namespace;
        var metadata = package.Element(ns + "metadata");
        return metadata != null && (string)metadata.Element(ns + "id") == PackageId;
    }

    private static Version ReadVersion(string exe)
    {
        var info = FileVersionInfo.GetVersionInfo(exe);
        if (info.ProductName != "XTools" || info.OriginalFilename != "XTools.dll")
            throw UnknownDirectory();
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
    }

    private static IOException UnknownDirectory()
    {
        return new IOException(Text("Cannot safely replace this directory:\n", "无法安全覆盖此目录：\n") + Root);
    }

    private static Version Inspect(out bool legacy)
    {
        legacy = false;
        var data = Environment.GetEnvironmentVariable("XTOOLS_DATA_DIR");
        if (!String.IsNullOrWhiteSpace(data) && (Path.GetFullPath(data).TrimEnd('\\') + "\\")
            .StartsWith(Root + "\\", StringComparison.OrdinalIgnoreCase))
            throw UnknownDirectory();

        if (!Directory.Exists(Root))
            return null;
        if ((File.GetAttributes(Root) & FileAttributes.ReparsePoint) != 0)
            throw UnknownDirectory();
        if (!Directory.EnumerateFileSystemEntries(Root).Any())
            return null;

        legacy = !IsManaged();
        if (legacy && (Directory.Exists(Path.Combine(Root, "current")) || File.Exists(Path.Combine(Root, "Update.exe"))))
            throw UnknownDirectory();
        string dir = legacy ? Root : Path.Combine(Root, "current");
        string exe = Path.Combine(dir, "XTools.exe");
        if (!File.Exists(exe) || !File.Exists(Path.Combine(dir, "XTools.dll")) ||
            !File.Exists(Path.Combine(dir, "XTools.runtimeconfig.json")))
            throw UnknownDirectory();

        var version = ReadVersion(exe);
        try
        {
            // A mapped executable cannot be opened for writing. Other copies of XTools may keep running.
            using (File.Open(exe, FileMode.Open, FileAccess.Write, FileShare.Read)) { }
        }
        catch (IOException)
        {
            throw new IOException(Text("Exit XTools from the system tray and retry.", "请先从系统托盘退出 XTools 后重试。"));
        }
        return version;
    }
}
