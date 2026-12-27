using System.Diagnostics;
using Avalonia;
using Avalonia.Media;
using Velopack;
using XTools.Platform;

namespace XTools;

/// <summary>
/// 进程入口。
/// Process entry point.
/// </summary>
internal static class Program
{
    /// <summary>
    /// 启动 Avalonia 应用。
    /// Starts the Avalonia application.
    /// </summary>
    /// <param name="args">
    /// 命令行参数。
    /// Command-line arguments.
    /// </param>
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
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            LogCrash("启动/主循环异常", ex);
            throw;
        }
    }

    /// <summary>
    /// 构建 Avalonia 应用。
    /// Builds the Avalonia application.
    /// </summary>
    /// <returns>
    /// 应用构建器。
    /// The application builder.
    /// </returns>
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder
            .Configure<App>()
            .UsePlatformDetect()
            .With(
                new FontManagerOptions
                {
                    DefaultFamilyName = "Microsoft YaHei UI",
                    FontFallbacks =
                    [
                        new FontFallback { FontFamily = new FontFamily("Microsoft YaHei") },
                    ],
                }
            );

        var renderer = Environment.GetEnvironmentVariable("XTOOLS_RENDER");
        if (string.IsNullOrWhiteSpace(renderer) || renderer.Equals("software", StringComparison.OrdinalIgnoreCase))
        {
            // 默认避免常驻 GPU 上下文。XTOOLS_RENDER=auto 恢复 Avalonia 的自动选择。
            // Avoid a resident GPU context by default. XTOOLS_RENDER=auto restores Avalonia's selection.
            builder = builder.With(
                new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] }
            );
        }

        return builder.LogToTrace();
    }

    private static void InstallGlobalExceptionHandlers()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            LogCrash("未处理异常", e.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            LogCrash("未观察的任务异常", e.Exception);
            e.SetObserved();
        };
    }

    /// <summary>
    /// 在日志系统初始化之前也能留下崩溃现场：优先写 Serilog，失败则直接追加到
    /// <c>%LocalAppData%\XTools\logs\crash.log</c>。
    /// Leaves a crash trace even before the logging system is initialized: it writes through Serilog first
    /// and falls back to appending to <c>%LocalAppData%\XTools\logs\crash.log</c> on failure.
    /// </summary>
    private static void LogCrash(string message, Exception? exception)
    {
        try
        {
            Serilog.Log.Fatal(exception, "{Message}", message);
        }
        catch (Exception)
        {
            // 日志未初始化时忽略。
            // Ignored when logging is not initialized.
        }

        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "XTools",
                "logs"
            );
            Directory.CreateDirectory(directory);
            var line =
                $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{message}] {exception}{Environment.NewLine}";
            File.AppendAllText(Path.Combine(directory, "crash.log"), line);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }

        Debug.WriteLine(message + " " + exception);
    }
}
