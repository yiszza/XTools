using System.Globalization;
using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Search;
using Xunit;

namespace XTools.Core.Tests;

public sealed class CommandLocalizationTests : IDisposable
{
    private readonly CultureInfo _originalCulture = CultureInfo.CurrentUICulture;

    public void Dispose() => CultureInfo.CurrentUICulture = _originalCulture;

    [Fact]
    public void 命令条目按当前界面语言动态解析名称与说明()
    {
        var entry = new CommandEntry
        {
            PluginId = "demo-plugin",
            PluginName = "演示扩展",
            PluginLocales = new Dictionary<string, LocalizedManifestText>
            {
                ["en"] = new() { Name = "Demo plugin", Description = "For tests" },
            },
            CommandId = "run",
            Name = "运行",
            Description = "执行一次动作",
            Locales = new Dictionary<string, LocalizedManifestText>
            {
                ["en"] = new() { Name = "Run", Description = "Runs once" },
            },
            ReturnType = CommandReturnType.Action,
            Match = new MatchRule { InputTypes = [InputType.Text] },
        };

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
        Assert.Equal("演示扩展", entry.PluginName);
        Assert.Equal("运行", entry.Name);
        Assert.Equal("执行一次动作", entry.Description);

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        Assert.Equal("Demo plugin", entry.PluginName);
        Assert.Equal("Run", entry.Name);
        Assert.Equal("Runs once", entry.Description);
    }
}
