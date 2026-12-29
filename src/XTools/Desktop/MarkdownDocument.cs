using System.Diagnostics;
using System.Text.RegularExpressions;
using AwAUI.UI;

namespace XTools.Desktop;

public enum MarkdownBlockKind { Heading, Paragraph, Code, ListItem, Quote, Rule, TableRow }
public enum MarkdownInlineKind { Text, Bold, Code, Link }

public sealed record MarkdownBlock(MarkdownBlockKind Kind, string Text, int Level = 0, string Prefix = "");
public sealed record MarkdownInlineSegment(MarkdownInlineKind Kind, string Text, string? Href = null);

public static class MarkdownDocument
{
    public static IReadOnlyList<MarkdownBlock> Parse(string? markdown)
    {
        var result = new List<MarkdownBlock>();
        if (string.IsNullOrWhiteSpace(markdown)) return result;
        var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var paragraph = new List<string>();
        void Flush()
        {
            if (paragraph.Count == 0) return;
            result.Add(new MarkdownBlock(MarkdownBlockKind.Paragraph, string.Join(" ", paragraph)));
            paragraph.Clear();
        }

        for (int i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                Flush();
                var code = new List<string>();
                for (i++; i < lines.Length && !lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal); i++) code.Add(lines[i]);
                result.Add(new MarkdownBlock(MarkdownBlockKind.Code, string.Join("\n", code)));
                continue;
            }
            if (string.IsNullOrWhiteSpace(trimmed)) { Flush(); continue; }
            if (Regex.IsMatch(trimmed, @"^([-*_])\1{2,}$")) { Flush(); result.Add(new MarkdownBlock(MarkdownBlockKind.Rule, "")); continue; }
            var heading = Regex.Match(trimmed, @"^(#{1,4})\s+(.*)$");
            if (heading.Success) { Flush(); result.Add(new MarkdownBlock(MarkdownBlockKind.Heading, heading.Groups[2].Value.Trim(), heading.Groups[1].Length)); continue; }
            if (trimmed.StartsWith('>')) { Flush(); result.Add(new MarkdownBlock(MarkdownBlockKind.Quote, trimmed.TrimStart('>', ' '))); continue; }
            if (trimmed.StartsWith('|') && trimmed.EndsWith('|'))
            {
                Flush();
                var cells = trimmed.Trim('|').Split('|');
                if (!cells.All(c => Regex.IsMatch(c.Trim(), @"^:?-{3,}:?$"))) result.Add(new MarkdownBlock(MarkdownBlockKind.TableRow, string.Join("\u001f", cells.Select(c => c.Trim()))));
                continue;
            }
            var list = Regex.Match(trimmed, @"^([-+*]|\d+[.)])\s+(.*)$");
            if (list.Success)
            {
                Flush();
                var token = list.Groups[1].Value;
                var prefix = token.Length > 1 ? token : "•";
                var content = list.Groups[2].Value;
                if (content.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase)) { prefix = "☑"; content = content[4..]; }
                else if (content.StartsWith("[ ] ")) { prefix = "☐"; content = content[4..]; }
                result.Add(new MarkdownBlock(MarkdownBlockKind.ListItem, content, 0, prefix));
                continue;
            }
            paragraph.Add(trimmed);
        }
        Flush();
        return result;
    }

    public static IReadOnlyList<MarkdownInlineSegment> Inline(string text)
    {
        var result = new List<MarkdownInlineSegment>();
        foreach (var part in Regex.Split(text, @"(\*\*[^*]+\*\*|`[^`]+`|\[[^\]]+\]\([^)]+\))"))
        {
            if (string.IsNullOrEmpty(part)) continue;
            if (part.StartsWith("**", StringComparison.Ordinal) && part.EndsWith("**", StringComparison.Ordinal)) result.Add(new(MarkdownInlineKind.Bold, part[2..^2]));
            else if (part.StartsWith('`') && part.EndsWith('`') && part.Length >= 2) result.Add(new(MarkdownInlineKind.Code, part[1..^1]));
            else
            {
                var link = Regex.Match(part, @"^\[([^\]]+)\]\(([^)]+)\)$");
                if (link.Success) result.Add(new(MarkdownInlineKind.Link, link.Groups[1].Value, link.Groups[2].Value.Trim()));
                else result.Add(new(MarkdownInlineKind.Text, part));
            }
        }
        return result;
    }

    public static void OpenLink(string? target)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(target) || target.Contains(' ')) return;
            if (Uri.TryCreate(target, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch { }
    }

    public static ImageSource? ResolveImage(string? baseDirectory, string text)
    {
        var match = Regex.Match(text, @"^!\[[^\]]*\]\(([^)]+)\)$");
        if (!match.Success) return null;
        var target = match.Groups[1].Value.Trim();
        if (target.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)) return target;
        if (!Path.IsPathRooted(target) && !string.IsNullOrWhiteSpace(baseDirectory)) target = Path.Combine(baseDirectory, target);
        return File.Exists(target) ? ImageSource.FromFile(target) : null;
    }
}
