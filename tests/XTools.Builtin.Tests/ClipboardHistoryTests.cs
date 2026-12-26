using XTools.Builtin;
using XTools.Contracts;
using XTools.Core.Clipboard;
using XTools.Localization;
using Xunit;

namespace XTools.Builtin.Tests;

public sealed class ClipboardHistoryTests
{
    [Theory]
    [InlineData("cb hello", true)]
    [InlineData("Clipboard hello", true)]
    [InlineData("剪贴板 示例", true)]
    [InlineData("cbtest", false)]
    [InlineData("历史记录", false)]
    public void 只匹配独立的前缀(string text, bool expected)
    {
        var handler = new ClipboardHistoryHandler(null);
        Assert.Equal(expected, handler.CanMatch(LauncherInput.FromText(text)));
    }

    [Fact]
    public async Task 输入cb列出历史与清空入口()
    {
        var history = new FakeHistory();
        history.Items.Add(Text("1", "hello world"));
        var handler = new ClipboardHistoryHandler(history);

        var results = await handler.QueryAsync(Context(), LauncherInput.FromText("cb"));

        Assert.Equal(2, results.Count);
        Assert.Equal("hello world", results[0].Title);
        Assert.Equal("__clear_clipboard_history__", results[1].Id);
    }

    [Fact]
    public async Task 输入cb加关键词过滤历史()
    {
        var history = new FakeHistory();
        history.Items.Add(Text("1", "hello world"));
        history.Items.Add(Text("2", "another note"));
        var handler = new ClipboardHistoryHandler(history);

        var results = await handler.QueryAsync(Context(), LauncherInput.FromText("cb hello"));

        var item = Assert.Single(results);
        Assert.Equal("hello world", item.Title);
    }

    [Fact]
    public async Task 激活条目会把内容放回剪贴板()
    {
        var history = new FakeHistory();
        var entry = Text("1", "hello world");
        history.Items.Add(entry);
        var handler = new ClipboardHistoryHandler(history);

        var action = await handler.ActivateAsync(
            Context(),
            LauncherInput.FromText("cb"),
            entry.Id);

        Assert.Contains(entry.Id, history.Copied);
        var keepOpen = Assert.IsType<CommandAction.KeepOpen>(action);
        Assert.Equal(Strings.clipboard_copied.CurrentValue, keepOpen.Toast);
    }

    private static ClipboardHistoryItem Text(string id, string text) => new(
        id,
        ClipboardHistoryKind.Text,
        text,
        DateTimeOffset.Now,
        text,
        null,
        []);

    private static CommandContext Context() => new()
    {
        Plugin = new FakePluginContext(),
        CommandId = "clipboard",
        CancellationToken = CancellationToken.None,
        Dispatcher = new ImmediateDispatcher(),
    };

    private sealed class FakeHistory : IClipboardHistoryAccessor
    {
        public List<ClipboardHistoryItem> Items { get; } = [];

        public List<string> Copied { get; } = [];

        public IReadOnlyList<ClipboardHistoryItem> Snapshot() => Items;

        public bool Copy(ClipboardHistoryItem item)
        {
            Copied.Add(item.Id);
            return true;
        }

        public void Clear() => Items.Clear();
    }

    private sealed class ImmediateDispatcher : IUiDispatcher
    {
        public bool CheckAccess() => true;

        public void Post(Action action) => action();

        public Task InvokeAsync(Action action)
        {
            action();
            return Task.CompletedTask;
        }
    }

    private sealed class FakePluginContext : IPluginContext
    {
        public string PluginId => "builtin";

        public string PluginDirectory => string.Empty;

        public string DataDirectory => string.Empty;

        public IPluginStorage Storage => throw new NotSupportedException();

        public IPluginLogger Log => throw new NotSupportedException();

        public Version HostVersion => new(1, 0);
    }
}
