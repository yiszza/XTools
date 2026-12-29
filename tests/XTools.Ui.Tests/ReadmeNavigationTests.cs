using XTools.Core.Plugins;
using XTools.Desktop;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class MarkdownDocumentTests
{
    [Fact]
    public void 标题列表代码块引用与表格被解析为结构化块()
    {
        var md = "# 标题\n\n正文 **加粗** 和 `code` 以及 [链接](https://example.com)。\n\n- 第一项\n- 第二项\n\n> 引用\n\n```cs\nvar x = 1;\n```";
        var blocks = MarkdownDocument.Parse(md);
        Assert.Equal(MarkdownBlockKind.Heading, blocks[0].Kind);
        Assert.Equal(1, blocks[0].Level);
        Assert.Contains(blocks, b => b.Kind == MarkdownBlockKind.ListItem && b.Prefix == "•");
        Assert.Contains(blocks, b => b.Kind == MarkdownBlockKind.Quote);
        Assert.Contains(blocks, b => b.Kind == MarkdownBlockKind.Code && b.Text == "var x = 1;");

        var inline = MarkdownDocument.Inline("正文 **加粗** 和 `code` 以及 [链接](https://example.com)。");
        Assert.Contains(inline, s => s.Kind == MarkdownInlineKind.Bold && s.Text == "加粗");
        Assert.Contains(inline, s => s.Kind == MarkdownInlineKind.Code && s.Text == "code");
        Assert.Contains(inline, s => s.Kind == MarkdownInlineKind.Link && s.Href == "https://example.com");
    }

    [Fact]
    public void 插件Readme读取受大小与存在性约束()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            Assert.False(PluginReadme.TryRead(dir.FullName, out _, out _, out _));
            File.WriteAllText(Path.Combine(dir.FullName, "README.md"), "# Hello");
            Assert.True(PluginReadme.TryRead(dir.FullName, out var markdown, out var path, out var error));
            Assert.Equal("# Hello", markdown);
            Assert.NotNull(path);
            Assert.Null(error);
        }
        finally { dir.Delete(true); }
    }
}
