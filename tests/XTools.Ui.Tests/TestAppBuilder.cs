using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using FluentAvalonia.Styling;
using XTools;
using XTools.Ui.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace XTools.Ui.Tests;

/// <summary>无头测试应用：只加载应用主题与字体回退，不启动宿主/托盘/热键。</summary>
public sealed class TestApp : Application
{
    /// <inheritdoc />
    public override void Initialize()
    {
        Styles.Add(new FluentAvaloniaTheme { PreferSystemTheme = false });
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
    }
}

/// <summary>无头测试的 Avalonia 构建入口。</summary>
public static class TestAppBuilder
{
    /// <summary>构建无头 Avalonia 应用。</summary>
    /// <returns>应用构建器。</returns>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false,
                ShouldRenderOnUIThread = true,
                FrameBufferFormat = Avalonia.Platform.PixelFormat.Rgba8888,
            })
            .UseSkia()
            .With(new FontManagerOptions
            {
                DefaultFamilyName = "Segoe UI",
                FontFallbacks =
                [
                    new FontFallback { FontFamily = new FontFamily("Microsoft YaHei UI") },
                    new FontFallback { FontFamily = new FontFamily("Microsoft YaHei") },
                    new FontFallback { FontFamily = new FontFamily("Segoe UI Emoji") },
                ],
            });
}
