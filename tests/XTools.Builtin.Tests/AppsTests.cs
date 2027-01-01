using XTools.Contracts;
using Xunit;

namespace XTools.Builtin.Tests;

public sealed class AppsTests
{
    [Theory]
    [InlineData("Visual Studio Code", " VISUAL Studio CODE ", 1.0)]
    [InlineData("Visual Studio Code", "Vis", 0.95)]
    [InlineData("微信", "WEIXIN", 0.90)]
    [InlineData("Visual Studio Code", "VSC", 0.85)]
    [InlineData("Visual Studio Code", "studio", 0.80)]
    [InlineData("计算器", "suanqi", 0.70)]
    [InlineData("微信", "weixn", 0.40)]
    [InlineData("Chrome", "chrxxe", 0.30)]
    [InlineData("Chrome", "chr2me", 0)]
    [InlineData("计算器", "jq", 0.40)]
    [InlineData("计算器", "  ", 0)]
    public void 应用名称评分保留原有档位(string name, string query, double expected)
    {
        var app = new AppEntry(name, "app.lnk") { TargetPath = "app.exe", IconPath = "app.ico" };
        Assert.Equal(expected, new AppNameMatcher(query).Score(app), 3);
        Assert.Equal(name, app.Name);
        Assert.Equal("usage:app.lnk", app.UsageKey);
    }

    [Theory]
    [InlineData("Cobalt", "cb", false)]
    [InlineData("My Clipboard", "clipboard", true)]
    [InlineData("注册表编辑器", "CB ", false)]
    [InlineData("Clipboard Viewer", "clipboard", true)]
    [InlineData("CB Studio", "cb", true)]
    [InlineData("注册表编辑器", "zcb", true)]
    [InlineData("计算器", "jq", true)]
    public void ClipboardKeywordsSuppressOnlyWeakAppMatches(string name, string query, bool shouldMatch)
    {
        var app = new AppEntry(name, "app.lnk") { TargetPath = "app.exe", IconPath = "app.ico" };
        Assert.Equal(shouldMatch, new AppNameMatcher(query).Score(app) > 0);
    }

    [Fact]
    public async Task 取消旧查询不取消共享的首次扫描()
    {
        using var cancellation = new CancellationTokenSource();
        var plugin = new TestContext();
        using var index = new AppIndex(plugin);
        var handler = new AppsHandler(index, plugin);
        var context = new CommandContext
        {
            Plugin = plugin,
            CommandId = "apps",
            CancellationToken = cancellation.Token,
            Dispatcher = plugin,
        };

        var query = handler.QueryAsync(context, LauncherInput.FromText("wx"));
        Assert.False(query.IsCompleted);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => query);
        Assert.False(index.WaitForFirstScanAsync().IsCompleted);
    }

    private sealed class TestContext : IPluginContext, IPluginLogger, IUiDispatcher
    {
        public string PluginId => "builtin";
        public string PluginDirectory => string.Empty;
        public string DataDirectory => string.Empty;
        public Version HostVersion => new(1, 0);
        public IPluginStorage Storage => throw new NotSupportedException();
        public IPluginLogger Log => this;
        public void Debug(string message) { }
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
        public bool CheckAccess() => true;
        public void Post(Action action) => action();
        public Task InvokeAsync(Action action)
        {
            action();
            return Task.CompletedTask;
        }
    }
}
