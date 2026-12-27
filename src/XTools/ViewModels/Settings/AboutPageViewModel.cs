using System.Runtime.InteropServices;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using XTools.Contracts;
using XTools.Core;
using XTools.Localization;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 关于页：版本、运行时、插件契约与诊断信息。
/// The about page: version, runtime, plugin contract, and diagnostics.
/// </summary>
public sealed partial class AboutPageViewModel : ObservableObject
{
    /// <summary>
    /// 创建关于页视图模型。
    /// Creates the view model for the about page.
    /// </summary>
    /// <param name="paths">
    /// 应用数据目录。
    /// The application data paths.
    /// </param>
    public AboutPageViewModel(AppPaths paths) : this(paths, AppUpdates.Create())
    {
    }

    internal AboutPageViewModel(AppPaths paths, IAppUpdates? updates)
    {
        _updates = updates;
        _target = updates?.PendingRelease;
        _state = _target is null ? UpdateState.Idle : UpdateState.Ready;
        DataDirectory = paths.Root;
        Version = AppInfo.VersionString;
        Runtime = RuntimeInformation.FrameworkDescription;
        AvaloniaVersion = typeof(Application).Assembly.GetName().Version?.ToString(3) ?? "12";
        ContractVersionText = ContractVersion.Current;
        OperatingSystem = RuntimeInformation.OSDescription;
    }

    /// <summary>
    /// XTools 版本。
    /// The XTools version.
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// 带前缀的版本文字。
    /// Version text with the v prefix.
    /// </summary>
    public string VersionText => "v" + Version;

    /// <summary>
    /// 带前缀的 Avalonia 版本。
    /// Avalonia version with a prefix.
    /// </summary>
    public string AvaloniaVersionText => "Avalonia " + AvaloniaVersion;

    /// <summary>
    /// .NET 运行时描述。
    /// The .NET runtime description.
    /// </summary>
    public string Runtime { get; }

    /// <summary>
    /// Avalonia 版本。
    /// The Avalonia version.
    /// </summary>
    public string AvaloniaVersion { get; }

    /// <summary>
    /// 插件契约版本。
    /// The plugin contract version.
    /// </summary>
    public string ContractVersionText { get; }

    /// <summary>
    /// 操作系统描述。
    /// The operating system description.
    /// </summary>
    public string OperatingSystem { get; }

    /// <summary>
    /// 数据目录。
    /// The data directory.
    /// </summary>
    public string DataDirectory { get; }

    /// <summary>
    /// 可复制的诊断文本。
    /// Diagnostic text that can be copied.
    /// </summary>
    public string Diagnostics => string.Join(
        Environment.NewLine,
        $"XTools {Version}",
        string.Format(Strings.about_runtime_text.CurrentValue, Runtime),
        $"Avalonia {AvaloniaVersion}",
        string.Format(Strings.about_contract_text.CurrentValue, ContractVersionText),
        string.Format(Strings.about_os_text.CurrentValue, OperatingSystem),
        string.Format(Strings.about_data_text.CurrentValue, DataDirectory));

    /// <summary>
    /// 语言切换后刷新诊断文本。
    /// Refreshes the diagnostics text after a language switch.
    /// </summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Diagnostics));
        NotifyUpdateState();
    }
}
