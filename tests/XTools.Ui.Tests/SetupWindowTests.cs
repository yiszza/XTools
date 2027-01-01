using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Core.Store;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class SetupWindowTests
{
    [Fact]
    public void 版本列表兼容性同时检查宿主版本与契约主版本()
    {
        var ok = new StoreVersion { Id = "p", Name = "P", Version = "2.0.0", FilesSha256 = new string('a', 64), ContractVersion = ContractVersion.Current };
        var wrongContract = ok with { ContractVersion = "1.0.1" };
        var tooNewHost = ok with { MinHostVersion = "99.0.0" };
        Assert.True(ok.Compatible);
        Assert.False(wrongContract.Compatible);
        Assert.False(tooNewHost.Compatible);
    }

    [Fact]
    public void 商店条目动作区分安装重装更新与降级()
    {
        var item = new StoreItemViewModel(new StorePluginInfo { Id = "p", Name = "P", Version = "2.0.0", FolderPath = Path.GetTempPath() },
            new IconService(NullLogger<IconService>.Instance));
        var current = new StoreVersion { Id = "p", Name = "P", Version = "2.0.0", FilesSha256 = new string('a', 64) };
        var older = current with { Version = "1.5.0" };
        item.SetInstalledVersion("2.0.0");
        Assert.Equal(Strings.store_reinstall.CurrentValue, item.VersionAction(current));
        Assert.Equal(Strings.store_downgrade.CurrentValue, item.VersionAction(older));
        var newer = current with { Version = "2.1.0" };
        Assert.Equal(Strings.common_update.CurrentValue, item.VersionAction(newer));
        var incompatible = current with { ContractVersion = "99.0.0" };
        Assert.False(incompatible.Compatible);
        Assert.Equal(Strings.store_incompatible.CurrentValue, item.VersionAction(incompatible));
        item.SetInstalledVersion(null);
        Assert.Equal(Strings.common_install.CurrentValue, item.VersionAction(current));
        item.SetInstalledVersion(older.Version);
        Assert.True(item.HasUpdate);
        Assert.Equal(Strings.store_reinstall.CurrentValue, item.VersionAction(older));
        Assert.Equal(Strings.common_update.CurrentValue, item.ButtonText);
    }
}
