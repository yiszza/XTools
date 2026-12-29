using System.Diagnostics;
using Velopack;
using XTools.Platform;

namespace XTools;

/// <summary>进程入口。</summary>
internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build()
            .SetAutoApplyOnStartup(false)
            .OnBeforeUninstallFastCallback(_ => StartupRegistration.RemoveForThisInstall())
            .Run();

        InstallGlobalExceptionHandlers();
        try
        {
            Environment.ExitCode = Desktop.LauncherApplication.Run(args);
        }
        catch (Exception ex)
        {
            LogCrash("启动/主循环异常", ex);
            throw;
        }
    }

    private static void InstallGlobalExceptionHandlers()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash("未处理异常", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { LogCrash("未观察的任务异常", e.Exception); e.SetObserved(); };
    }

    private static void LogCrash(string message, Exception? exception)
    {
        try { Serilog.Log.Fatal(exception, "{Message}", message); } catch { }
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XTools", "logs");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "crash.log"), $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{message}] {exception}{Environment.NewLine}");
        }
        catch (Exception ex) { Debug.WriteLine(ex); }
    }
}
