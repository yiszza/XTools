using System.Globalization;
using Echoes;
using XTools.Core.Settings;

namespace XTools.Platform;

/// <summary>
/// 界面语言的运行时切换：把设置中的语言解析为区域，同步到 Echoes 并广播变化。
/// Runtime language switching: resolves the persisted language into a culture, hands it to Echoes,
/// and broadcasts the change so view models can refresh strings produced in code.
/// </summary>
public static class LocalizationHost
{
    private static CultureInfo _culture = CultureInfo.CurrentUICulture;

    /// <summary>
    /// 界面语言变化后触发；XAML 绑定的翻译由 Echoes 自动更新，代码里的文字需要监听此事件刷新。
    /// Raised after the UI language changes; XAML translations update through Echoes automatically,
    /// while strings produced in code need to listen and refresh.
    /// </summary>
    public static event EventHandler? CultureChanged;

    /// <summary>
    /// 按设置值切换界面语言；区域没有变化时不做任何事。
    /// Applies the persisted language; does nothing when the resolved culture is unchanged.
    /// </summary>
    /// <param name="language">
    /// 语言设置值（system / zh / en）。
    /// The persisted language value (system / zh / en).
    /// </param>
    /// <returns>
    /// 是否发生了切换。
    /// Whether the culture changed.
    /// </returns>
    public static bool Apply(string? language)
    {
        var culture = AppLanguages.Resolve(language);
        if (string.Equals(culture.Name, _culture.Name, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        _culture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
        TranslationProvider.SetCulture(culture);
        CultureChanged?.Invoke(null, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// 启动时强制同步一次区域，保证 Echoes 与系统 UI 语言一致。
    /// Forces one synchronization at startup so Echoes matches the OS UI language.
    /// </summary>
    /// <param name="language">
    /// 语言设置值。
    /// The persisted language value.
    /// </param>
    public static void Initialize(string? language)
    {
        var culture = AppLanguages.Resolve(language);
        _culture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
        TranslationProvider.SetCulture(culture);
    }
}
