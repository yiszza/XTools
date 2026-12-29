using Microsoft.Extensions.Logging.Abstractions;
using XTools.Core.Plugins;
using XTools.Platform;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class PluginDetailsPresentationTests
{
    [Fact]
    public void 详情模型暴露状态诊断与回滚信息()
    {
        var icons = new IconService(NullLogger<IconService>.Instance);
        var row = new PluginRowViewModel(new PluginInfo
        {
            Id = "demo", Name = "演示扩展", Version = "1.2.0", Author = "Tester",
            OriginalDescription = "用于详情展示", InstallDirectory = Path.GetTempPath(),
            Enabled = true, State = PluginState.Loaded, LoadDurationMs = 12.5,
            FailureCount = 0, PreviousVersion = "1.1.0",
        }, icons);

        Assert.Equal("v1.2.0", row.VersionText);
        Assert.True(row.IsEnabled);
        Assert.False(row.HasLoadError);
        Assert.True(row.CanRollback);
        Assert.NotEmpty(row.Diagnostics);
        Assert.Equal("demo", row.Info.Id);
    }
}
