using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using XTools.Core.Settings;
using XTools.Views.Settings;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class SetupWindowTests
{
    [AvaloniaTheory]
    [InlineData(PhysicalKey.Enter, true)]
    [InlineData(PhysicalKey.Escape, false)]
    public async Task WelcomeKeepsNumpadKeyAndOpensLauncherOnlyOnRequest(PhysicalKey key, bool expected)
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var opened = false;
        var window = new WelcomeWindow(settings, "Ctrl+Alt+Shift+Win+Num+", null, () => opened = true);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Num+");
            window.KeyPressQwerty(key, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.False(window.IsVisible);
            Assert.True(settings.Snapshot().WelcomeShown);
            Assert.Equal(expected, opened);
        }
        finally
        {
            if (window.IsVisible) window.Close();
        }
    }
}
