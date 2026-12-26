using System.Globalization;
using XTools.Core.Plugins;
using Xunit;

namespace XTools.Core.Tests;

public sealed class PluginReadmeTests : IDisposable
{
    private readonly string _directory;

    public PluginReadmeTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "XTools.PluginReadmeTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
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

    [Fact]
    public void 没有README时返回空且不报错()
    {
        Assert.Null(PluginReadme.Find(_directory));
        Assert.False(PluginReadme.TryRead(_directory, out var markdown, out var path, out var error));
        Assert.Equal(string.Empty, markdown);
        Assert.Null(path);
        Assert.Null(error);
    }

    [Fact]
    public void 读取插件目录中的README()
    {
        File.WriteAllText(Path.Combine(_directory, "README.md"), "# 标题\n\n说明文字");

        Assert.True(PluginReadme.TryRead(_directory, out var markdown, out var path, out var error));

        Assert.Equal("# 标题\n\n说明文字", markdown);
        Assert.NotNull(path);
        Assert.EndsWith("README.md", path, StringComparison.Ordinal);
        Assert.Null(error);
    }

    [Fact]
    public void 文件名大小写不同也能找到()
    {
        File.WriteAllText(Path.Combine(_directory, "ReadMe.MD"), "readme content");

        Assert.True(PluginReadme.TryRead(_directory, out var markdown, out _, out _));

        Assert.Equal("readme content", markdown);
    }

    [Fact]
    public void 超过上限的README被跳过并给出原因()
    {
        var path = Path.Combine(_directory, "README.md");
        File.WriteAllText(path, new string('a', (int)PluginReadme.MaxBytes + 1));

        Assert.False(PluginReadme.TryRead(_directory, out var markdown, out _, out var error));

        Assert.Equal(string.Empty, markdown);
        Assert.NotNull(error);
        Assert.Contains("KB", error, StringComparison.Ordinal);
    }

    [Fact]
    public void 目录不存在时返回空()
    {
        var missing = Path.Combine(_directory, "missing");

        Assert.Null(PluginReadme.Find(missing));
        Assert.False(PluginReadme.TryRead(missing, out _, out _, out _));
    }

    [Fact]
    public void 中文界面优先读取本地化README()
    {
        File.WriteAllText(Path.Combine(_directory, "README.md"), "# English");
        File.WriteAllText(Path.Combine(_directory, "README.zh.md"), "# 中文");

        Assert.True(PluginReadme.TryRead(
            _directory, out var markdown, out var path, out var error, CultureInfo.GetCultureInfo("zh-CN")));

        Assert.Equal("# 中文", markdown);
        Assert.EndsWith("README.zh.md", path, StringComparison.Ordinal);
        Assert.Null(error);
    }

    [Fact]
    public void 英文界面优先读取英文README()
    {
        File.WriteAllText(Path.Combine(_directory, "README.md"), "# English");
        File.WriteAllText(Path.Combine(_directory, "README.en.md"), "# English localized");

        Assert.True(PluginReadme.TryRead(
            _directory, out var markdown, out var path, out _, CultureInfo.GetCultureInfo("en-US")));

        Assert.Equal("# English localized", markdown);
        Assert.EndsWith("README.en.md", path, StringComparison.Ordinal);
    }

    [Fact]
    public void 本地化README缺失时回退到默认README()
    {
        File.WriteAllText(Path.Combine(_directory, "README.md"), "# English");

        Assert.True(PluginReadme.TryRead(
            _directory, out var markdown, out var path, out _, CultureInfo.GetCultureInfo("zh-CN")));

        Assert.Equal("# English", markdown);
        Assert.EndsWith("README.md", path, StringComparison.Ordinal);
    }

    [Fact]
    public void 区域化文件名优先于语言文件名且不区分大小写()
    {
        File.WriteAllText(Path.Combine(_directory, "readme.zh.md"), "# 通用中文");
        File.WriteAllText(Path.Combine(_directory, "ReadMe.zh-cn.MD"), "# 简体中文");

        var path = PluginReadme.Find(_directory, CultureInfo.GetCultureInfo("zh-CN"));

        Assert.NotNull(path);
        Assert.Equal("ReadMe.zh-cn.MD", Path.GetFileName(path));
    }

    [Fact]
    public void 本地Markdown链接按当前文档解析并读取()
    {
        var docs = Path.Combine(_directory, "docs");
        var advanced = Path.Combine(docs, "advanced");
        Directory.CreateDirectory(advanced);
        var current = Path.Combine(docs, "guide.md");
        var target = Path.Combine(advanced, "deep.md");
        File.WriteAllText(current, "# Guide");
        File.WriteAllText(target, "# Deep");

        Assert.True(PluginReadme.TryResolveMarkdownLink(new Uri(current), "advanced/deep.md#intro", out var resolved));
        Assert.Equal(Path.GetFullPath(target), resolved);
        Assert.True(PluginReadme.TryReadLinked(_directory, resolved, out var markdown, out var error));
        Assert.Equal("# Deep", markdown);
        Assert.Null(error);

        Assert.True(PluginReadme.TryResolveMarkdownLink(new Uri(current), "advanced\\deep.md", out var windowsPath));
        Assert.Equal(Path.GetFullPath(target), windowsPath);
    }

    [Fact]
    public void 本地Markdown链接不能越出插件目录()
    {
        var plugin = Path.Combine(_directory, "plugin");
        var sibling = Path.Combine(_directory, "plugin2");
        Directory.CreateDirectory(plugin);
        Directory.CreateDirectory(sibling);
        var readme = Path.Combine(plugin, "README.md");
        var outside = Path.Combine(sibling, "secret.md");
        File.WriteAllText(readme, "# Readme");
        File.WriteAllText(outside, "# Secret");

        Assert.True(PluginReadme.TryResolveMarkdownLink(new Uri(readme), "../plugin2/secret.md", out var resolved));
        Assert.Equal(Path.GetFullPath(outside), resolved);
        Assert.False(PluginReadme.TryReadLinked(plugin, resolved, out var markdown, out _));
        Assert.Equal(string.Empty, markdown);
    }

    [Fact]
    public void 非Markdown和非文件链接不拦截()
    {
        var readme = Path.Combine(_directory, "README.md");
        File.WriteAllText(readme, "# Readme");
        var baseUri = new Uri(readme);

        Assert.False(PluginReadme.TryResolveMarkdownLink(baseUri, "https://example.com/docs.md", out _));
        Assert.False(PluginReadme.TryResolveMarkdownLink(baseUri, "mailto:test@example.com", out _));
        Assert.False(PluginReadme.TryResolveMarkdownLink(baseUri, "images/logo.png", out _));
        Assert.False(PluginReadme.TryResolveMarkdownLink(null, "docs/guide.md", out _));
    }

    [Fact]
    public void 链接文档同样受大小上限约束()
    {
        var docs = Path.Combine(_directory, "docs");
        Directory.CreateDirectory(docs);
        var readme = Path.Combine(_directory, "README.md");
        var large = Path.Combine(docs, "large.md");
        File.WriteAllText(readme, "# Readme");
        File.WriteAllText(large, new string('a', (int)PluginReadme.MaxBytes + 1));

        Assert.True(PluginReadme.TryResolveMarkdownLink(new Uri(readme), "docs/large.md", out var resolved));
        Assert.False(PluginReadme.TryReadLinked(_directory, resolved, out var markdown, out var error));
        Assert.Equal(string.Empty, markdown);
        Assert.NotNull(error);
        Assert.Contains("KB", error, StringComparison.Ordinal);
    }
}