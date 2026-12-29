using System.Globalization;
using System.Text.Json;
using XTools.Contracts;
using XTools.Core;
using XTools.Core.Manifest;
using XTools.Core.Store;
using Xunit;

namespace XTools.Core.Tests;

public sealed class ManifestTests : IDisposable
{
    private readonly string _directory;

    public ManifestTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "XTools.ManifestTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        File.WriteAllBytes(Path.Combine(_directory, "Plugin.dll"), [0x4d, 0x5a]);
        File.WriteAllBytes(Path.Combine(_directory, "icon.png"), [1, 2, 3]);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static string Json(params (string Key, object? Value)[] properties) =>
        "{" + string.Join(
            ",",
            properties.Select(property =>
                JsonSerializer.Serialize(property.Key) + ":" + JsonSerializer.Serialize(property.Value))) + "}";

    private static object Command(
        string id = "run",
        string name = "运行",
        string returnType = "action",
        object? match = null,
        string? icon = null,
        string? hotkey = null) =>
        new Dictionary<string, object?>
        {
            ["id"] = id,
            ["name"] = name,
            ["returnType"] = returnType,
            ["match"] = match ?? new Dictionary<string, object?>
            {
                ["inputTypes"] = new[] { "text" },
                ["keywords"] = new[] { "run" },
            },
            ["icon"] = icon,
            ["hotkey"] = hotkey,
        };

    private static string ValidJson(params object[] commands) => Json(
        ("schemaVersion", 1),
        ("id", "demo-plugin"),
        ("name", "演示扩展"),
        ("description", "用于测试"),
        ("version", "1.0.0"),
        ("author", "XTools"),
        ("icon", "icon.png"),
        ("entryAssembly", "Plugin.dll"),
        ("entryType", "Demo.Plugin"),
        ("commands", commands.Length == 0 ? new[] { Command() } : commands));

    private void WriteManifest(string json) =>
        File.WriteAllText(Path.Combine(_directory, ManifestLoader.ManifestFileName), json);

    private ManifestLoadResult Load() => ManifestLoader.Load(_directory, AppInfo.HostSemVer);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NullManifestElementsProduceIndexedValidationErrors(bool nullCommand)
    {
        WriteManifest(ValidJson(nullCommand ? null! : Command(match: new
        {
            inputTypes = new[] { "file" },
            fileExtensions = new string?[] { null },
        }), Command("other")));

        var result = Load();
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("commands[0]", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("1.0.1", null, false)]
    [InlineData("2.0.0", null, true)]
    [InlineData("2.7.3", "0.0.1", true)]
    [InlineData("2.0.0", "99.0.0", false)]
    [InlineData("2.0.0", "invalid", false)]
    [InlineData("3.0.0", null, false)]
    [InlineData("bad", null, false)]
    public void ContractCompatibilityAgreesBetweenStoreAndManifest(string contract, string? minimumHost, bool compatible)
    {
        var manifest = JsonSerializer.Deserialize<PluginManifest>(ValidJson())!;
        manifest.ContractVersion = contract;
        manifest.MinHostVersion = minimumHost;
        var release = new StoreVersion
        {
            Id = manifest.Id!, Name = manifest.Name!, Version = manifest.Version!,
            FilesSha256 = new string('0', 64), ContractVersion = contract, MinHostVersion = minimumHost,
        };

        Assert.Equal(compatible, ManifestValidator.Validate(manifest, _directory, AppInfo.HostSemVer).IsValid);
        Assert.Equal(compatible, release.Compatible);
    }

    [Fact]
    public void CommandHotkeysAreOptionalAndNormalized()
    {
        WriteManifest(ValidJson(Command(hotkey: "alt+ctrl+t"), Command(id: "other")));
        var commands = Load().Descriptor!.Commands;
        Assert.Equal("Ctrl+Alt+T", commands[0].Hotkey);
        Assert.Null(commands[1].Hotkey);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("Ctrl++T")]
    [InlineData("Ctrl+Foo")]
    [InlineData("")]
    public void InvalidCommandHotkeysFailValidation(string gesture)
    {
        WriteManifest(ValidJson(Command(hotkey: gesture)));
        Assert.Contains(Load().Errors, error => error.Contains("hotkey", StringComparison.Ordinal));
    }

    [Fact]
    public void 合法清单可以加载()
    {
        WriteManifest(ValidJson());

        var result = Load();

        Assert.True(result.IsValid, string.Join("；", result.Errors));
        Assert.Equal("demo-plugin", result.Descriptor!.Id);
        Assert.Equal("演示扩展", result.Descriptor.Name);
        Assert.Single(result.Descriptor.Commands);
        Assert.Equal(CommandReturnType.Action, result.Descriptor.Commands[0].ReturnType);
        Assert.NotNull(result.Descriptor.Commands[0].IconPath);
        Assert.Empty(result.Descriptor.Tags);
    }

    [Fact]
    public void SVG图标被接受且不产生告警()
    {
        File.WriteAllText(Path.Combine(_directory, "icon.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>");
        WriteManifest(ValidJson().Replace("\"icon.png\"", "\"icon.svg\""));

        var result = Load();

        Assert.True(result.IsValid, string.Join("；", result.Errors));
        Assert.DoesNotContain(result.Warnings, warning => warning.Contains("不受支持", StringComparison.Ordinal));
    }

    [Fact]
    public void 不受支持的图标扩展名给出告警()
    {
        File.WriteAllText(Path.Combine(_directory, "icon.tiff"), "tiff");
        WriteManifest(ValidJson().Replace("\"icon.png\"", "\"icon.tiff\""));

        var result = Load();

        Assert.True(result.IsValid);
        Assert.Contains(result.Warnings, warning => warning.Contains("不受支持", StringComparison.Ordinal));
    }

    [Fact]
    public void 未知属性被忽略()
    {
        WriteManifest(ValidJson().Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"future\":{\"a\":1}"));

        Assert.True(Load().IsValid);
    }

    [Fact]
    public void 缺少清单文件时失败()
    {
        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("plugin.json", StringComparison.Ordinal));
    }

    [Fact]
    public void 尾随逗号被拒绝()
    {
        WriteManifest(ValidJson().TrimEnd('}') + ",}");

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("JSON", StringComparison.Ordinal));
    }

    [Fact]
    public void 更高的结构版本被拒绝()
    {
        WriteManifest(ValidJson().Replace("\"schemaVersion\":1", "\"schemaVersion\":2"));

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("结构版本", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Demo")]
    [InlineData("a")]
    [InlineData("-bad")]
    [InlineData("bad_id")]
    [InlineData("UPPER")]
    public void 非法插件标识被拒绝(string id)
    {
        WriteManifest(ValidJson().Replace("\"demo-plugin\"", JsonSerializer.Serialize(id)));

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("id", StringComparison.Ordinal));
    }

    [Fact]
    public void 非法版本被拒绝()
    {
        WriteManifest(ValidJson().Replace("\"1.0.0\"", "\"1.0\""));

        Assert.False(Load().IsValid);
    }

    [Fact]
    public void 最低宿主版本高于当前宿主时被拒绝()
    {
        WriteManifest(ValidJson().Replace("\"entryType\"", "\"minHostVersion\":\"9.0.0\",\"entryType\""));

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("宿主版本", StringComparison.Ordinal));
    }

    [Fact]
    public void 没有命令时被拒绝()
    {
        WriteManifest(Json(
            ("schemaVersion", 1),
            ("id", "demo-plugin"),
            ("name", "演示扩展"),
            ("version", "1.0.0"),
            ("entryAssembly", "Plugin.dll"),
            ("entryType", "Demo.Plugin"),
            ("commands", Array.Empty<object>())));

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("至少需要包含 1 个命令", StringComparison.Ordinal));
    }

    [Fact]
    public void 重复命令标识被拒绝()
    {
        WriteManifest(ValidJson(Command(id: "run"), Command(id: "run", name: "再次运行")));

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("重复", StringComparison.Ordinal));
    }

    [Fact]
    public void 非法返回类型被拒绝()
    {
        WriteManifest(ValidJson(Command(returnType: "window")));

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("returnType", StringComparison.Ordinal));
    }

    [Fact]
    public void 空输入类型被拒绝()
    {
        WriteManifest(ValidJson(Command(match: new Dictionary<string, object?>
        {
            ["inputTypes"] = Array.Empty<string>(),
        })));

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("inputTypes", StringComparison.Ordinal));
    }

    [Fact]
    public void 文件夹声明与有效类型混用仍被拒绝()
    {
        WriteManifest(ValidJson(Command(match: new Dictionary<string, object?>
        {
            ["inputTypes"] = new[] { "file", "folder" },
        })));

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("inputTypes") && error.Contains("folder"));
    }

    [Fact]
    public void 非法正则被拒绝()
    {
        WriteManifest(ValidJson(Command(match: new Dictionary<string, object?>
        {
            ["inputTypes"] = new[] { "text" },
            ["regex"] = "([",
        })));

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("正则", StringComparison.Ordinal));
    }

    [Fact]
    public void 不回溯引擎不支持的正则退回普通引擎后仍被接受()
    {
        WriteManifest(ValidJson(Command(match: new Dictionary<string, object?>
        {
            ["inputTypes"] = new[] { "text" },
            ["regex"] = "(a)\\1",
        })));

        var result = Load();

        Assert.True(result.IsValid);
    }

    [Fact]
    public void 默认关键字去重并保留前五个()
    {
        WriteManifest(ValidJson(Command(match: new Dictionary<string, object?>
        {
            ["inputTypes"] = new[] { "text" },
            ["keywords"] = new[] { " One ", "one", " ", "two", "three", "four", "five", "six" },
        })));

        var result = Load();

        Assert.True(result.IsValid);
        var command = Assert.Single(result.Descriptor!.Commands);
        Assert.Equal(new[] { "One", "two", "three", "four", "five" }, command.Match.Keywords);
        Assert.Contains(result.Warnings, w => w.Contains("commands[0].match.keywords", StringComparison.Ordinal));
    }

    [Fact]
    public void 文件扩展名大写或带点时被拒绝()
    {
        WriteManifest(ValidJson(Command(match: new Dictionary<string, object?>
        {
            ["inputTypes"] = new[] { "file" },
            ["fileExtensions"] = new[] { ".PNG" },
        })));

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("fileExtensions", StringComparison.Ordinal));
    }

    [Fact]
    public void 文件扩展名不配合文件输入时只记警告()
    {
        WriteManifest(ValidJson(Command(match: new Dictionary<string, object?>
        {
            ["inputTypes"] = new[] { "text" },
            ["fileExtensions"] = new[] { "png" },
        })));

        var result = Load();

        Assert.True(result.IsValid);
        Assert.Contains(result.Warnings, warning => warning.Contains("fileExtensions", StringComparison.Ordinal));
        Assert.Empty(result.Descriptor!.Commands[0].Match.FileExtensions);
    }

    [Theory]
    [InlineData("C:\\windows\\icon.png")]
    [InlineData("\\\\server\\share\\icon.png")]
    [InlineData("../icon.png")]
    [InlineData("icons/../../icon.png")]
    public void 非法图标路径被拒绝(string icon)
    {
        WriteManifest(ValidJson().Replace("\"commands\":", $"\"icon\":{JsonSerializer.Serialize(icon)},\"commands\":"));

        Assert.False(Load().IsValid);
    }

    [Fact]
    public void 缺少图标只记警告()
    {
        WriteManifest(ValidJson().Replace("\"commands\":", "\"icon\":\"missing.png\",\"commands\":"));

        var result = Load();

        Assert.True(result.IsValid);
        Assert.Contains(result.Warnings, warning => warning.Contains("不存在", StringComparison.Ordinal));
        Assert.Null(result.Descriptor!.IconPath);
    }

    [Fact]
    public void 超过一兆的图标被忽略()
    {
        var iconPath = Path.Combine(_directory, "big.png");
        File.WriteAllBytes(iconPath, new byte[1024 * 1024 + 1]);
        WriteManifest(ValidJson().Replace("\"commands\":", "\"icon\":\"big.png\",\"commands\":"));

        var result = Load();

        Assert.True(result.IsValid);
        Assert.Contains(result.Warnings, warning => warning.Contains("1 MB", StringComparison.Ordinal));
    }

    [Fact]
    public void 缺少入口程序集时被拒绝()
    {
        File.Delete(Path.Combine(_directory, "Plugin.dll"));
        WriteManifest(ValidJson());

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("入口程序集", StringComparison.Ordinal));
    }

    [Fact]
    public void 清单超过二百五十六千字节被拒绝()
    {
        WriteManifest(ValidJson().Replace("\"schemaVersion\":1", $"\"schemaVersion\":1,\"pad\":\"{new string('x', 300 * 1024)}\""));

        var result = Load();

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("256 KB", StringComparison.Ordinal));
    }

    [Fact]
    public void 标签最多保留前五个()
    {
        WriteManifest(
            ValidJson().Replace(
                "\"commands\":",
                "\"tags\":[\"a\",\"b\",\"c\",\"d\",\"e\",\"f\",\"g\"],\"commands\":"));

        var result = Load();

        Assert.True(result.IsValid);
        Assert.Equal(new[] { "a", "b", "c", "d", "e" }, result.Descriptor!.Tags);
        Assert.Contains(result.Warnings, warning => warning.Contains("5", StringComparison.Ordinal));
    }

    [Fact]
    public void 标签去除空白并忽略空标签与重复标签()
    {
        WriteManifest(
            ValidJson().Replace(
                "\"commands\":",
                "\"tags\":[\" 文本 \",\"文本\",\"\",\"   \",\"转换\"],\"commands\":"));

        var result = Load();

        Assert.True(result.IsValid);
        Assert.Equal(new[] { "文本", "转换" }, result.Descriptor!.Tags);
        Assert.Contains(result.Warnings, warning => warning.Contains("空标签", StringComparison.Ordinal));
    }

    [Fact]
    public void 权限字段已移除但仍可加载旧清单()
    {
        WriteManifest(
            ValidJson().Replace(
                "\"commands\":",
                "\"permissions\":[\"network\",\"shell\"],\"commands\":"));

        var result = Load();

        Assert.True(result.IsValid);
    }

    [Fact]
    public void CommandKeywordsUseOneLocaleAndKeepTheDefaultList()
    {
        WriteManifest(ValidJson(new
        {
            id = "copy",
            name = "Copy",
            returnType = "action",
            match = new { inputTypes = new[] { "text" }, keywords = new[] { "copy" } },
            locales = new Dictionary<string, object>
            {
                ["zh"] = new { keywords = new[] { " 复制 ", "复制", "", "二", "三", "四", "五", "六" } },
                ["zh-CN"] = new { name = "复制便签", keywords = new[] { " " } },
                ["zh-TW"] = new { keywords = new[] { "複製", "COPY" } },
            },
        }));

        var result = Load();
        Assert.True(result.IsValid, string.Join(", ", result.Errors));
        Assert.Empty(result.Descriptor!.Tags);
        var command = Assert.Single(result.Descriptor.Commands);
        var zh = CultureInfo.GetCultureInfo("zh-CN");
        Assert.Equal("复制便签", command.GetName(zh));
        Assert.Equal(new[] { "copy", "复制", "二", "三", "四", "五" }, command.GetKeywords(zh));
        Assert.Equal(new[] { "copy", "複製" }, command.GetKeywords(CultureInfo.GetCultureInfo("zh-TW")));
        Assert.Equal(new[] { "copy" }, command.GetKeywords(CultureInfo.GetCultureInfo("en-US")));
        Assert.Contains(result.Warnings, w => w.Contains("commands[0].locales.zh.keywords", StringComparison.Ordinal));
    }

    [Fact]
    public void locales覆盖名称描述并保留原文回退()
    {
        var english = new Dictionary<string, object?>
        {
            ["name"] = "Demo plugin",
            ["description"] = "For tests",
            ["tags"] = new[] { "demo", "test" },
        };
        var invalid = new Dictionary<string, object?>
        {
            ["name"] = "ignored",
        };
        var command = new Dictionary<string, object?>
        {
            ["id"] = "run",
            ["name"] = "运行",
            ["description"] = "执行一次动作",
            ["returnType"] = "action",
            ["match"] = new Dictionary<string, object?>
            {
                ["inputTypes"] = new[] { "text" },
                ["keywords"] = new[] { "run" },
            },
            ["locales"] = new Dictionary<string, object?>
            {
                ["en"] = new Dictionary<string, object?>
                {
                    ["name"] = "Run",
                    ["description"] = "Runs once",
                },
            },
        };

        WriteManifest(Json(
            ("schemaVersion", 1),
            ("id", "demo-plugin"),
            ("name", "演示扩展"),
            ("description", "用于测试"),
            ("version", "1.0.0"),
            ("entryAssembly", "Plugin.dll"),
            ("entryType", "Demo.Plugin"),
            ("locales", new Dictionary<string, object?>
            {
                ["en"] = english,
                ["bad tag!"] = invalid,
            }),
            ("commands", new[] { command })));

        var result = Load();

        Assert.True(result.IsValid, string.Join("；", result.Errors));
        var descriptor = result.Descriptor!;
        var en = CultureInfo.GetCultureInfo("en-US");
        var zh = CultureInfo.GetCultureInfo("zh-CN");

        Assert.Equal("Demo plugin", ManifestLocalization.ResolveName(descriptor.Manifest.Name, descriptor.Manifest.Locales, en));
        Assert.Equal("演示扩展", ManifestLocalization.ResolveName(descriptor.Manifest.Name, descriptor.Manifest.Locales, zh));
        Assert.Equal(
            "For tests",
            ManifestLocalization.ResolveDescription(descriptor.Manifest.Description, descriptor.Manifest.Locales, en));
        Assert.Equal("用于测试", descriptor.Description);
        Assert.Equal(new[] { "demo", "test" }, ManifestLocalization.ResolveTags(descriptor.Tags, descriptor.Manifest.Locales, en));

        var definition = Assert.Single(descriptor.Commands);
        Assert.Equal("Run", definition.GetName(en));
        Assert.Equal("Runs once", definition.GetDescription(en));
        Assert.Equal("运行", definition.GetName(zh));
        Assert.Equal("执行一次动作", definition.GetDescription(zh));

        Assert.Single(descriptor.Manifest.Locales!);
        Assert.Contains(result.Warnings, warning => warning.Contains("语言标识", StringComparison.Ordinal));
    }
}
