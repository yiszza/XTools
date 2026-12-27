using System.Security.Cryptography;
using System.Text;
using XTools.Contracts;

namespace XTools.Core;

/// <summary>
/// 宿主版本信息。
/// Host version information.
/// </summary>
public static class AppInfo
{
    /// <summary>
    /// 宿主版本字符串。
    /// The host version string.
    /// </summary>
    public static string VersionString => HostVersion.ToString(3);

    /// <summary>
    /// 宿主版本。
    /// The host version.
    /// </summary>
    public static Version HostVersion { get; } = new(typeof(AppInfo).Assembly.GetName().Version!.ToString(3));

    /// <summary>
    /// 宿主版本的语义化表示。
    /// The semantic version representation of the host version.
    /// </summary>
    public static SemVer HostSemVer { get; } = SemVer.TryParse(VersionString, out var version) ? version : default;

    /// <summary>
    /// 宿主显示名称。
    /// The host display name.
    /// </summary>
    public const string DisplayName = "XTools";

    /// <summary>
    /// 单实例互斥体名称。按可执行文件路径区分，开发版与发布版可以同时运行。
    /// The single-instance mutex name. It is derived from the executable path, so development and release builds can run side by side.
    /// </summary>
    public static string InstanceMutexName { get; } = BuildInstanceName("SingleInstance");

    /// <summary>
    /// 唤醒已有实例的事件名称。
    /// The event name used to wake an existing instance.
    /// </summary>
    public static string ShowEventName { get; } = BuildInstanceName("ShowWindow");

    private static string BuildInstanceName(string suffix)
    {
        var path = Environment.ProcessPath ?? AppContext.BaseDirectory;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant()));
        return string.Concat(@"Local\XTools.", suffix, ".", Convert.ToHexString(hash.AsSpan(0, 8)));
    }
}
