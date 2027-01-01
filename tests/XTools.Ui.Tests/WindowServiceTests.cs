using XTools.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Platform;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

/// <summary>主窗口显示与隐藏的状态一致性测试。</summary>
public sealed class WindowServiceTests
{
    [Theory]
    [InlineData("https://example.org/path?q=a%20b", true)]
    [InlineData("HTTP://example.org/", true)]
    [InlineData("https://", false)]
    [InlineData("file:///C:/example.txt", false)]
    [InlineData("mailto:user@example.org", false)]
    [InlineData("relative/path", false)]
    public void OpenUrlAcceptsOnlyWebAddresses(string url, bool valid) =>
        Assert.Equal(valid, WindowService.IsWebUrl(url));

    [Theory]
    [InlineData("ms-msdt:/id PCWDiagnostic")]
    [InlineData("https://example.org")]
    [InlineData("file:///C:/Windows/notepad.exe")]
    [InlineData("relative/path.txt")]
    [InlineData("")]
    public void OpenPathRejectsUriSchemesAndRelativePaths(string target) =>
        Assert.False(WindowService.TryResolveLocalPath(target, out _));

    [Fact]
    public void OpenPathAcceptsExistingLocalFileAndDirectory()
    {
        var dir = Path.GetTempPath();
        Assert.True(WindowService.TryResolveLocalPath(dir, out var resolvedDir));
        Assert.Equal(Path.GetFullPath(dir), resolvedDir);

        var file = Path.Combine(dir, $"xtools-openpath-{Guid.NewGuid():N}.tmp");
        File.WriteAllText(file, "ok");
        try
        {
            Assert.True(WindowService.TryResolveLocalPath(file, out var resolvedFile));
            Assert.Equal(Path.GetFullPath(file), resolvedFile);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void RegisteredClipboardImagesAreDetectedEvenWithoutDib()
    {
        var formats = new HashSet<uint>();
        Assert.False(Win32.HasClipboardImage(id => { formats.Add(id); return false; }));
        var registered = formats.Where(id => id >= 0xc000).ToArray();
        Assert.Equal(5, registered.Length);
        foreach (var id in registered)
            Assert.True(Win32.HasClipboardImage(available => available == id));
    }

    [Fact]
    public void PasteRequiresTheSameForegroundWindowAndClipboardRevision()
    {
        Assert.True(WindowService.CanPaste(10, 10, 12, 12));
        Assert.False(WindowService.CanPaste(10, 11, 12, 12));
        Assert.False(WindowService.CanPaste(10, 10, 12, 13));
        Assert.False(WindowService.CanPaste(0, 0, 12, 12));
        Assert.False(WindowService.CanPaste(10, 10, 0, 0));
    }

    [Fact]
    public async Task 静态收尾分发只对Hide执行隐藏且保留非法Url与KeepOpen输入()
    {
        var hidden = 0;
        var toasts = new List<ToastMessage>();
        var log = NullLogger.Instance;

        await WindowService.DispatchAsync(new CommandAction.KeepOpen("ok"), () => hidden++, toasts.Add, 0, () => false, log);
        Assert.Equal(0, hidden);
        Assert.Equal("ok", Assert.Single(toasts).Text);
        Assert.Equal(ToastSeverity.Info, toasts[0].Severity);

        await WindowService.DispatchAsync(new CommandAction.OpenUrl("javascript:alert(1)"), () => hidden++, toasts.Add, 0, () => false, log);
        Assert.Equal(0, hidden);
        Assert.Equal(Strings.toast_invalid_web_url.CurrentValue, toasts[^1].Text);
        Assert.Equal(ToastSeverity.Warning, toasts[^1].Severity);

        await WindowService.DispatchAsync(new CommandAction.Hide(), () => hidden++, toasts.Add, 0, () => false, log);
        Assert.Equal(1, hidden);
    }

    [Theory]
    [InlineData(0, 0, 1920, 1080, false, 760, 184)]
    [InlineData(float.NaN, float.PositiveInfinity, 1920, 1080, true, 760, 184)]
    [InlineData(939.2f, 259.1f, 1920, 1080, false, 940, 260)]
    [InlineData(2000, 3000, 1920, 1440, false, 1100, 624)]
    [InlineData(2000, 3000, 1920, 1440, true, 1100, 1024)]
    [InlineData(940, 690, 1920, 1080, true, 940, 690)]
    [InlineData(940, 690, 900, 600, true, 820, 544)]
    [InlineData(940, 690, 800, 600, false, 760, 600)]
    [InlineData(940, 690, 640, 160, true, 640, 160)]
    public void LauncherFitsMeasuredContentWithinWindowAndScreenLimits(
        float width, float height, float screenWidth, float screenHeight, bool plugin, float expectedWidth, float expectedHeight)
    {
        var size = WindowService.FitLauncher(new(width, height), new(screenWidth, screenHeight), plugin);
        Assert.Equal(new AwAUI.Size(expectedWidth, expectedHeight), size);
    }
}
