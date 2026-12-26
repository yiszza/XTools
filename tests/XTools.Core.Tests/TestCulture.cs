using System.Globalization;
using System.Runtime.CompilerServices;
using Echoes;

namespace XTools.Core.Tests;

/// <summary>
/// 固定测试线程的界面语言，确保断言的中文校验消息不受 CI 系统语言影响。
/// Pins the test UI culture so assertions on Chinese validation messages do not depend on the CI system language.
/// </summary>
internal static class TestCulture
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        var culture = CultureInfo.GetCultureInfo("zh-CN");
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
        TranslationProvider.SetCulture(culture);
    }
}
