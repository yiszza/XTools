using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Search;
using XTools.Core.Plugins;
using XTools.Core.Usage;
using Xunit;

namespace XTools.Core.Tests;

public sealed class SearchServiceTests : IDisposable
{
    private readonly string _directory;
    private readonly UsageTracker _usage;
    private readonly SearchService _service;

    public SearchServiceTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "XTools.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _usage = new UsageTracker(Path.Combine(_directory, "usage.json"));
        _service = new SearchService(_usage);
    }

    public void Dispose()
    {
        _usage.DisposeAsync().AsTask().GetAwaiter().GetResult();
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static CommandEntry[] TimestampCommands() =>
    [
        TestCommands.Create(
            "时间戳转换",
            CommandReturnType.Ui,
            pluginName: "时间戳工具",
            pluginId: "timestamp",
            commandId: "convert",
            keywords: ["time", "timestamp", "shijianchuo"]),
        TestCommands.Create(
            "当前时间戳",
            CommandReturnType.Action,
            pluginName: "时间戳工具",
            pluginId: "timestamp",
            commandId: "now",
            keywords: ["now", "当前时间"]),
        TestCommands.Create(
            "时间戳结果",
            CommandReturnType.Results,
            pluginName: "时间戳工具",
            pluginId: "timestamp",
            commandId: "results"),
    ];

    [Theory]
    [InlineData(CommandReturnType.Action)]
    [InlineData(CommandReturnType.Ui)]
    public async Task LocalizedKeywordsMatchWithoutChangingHotkeyInput(CommandReturnType type)
    {
        var entry = new CommandEntry
        {
            PluginId = "notes",
            PluginName = "Notes",
            CommandId = "copy",
            Name = "Copy",
            ReturnType = type,
            Match = new() { InputTypes = [InputType.Text], Keywords = ["qnote"] },
            Locales = new Dictionary<string, LocalizedManifestText>
            {
                ["zh"] = new() { Keywords = ["常用语", "snippet", "QNOTE"] },
            },
        };
        CommandIndex.Build(entry);

        foreach (var query in new[] { "常用语", "cyy", "snippet", "qnote" })
        {
            var outcome = await _service.SearchAsync(LauncherInput.FromText(query), [entry]);
            Assert.Same(entry, Assert.Single(outcome.Commands).Entry);
        }
        Assert.Equal(3, entry.KeywordIndexes.Length);
        Assert.Equal("qnote", Assert.Single(entry.Match.Keywords));
    }

    [Fact]
    public async Task 本地化名称也参与搜索()
    {
        var entry = TestCommands.Create(
            "时间戳转换",
            CommandReturnType.Ui,
            pluginName: "时间戳工具",
            pluginId: "timestamp",
            commandId: "convert",
            keywords: ["time"]);
        entry = new CommandEntry
        {
            PluginId = entry.PluginId,
            PluginName = entry.PluginName,
            PluginNameVariants = ["时间戳工具", "Timestamp Tools"],
            CommandId = entry.CommandId,
            Name = entry.Name,
            NameVariants = ["时间戳转换", "Timestamp converter"],
            ReturnType = entry.ReturnType,
            Match = entry.Match,
        };
        CommandIndex.Build(entry);

        var outcome = await _service.SearchAsync(LauncherInput.FromText("timestamp converter"), [entry]);

        Assert.Contains(outcome.Commands, item => item.Entry.CommandId == "convert");
    }

    [Theory]
    [InlineData("sjc")]
    [InlineData("sjcgj")]
    [InlineData("时间戳工具")]
    [InlineData("shijianchuo")]
    [InlineData("时间戳z")]
    public async Task 时间戳命令条命中且结果命令不按名称出现(string query)
    {
        var outcome = await _service.SearchAsync(LauncherInput.FromText(query), TimestampCommands());

        var names = outcome.Commands.Select(item => item.Entry.Name).ToHashSet();
        Assert.Contains("时间戳转换", names);
        Assert.DoesNotContain(outcome.Groups, group => group.Entry.Name == "时间戳结果");
    }

    [Theory]
    [InlineData("sjcgj")]
    [InlineData("时间戳工具")]
    public async Task 通过插件名称匹配时该插件的界面与动作命令全部命中(string query)
    {
        var entries = new[]
        {
            TestCommands.Create("转换", CommandReturnType.Ui, pluginName: "时间戳工具", pluginId: "timestamp", commandId: "a"),
            TestCommands.Create("读取", CommandReturnType.Action, pluginName: "时间戳工具", pluginId: "timestamp", commandId: "b"),
            TestCommands.Create("数据", CommandReturnType.Results, pluginName: "时间戳工具", pluginId: "timestamp", commandId: "c"),
        };

        var outcome = await _service.SearchAsync(LauncherInput.FromText(query), entries);

        Assert.Equal(2, outcome.Commands.Count);
        Assert.Empty(outcome.Groups);
    }

    [Fact]
    public async Task 结果命令不按名称匹配而界面命令按名称匹配()
    {
        var resultEntry = TestCommands.Create(
            "时间戳结果",
            CommandReturnType.Results,
            pluginName: "另一个扩展",
            pluginId: "other-plugin");
        var uiEntry = TestCommands.Create(
            "时间戳结果",
            CommandReturnType.Ui,
            pluginName: "另一个扩展",
            pluginId: "other-plugin",
            commandId: "ui");

        Assert.Empty((await _service.SearchAsync(LauncherInput.FromText("时间戳结果"), [resultEntry])).Groups);
        Assert.Empty((await _service.SearchAsync(LauncherInput.FromText("sjcjg"), [resultEntry])).Groups);
        Assert.Single((await _service.SearchAsync(LauncherInput.FromText("时间戳结果"), [uiEntry])).Commands);
        Assert.Single((await _service.SearchAsync(LauncherInput.FromText("sjcjg"), [uiEntry])).Commands);
    }

    [Fact]
    public async Task 计算结果命令由正则命中()
    {
        var calculator = TestCommands.Create(
            "计算器",
            CommandReturnType.Results,
            pluginName: "内置工具",
            pluginId: "builtin",
            commandId: "calc",
            keywords: ["calc", "计算器"],
            regex: @"^\s*-?[\d.][\d\s+\-*/%^().]*$");

        var outcome = await _service.SearchAsync(LauncherInput.FromText("1+1"), [calculator]);

        var group = Assert.Single(outcome.Groups);
        Assert.Equal("calc", group.Entry.CommandId);
        Assert.True(group.Score >= 0.6);
    }

    [Fact]
    public async Task 内置工具的设置通过插件名称命中而计算器结果分组不出现()
    {
        var entries = new[]
        {
            TestCommands.Create("设置", CommandReturnType.Action, pluginName: "内置工具", pluginId: "builtin", commandId: "settings", keywords: ["设置", "settings"]),
            TestCommands.Create("计算器", CommandReturnType.Results, pluginName: "内置工具", pluginId: "builtin", commandId: "calc", keywords: ["calc", "计算器"]),
        };

        var outcome = await _service.SearchAsync(LauncherInput.FromText("nzgj"), entries);

        Assert.Single(outcome.Commands);
        Assert.Equal("设置", outcome.Commands[0].Entry.Name);
        Assert.Empty(outcome.Groups);
    }

    [Fact]
    public async Task 任意文本命令命中()
    {
        var command = TestCommands.Create("应用", CommandReturnType.Results, matcher: new TestMatcher(_ => true, fallback: true), keywords: ["应用"]);
        var outcome = await _service.SearchAsync(LauncherInput.FromText("随便什么"), [command]);

        var group = Assert.Single(outcome.Groups);
        Assert.Equal(0.30, group.Score, 3);
    }

    [Fact]
    public async Task 无文本时按非文本输入类型匹配()
    {
        var imageCommand = TestCommands.Create(
            "图片信息",
            CommandReturnType.Results,
            commandId: "image",
            inputTypes: [InputType.Image, InputType.File]);
        var textCommand = TestCommands.Create("文字命令", CommandReturnType.Ui, commandId: "text");
        var imagePath = Path.Combine(_directory, "a.png");
        File.WriteAllBytes(imagePath, [1, 2, 3]);

        var outcome = await _service.SearchAsync(LauncherInput.FromImage(string.Empty, imagePath), [imageCommand, textCommand]);

        Assert.Empty(outcome.Commands);
        Assert.Single(outcome.Groups);
        Assert.Equal("image", outcome.Groups[0].Entry.CommandId);
    }

    [Fact]
    public async Task 文件命令按扩展名筛选且拒绝文件夹()
    {
        var command = TestCommands.Create(
            "图片",
            CommandReturnType.Results,
            commandId: "img",
            inputTypes: [InputType.File, InputType.Folder],
            fileExtensions: ["png"]);

        var png = Path.Combine(_directory, "a.png");
        var txt = Path.Combine(_directory, "a.txt");
        File.WriteAllBytes(png, [1]);
        File.WriteAllBytes(txt, [1]);

        var pngOutcome = await _service.SearchAsync(LauncherInput.FromFiles(string.Empty, [new FileItem(png, false)]), [command]);
        var txtOutcome = await _service.SearchAsync(LauncherInput.FromFiles(string.Empty, [new FileItem(txt, false)]), [command]);
        var folderOutcome = await _service.SearchAsync(LauncherInput.FromFiles(string.Empty, [new FileItem(_directory, true)]), [command]);

        Assert.Single(pngOutcome.Groups);
        Assert.Empty(txtOutcome.Groups);
        Assert.Empty(folderOutcome.Groups);
    }

    [Fact]
    public async Task 空查询返回最常用的六个命令()
    {
        var entries = Enumerable.Range(0, 8)
            .Select(index => TestCommands.Create($"命令{index}", CommandReturnType.Action, commandId: $"c{index}"))
            .ToArray();

        _usage.Record(entries[5].Key);
        _usage.Record(entries[6].Key);
        _usage.Record(entries[6].Key);

        var outcome = await _service.SearchAsync(LauncherInput.FromText(string.Empty), entries);

        Assert.Equal(6, outcome.Commands.Count);
        Assert.Equal("命令6", outcome.Commands[0].Entry.Name);
        Assert.Equal("命令5", outcome.Commands[1].Entry.Name);
        Assert.False(outcome.HasQuery);
    }

    [Fact]
    public async Task 命令条按得分再按使用次数排序()
    {
        var high = TestCommands.Create("设置", CommandReturnType.Action, commandId: "settings", keywords: ["设置"]);
        var low = TestCommands.Create("设置项", CommandReturnType.Action, commandId: "design");
        _usage.Record(low.Key);
        _usage.Record(low.Key);

        var outcome = await _service.SearchAsync(LauncherInput.FromText("设置"), [low, high]);

        Assert.Equal("设置", outcome.Commands[0].Entry.Name);
        Assert.Equal(1.00, outcome.Commands[0].Score, 3);
        Assert.Equal(0.95, outcome.Commands[1].Score, 3);
    }

    [Fact]
    public async Task 结果分组按使用次数排序()
    {
        var first = TestCommands.Create("甲", CommandReturnType.Results, commandId: "a", matcher: new TestMatcher(_ => true, fallback: true));
        var second = TestCommands.Create("乙", CommandReturnType.Results, commandId: "b", matcher: new TestMatcher(_ => true, fallback: true));
        _usage.Record(second.Key);

        var outcome = await _service.SearchAsync(LauncherInput.FromText("x"), [first, second]);

        Assert.Equal("b", outcome.Groups[0].Entry.CommandId);
        Assert.Equal("a", outcome.Groups[1].Entry.CommandId);
    }

    [Fact]
    public async Task 高得分结果分组优先于使用次数更多的低分组()
    {
        var calculator = TestCommands.Create(
            "计算器",
            CommandReturnType.Results,
            pluginId: "builtin",
            commandId: "calc",
            keywords: ["calc"],
            regex: @"^\s*-?[\d.][\d\s+\-*/%^().]*$");
        var anyText = TestCommands.Create(
            "任意文本",
            CommandReturnType.Results,
            pluginId: "other",
            commandId: "any",
            matcher: new TestMatcher(_ => true, fallback: true));
        _usage.Record(anyText.Key);
        _usage.Record(anyText.Key);
        _usage.Record(anyText.Key);

        var outcome = await _service.SearchAsync(LauncherInput.FromText("1+1"), [anyText, calculator]);

        Assert.Equal(2, outcome.Groups.Count);
        Assert.Equal("calc", outcome.Groups[0].Entry.CommandId);
        Assert.Equal("any", outcome.Groups[1].Entry.CommandId);
    }

    [Fact]
    public void 使用统计快照与后续记录隔离()
    {
        _usage.Record("k");
        var snapshot = _usage.Snapshot();
        _usage.Record("k");

        Assert.Equal(1, snapshot["k"].Count);
        Assert.Equal(2, _usage.GetCount("k"));
    }

    [Fact]
    public async Task 重建索引后插件名称得分只在同组命令中复用()
    {
        var index = new CommandIndex();
        var first = TestCommands.Create("甲", pluginName: "工具箱", pluginId: "a");
        var results = TestCommands.Create("丙", CommandReturnType.Results, pluginName: "工具箱", pluginId: "a");
        var second = TestCommands.Create("乙", pluginName: "工具箱", pluginId: "a");
        var other = TestCommands.Create("丁", pluginName: "设置", pluginId: "b");
        index.Replace([first, results, second, other]);

        var outcome = await _service.SearchAsync(LauncherInput.FromText("工具箱"), index.Entries);
        Assert.Empty(outcome.Groups);
        Assert.Equal(2, outcome.Commands.Count);
        Assert.All(outcome.Commands, hit =>
        {
            Assert.Equal("a", hit.Entry.PluginId);
            Assert.Equal(0.9, hit.Score, 3);
        });

        var next = await _service.SearchAsync(LauncherInput.FromText("设置"), index.Entries);
        Assert.Same(other, Assert.Single(next.Commands).Entry);
        first.ClearPluginReferences();
        var remaining = await _service.SearchAsync(LauncherInput.FromText("工具箱"), index.Entries);
        Assert.Same(second, Assert.Single(remaining.Commands).Entry);
    }

    [Fact]
    public async Task 插件名称得分乘以零点九因而排在直接命中之后()
    {
        var direct = TestCommands.Create("时间戳", CommandReturnType.Ui, pluginName: "无关扩展", pluginId: "a", commandId: "direct");
        var byPlugin = TestCommands.Create("转换", CommandReturnType.Ui, pluginName: "时间戳", pluginId: "b", commandId: "by-plugin");

        var outcome = await _service.SearchAsync(LauncherInput.FromText("时间戳"), [byPlugin, direct]);

        Assert.Equal("时间戳", outcome.Commands[0].Entry.Name);
        Assert.Equal(0.90, outcome.Commands[1].Score, 3);
    }

    [Fact]
    public async Task 关键词和正则命中不调用内容匹配且按得分合并()
    {
        int calls = 0;
        var skip = new TestMatcher(_ => { calls++; return false; });
        var keyword = TestCommands.Create("指定", keywords: ["translate"], matcher: skip);
        var regex = TestCommands.Create("正则", CommandReturnType.Results, regex: "^translate$", matcher: skip);
        var content = TestCommands.Create("翻译", matcher: new TestMatcher(_ => true));
        var web = TestCommands.Create("网页搜索", matcher: new TestMatcher(_ => true, fallback: true));
        var result = await _service.SearchAsync(LauncherInput.FromText("translate"), [web, content, keyword, regex]);

        Assert.Equal(0, calls);
        Assert.Equal([keyword, content, web], result.Commands.Select(item => item.Entry));
        Assert.Equal([1.0, 0.60, 0.30], result.Commands.Select(item => item.Score));
        Assert.Same(regex, Assert.Single(result.Groups).Entry);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(512)]
    public async Task 内容判断收到完整输入且异常或拒绝不影响其他命令(int padding)
    {
        var input = LauncherInput.FromText(new string('x', padding) + "TranslateCommand Test");
        var broken = TestCommands.Create("错误", matcher: new TestMatcher(_ => throw new InvalidOperationException()));
        var declined = TestCommands.Create("拒绝", matcher: new TestMatcher(_ => false));
        var translate = TestCommands.Create("翻译", keywords: ["translate"],
            matcher: new TestMatcher(actual => actual.Text == input.Text));
        var noHandler = TestCommands.Create("仅声明文本");
        var result = await _service.SearchAsync(input, [broken, declined, noHandler, translate]);
        Assert.Same(translate, Assert.Single(result.Commands).Entry);
    }

    [Fact]
    public async Task 空首页和不支持的类型不调用匹配器且可拒绝图片和文件()
    {
        var seen = new List<LauncherInput>();
        var matcher = new TestMatcher(input => { seen.Add(input); return false; });
        var entry = TestCommands.Create("图片", inputTypes: [InputType.Image, InputType.File],
            fileExtensions: ["png"], matcher: matcher);
        var home = TestCommands.Create("首页", matcher: matcher);
        await _service.SearchAsync(LauncherInput.FromText(""), [home, entry]);
        await _service.SearchAsync(LauncherInput.FromText("text"), [entry]);
        await _service.SearchAsync(LauncherInput.FromFiles("", [new FileItem("a.txt", false)]), [entry]);
        Assert.Empty(seen);

        var image = LauncherInput.FromImage("", "test.png");
        var file = LauncherInput.FromFiles("", [new FileItem("a.png", false)]);
        Assert.Empty((await _service.SearchAsync(image, [entry])).Commands);
        Assert.Empty((await _service.SearchAsync(file, [entry])).Commands);
        Assert.Equal([image, file], seen);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 取消或超时不会等待阻塞的插件也不会提前归还名额(bool cancel)
    {
        using var lifetime = new PluginLifetime();
        using var cancellation = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var slow = TestCommands.Create("阻塞", matcher: new TestMatcher(_ =>
        {
            if (cancel)
                cancellation.Cancel();
            started.TrySetResult();
            release.Wait(TimeSpan.FromSeconds(5));
            return true;
        }));
        slow.Runtime = new PluginRuntime(new InstalledPluginRecord(), _directory) { Lifetime = lifetime };
        var fast = TestCommands.Create("翻译", pluginId: "other", matcher: new TestMatcher(_ => true));
        var pending = _service.SearchAsync(LauncherInput.FromText("TranslateCommand Test"), [slow, fast], cancellation.Token);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
            if (cancel)
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
            }
            else
            {
                var outcome = await pending.WaitAsync(TimeSpan.FromSeconds(2));
                Assert.Same(fast, Assert.Single(outcome.Commands).Entry);
            }
            Assert.Equal(1, lifetime.InFlightCalls);
        }
        finally
        {
            release.Set();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            while (lifetime.InFlightCalls != 0)
                await Task.Delay(1, limit.Token);
        }
    }
}
