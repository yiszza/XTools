using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Extensions.Logging;
using XTools.Contracts;
using XTools.Core;
using XTools.Core.Plugins;
using XTools.Core.Search;
using XTools.Core.Settings;
using XTools.Core.Store;
using XTools.Core.Usage;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Hosting;

/// <summary>
/// 组合根：注册服务、日志与视图模型。
/// Composition root: registers services, logging, and view models.
/// </summary>
public static class AppHost
{
    /// <summary>
    /// 创建宿主。
    /// Creates the host.
    /// </summary>
    /// <param name="paths">
    /// 数据目录。
    /// Data directory.
    /// </param>
    /// <returns>
    /// 已构建的宿主。
    /// The constructed host.
    /// </returns>
    public static IHost Create(AppPaths paths, IUiDispatcher? dispatcher = null)
    {
        return Host.CreateDefaultBuilder()
            .ConfigureLogging((_, logging) =>
            {
                var logger = new LoggerConfiguration()
                    .MinimumLevel.Debug()
                    .Enrich.FromLogContext()
                    .WriteTo.File(
                        Path.Combine(paths.LogsDirectory, "XTools-.log"),
                        rollingInterval: RollingInterval.Day,
                        retainedFileCountLimit: 7,
                        shared: true,
                        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
                    .CreateLogger();

                logging.ClearProviders();
                logging.AddSerilog(logger, dispose: true);
            })
            .ConfigureServices(services =>
            {
                services.AddSingleton(paths);
                services.AddSingleton(sp => new SettingsService(
                    paths.SettingsFile,
                    sp.GetRequiredService<ILogger<SettingsService>>()));
                services.AddSingleton(sp => new UsageTracker(
                    paths.UsageFile,
                    sp.GetRequiredService<ILogger<UsageTracker>>()));
                services.AddSingleton<SearchService>();
                services.AddSingleton<PluginManager>();
                services.AddSingleton<StoreService>();
                services.AddSingleton<IconService>();
                services.AddSingleton<ClipboardService>();
                services.AddSingleton<IPasteSource>(sp => sp.GetRequiredService<ClipboardService>());
                services.AddSingleton<ClipboardHistoryService>();
                services.AddSingleton<AppShortcutIndex>();
                services.AddSingleton<IUiDispatcher>(dispatcher ?? ImmediateUiDispatcher.Instance);
                services.AddSingleton<MemoryOptimizer>();
                services.AddSingleton(sp => new MainViewModel(
                    sp.GetRequiredService<PluginManager>(),
                    sp.GetRequiredService<SearchService>(),
                    sp.GetRequiredService<UsageTracker>(),
                    sp.GetRequiredService<IconService>(),
                    sp.GetRequiredService<SettingsService>(),
                    sp.GetRequiredService<AppShortcutIndex>(),
                    sp.GetRequiredService<IUiDispatcher>()));
                services.AddSingleton<MainWindow>();
            })
            .Build();
    }
}
