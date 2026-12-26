using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Platform;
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

    [AvaloniaFact]
    public void 直接显示的窗口仍可通过服务隐藏()
    {
        var window = new Window { Width = 320, Height = 200 };
        using var memory = new MemoryOptimizer();
        using var service = new WindowService(window, NullLogger<WindowService>.Instance, memory);

        // 模拟 Avalonia 在启动时绕过 WindowService 直接显示 MainWindow。
        // Simulate Avalonia showing MainWindow directly during startup, bypassing WindowService.
        window.Show();
        Assert.True(window.IsVisible);

        service.Hide();
        Assert.False(window.IsVisible);
        Assert.False(service.IsVisible);
    }

    [AvaloniaFact]
    public void 布局尺寸被限制并可恢复默认宽度()
    {
        var window = new Window { Width = 320, Height = 200 };
        using var memory = new MemoryOptimizer();
        using var service = new WindowService(window, NullLogger<WindowService>.Instance, memory);
        window.Show();

        Assert.Equal(WindowService.WindowWidth, service.ClampLayoutWidth(200));
        Assert.InRange(service.ClampLayoutWidth(5000), WindowService.WindowWidth, WindowService.MaxLayoutWidth);

        service.SetLayoutSize(5000, 5000, animate: false);
        Assert.InRange(window.Width, WindowService.WindowWidth, WindowService.MaxLayoutWidth);
        Assert.True(window.Height > WindowService.SearchBarHeight);

        service.SetContentHeight(200, animate: false);
        Assert.Equal(WindowService.WindowWidth, window.Width);
    }

    [AvaloniaFact]
    public async Task OnlyHidingCommandsClearSearchAndChips()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var window = new Window { Width = 760, Height = 200 };
        using var memory = new MemoryOptimizer();
        using var service = new WindowService(window, NullLogger<WindowService>.Instance, memory);
        window.Show();
        try
        {
            await vm.AddPastedInputAsync(LauncherInput.FromText("first\nsecond"));
            vm.QueryText = "filter";
            await service.ApplyActionAsync(new CommandAction.KeepOpen(null), vm.ClearAll);
            await service.ApplyActionAsync(new CommandAction.OpenUrl("invalid"), vm.ClearAll);
            Assert.True(window.IsVisible);
            Assert.Equal("filter", vm.QueryText);
            Assert.Single(vm.InputChips);

            await service.ApplyActionAsync(new CommandAction.Hide(), vm.ClearAll);
            Assert.False(window.IsVisible);
            Assert.Empty(vm.QueryText);
            Assert.Empty(vm.SearchChips);
            Assert.True(vm.IsHomeVisible);

            window.Show();
            vm.QueryText = "manual";
            service.Hide();
            Assert.Equal("manual", vm.QueryText);
            await service.ApplyActionAsync(new CommandAction.Hide(), vm.ClearAll);
            Assert.Empty(vm.QueryText);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ImmediateResizeSupersedesRunningAnimation()
    {
        var window = new Window { Width = 640, Height = 200 };
        using var memory = new MemoryOptimizer();
        using var service = new WindowService(window, NullLogger<WindowService>.Instance, memory);
        window.Show();
        try
        {
            service.SetLayoutSize(640, 400, animate: true);
            service.SetContentHeight(120, animate: false);
            var height = window.Height;
            await Task.Delay(240);
            Assert.Equal(height, window.Height);
        }
        finally
        {
            window.Close();
        }
    }
}
