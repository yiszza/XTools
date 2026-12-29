using XTools.Platform;
using XTools.Desktop;

namespace XTools.Desktop.Views.Components;

public partial class MarkdownView
{
    private string? _cachedMarkdown;
    private IReadOnlyList<MarkdownBlock> _blocks = [];

    private IReadOnlyList<MarkdownBlock> Blocks
    {
        get
        {
            if (!string.Equals(_cachedMarkdown, Markdown, StringComparison.Ordinal))
            {
                _cachedMarkdown = Markdown;
                _blocks = MarkdownDocument.Parse(Markdown);
            }
            return _blocks;
        }
    }

    private static string HeadingClass(int level) => level switch { 1 => "md-h1", 2 => "md-h2", 3 => "md-h3", _ => "md-h4" };
    private static string InlineClass(MarkdownInlineKind kind) => kind switch
    {
        MarkdownInlineKind.Bold => "md-bold",
        MarkdownInlineKind.Code => "md-inline-code",
        MarkdownInlineKind.Link => "md-link",
        _ => "",
    };
}
