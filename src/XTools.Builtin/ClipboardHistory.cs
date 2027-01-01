using System.Globalization;
using XTools.Contracts;
using XTools.Core.Clipboard;
using XTools.Localization;

namespace XTools.Builtin;

/// <summary>
/// 剪贴板历史命令：搜索最近的文本、图片与文件，并把选中项放回剪贴板。
/// The clipboard history command: searches recent text, images, and files, and puts the selected entry back on the clipboard.
/// </summary>
internal sealed class ClipboardHistoryHandler : IResultsCommandHandler, IInputMatcher
{
    public bool CanMatch(LauncherInput input) => HasTrigger(input.Text);

    internal static bool HasTrigger(string text)
    {
        foreach (var prefix in TriggerPrefixes)
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && (text.Length == prefix.Length || char.IsWhiteSpace(text[prefix.Length])))
                return true;
        }
        return false;
    }

    private const string ClearItemId = "__clear_clipboard_history__";
    private const string EmptyItemId = "empty";
    private static readonly string[] TriggerPrefixes = ["clipboard", "剪贴板", "粘贴板", "历史", "cb"];

    private readonly IClipboardHistoryAccessor? _history;

    public ClipboardHistoryHandler(IClipboardHistoryAccessor? history)
    {
        _history = history;
    }

    public Task<IReadOnlyList<CommandResultItem>> QueryAsync(CommandContext context, LauncherInput input)
    {
        var history = _history;
        if (history is null)
        {
            return Task.FromResult<IReadOnlyList<CommandResultItem>>(
            [
                new CommandResultItem
                {
                    Id = "unavailable",
                    Title = Strings.clipboard_unavailable.CurrentValue,
                    Subtitle = Strings.clipboard_unavailable_desc.CurrentValue,
                    Icon = IconSpec.FromEmoji("📋"),
                },
            ]);
        }

        var query = StripTrigger(input.Text.Trim());
        var results = new List<CommandResultItem>();
        foreach (var item in history.Snapshot())
        {
            if (query.Length > 0 && !Matches(item, query))
            {
                continue;
            }

            results.Add(ToResult(item));
            if (results.Count >= 30)
            {
                break;
            }
        }

        if (results.Count == 0)
        {
            results.Add(new CommandResultItem
            {
                Id = EmptyItemId,
                Title = query.Length > 0 ? Strings.clipboard_no_match.CurrentValue : Strings.clipboard_empty.CurrentValue,
                Subtitle = query.Length > 0 ? Strings.clipboard_no_match_desc.CurrentValue : Strings.clipboard_empty_desc.CurrentValue,
                Icon = IconSpec.FromEmoji("📋"),
            });
        }
        else if (query.Length == 0)
        {
            results.Add(new CommandResultItem
            {
                Id = ClearItemId,
                Title = Strings.clipboard_clear_title.CurrentValue,
                Subtitle = Strings.clipboard_clear_desc.CurrentValue,
                Icon = IconSpec.FromEmoji("🗑"),
            });
        }

        return Task.FromResult<IReadOnlyList<CommandResultItem>>(results);
    }

    public async Task<CommandAction> ActivateAsync(CommandContext context, LauncherInput input, string itemId)
    {
        var history = _history;
        if (history is null)
        {
            return new CommandAction.KeepOpen(Strings.clipboard_unavailable_toast.CurrentValue);
        }

        // Activating an empty state refreshes the search without attempting to copy a placeholder.
        if (itemId == EmptyItemId) return new CommandAction.KeepOpen(null);

        if (string.Equals(itemId, ClearItemId, StringComparison.Ordinal))
        {
            try
            {
                Task clearing = Task.CompletedTask;
                await context.Dispatcher.InvokeAsync(() => clearing = history.ClearAsync()).ConfigureAwait(false);
                await clearing.ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new CommandAction.KeepOpen(Strings.clipboard_clear_failed.CurrentValue);
            }
            return new CommandAction.KeepOpen(Strings.clipboard_cleared.CurrentValue);
        }

        var item = history.Snapshot().FirstOrDefault(candidate => string.Equals(candidate.Id, itemId, StringComparison.Ordinal));
        if (item is null)
        {
            return new CommandAction.KeepOpen(Strings.clipboard_entry_missing.CurrentValue);
        }

        var copied = false;
        await context.Dispatcher.InvokeAsync(() => copied = history.Copy(item)).ConfigureAwait(false);
        return copied
            ? new CommandAction.KeepOpen(Strings.clipboard_copied.CurrentValue)
            : new CommandAction.KeepOpen(Strings.clipboard_copy_failed.CurrentValue);
    }

    private static CommandResultItem ToResult(ClipboardHistoryItem item)
    {
        var age = FormatAge(item.CapturedAt);
        return item.Kind switch
        {
            ClipboardHistoryKind.Text => new CommandResultItem
            {
                Id = item.Id,
                Title = item.Title,
                Subtitle = string.Format(CultureInfo.CurrentCulture, Strings.clipboard_kind_text.CurrentValue, age),
                Icon = IconSpec.FromEmoji("📋"),
            },
            ClipboardHistoryKind.Image => new CommandResultItem
            {
                Id = item.Id,
                Title = Strings.clipboard_kind_image.CurrentValue,
                Subtitle = string.Format(CultureInfo.CurrentCulture, Strings.clipboard_kind_image_meta.CurrentValue, age),
                Icon = item.ImagePath is not null && File.Exists(item.ImagePath)
                    ? IconSpec.FromFile(item.ImagePath)
                    : IconSpec.FromEmoji("🖼"),
            },
            _ => new CommandResultItem
            {
                Id = item.Id,
                Title = item.Title,
                Subtitle = string.Format(CultureInfo.CurrentCulture, Strings.clipboard_kind_files.CurrentValue, item.Files.Count, age),
                Icon = GetFileIcon(item.Files),
            },
        };
    }

    private static IconSpec GetFileIcon(IReadOnlyList<string> files)
    {
        foreach (var file in files)
        {
            if (File.Exists(file) || Directory.Exists(file))
            {
                return IconSpec.FromFile(file);
            }
        }

        return IconSpec.FromEmoji("📁");
    }

    private static bool Matches(ClipboardHistoryItem item, string query)
    {
        if (item.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase))
        {
            return true;
        }

        if (item.Text is not null && item.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase))
        {
            return true;
        }

        foreach (var file in item.Files)
        {
            if (Path.GetFileName(file).Contains(query, StringComparison.CurrentCultureIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string StripTrigger(string text)
    {
        foreach (var prefix in TriggerPrefixes)
        {
            if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var isAsciiPrefix = prefix.All(static ch => ch < 128);
            if (isAsciiPrefix && text.Length > prefix.Length && !char.IsWhiteSpace(text[prefix.Length]))
            {
                continue;
            }

            return text[prefix.Length..].Trim();
        }

        return text;
    }

    private static string FormatAge(DateTimeOffset capturedAt)
    {
        var age = DateTimeOffset.Now - capturedAt;
        if (age < TimeSpan.FromMinutes(1))
        {
            return Strings.clipboard_age_now.CurrentValue;
        }

        if (age < TimeSpan.FromHours(1))
        {
            return string.Format(CultureInfo.CurrentCulture, Strings.clipboard_age_minutes.CurrentValue, Math.Max(1, (int)age.TotalMinutes));
        }

        if (age < TimeSpan.FromDays(1))
        {
            return string.Format(CultureInfo.CurrentCulture, Strings.clipboard_age_hours.CurrentValue, Math.Max(1, (int)age.TotalHours));
        }

        if (age < TimeSpan.FromDays(7))
        {
            return string.Format(CultureInfo.CurrentCulture, Strings.clipboard_age_days.CurrentValue, Math.Max(1, (int)age.TotalDays));
        }

        return capturedAt.ToString("MM-dd HH:mm", CultureInfo.CurrentCulture);
    }
}
