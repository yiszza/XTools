using System.Diagnostics;
using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Localization;

namespace XTools.Platform;

/// <summary>启动器窗口尺寸常量与收尾动作的安全分发。</summary>
public static class WindowService
{
    // 完整窗口尺寸，单位为 DIP。工作区小于最小尺寸时以工作区为准。
    // Whole-window limits in DIP. A smaller work area takes priority over the minimum.
    internal const float MinWidth = 760;
    internal const float MaxWidth = 1100;
    internal const float MinHeight = 184;
    internal const float MaxListHeight = 624;
    internal const float MaxPluginHeight = 1024;

    internal static AwAUI.Size FitLauncher(AwAUI.Size desired, AwAUI.Size workArea, bool plugin)
    {
        static float Fit(float value, float available, float min, float max, float margin)
        {
            if (!float.IsFinite(available) || available <= 0) return min;
            var limit = Math.Min(available, Math.Clamp(available - margin, min, max));
            var requested = float.IsFinite(value) ? MathF.Ceiling(value) : min;
            return Math.Min(limit, Math.Max(min, requested));
        }

        return new AwAUI.Size(
            Fit(desired.Width, workArea.Width, MinWidth, MaxWidth, 80),
            Fit(desired.Height, workArea.Height, MinHeight, plugin ? MaxPluginHeight : MaxListHeight, plugin ? 56 : 0));
    }

    internal static async Task DispatchAsync(CommandAction? action, Action hide, Action<string> toast,
        nint target, Func<bool> canSendPaste, ILogger logger)
    {
        switch (action)
        {
            case null:
            case CommandAction.Hide:
                hide();
                break;

            case CommandAction.KeepOpen keepOpen:
                if (!string.IsNullOrEmpty(keepOpen.Toast))
                {
                    toast(keepOpen.Toast);
                }

                break;

            case CommandAction.CopyText copy:
                if (Win32.SetClipboardText(copy.Text))
                {
                    toast(Strings.toast_copied.CurrentValue);
                }
                else
                {
                    toast(Strings.toast_copy_failed.CurrentValue);
                }

                break;

            case CommandAction.PasteText paste:
                if (target == 0 || !Win32.IsWindow(target) || !Win32.SetClipboardText(paste.Text))
                {
                    toast(Strings.toast_copy_failed.CurrentValue);
                    break;
                }

                var sequence = Win32.GetClipboardSequenceNumber();
                hide();
                await Task.Delay(120).ConfigureAwait(true);
                if (canSendPaste() && Win32.GetClipboardText() == paste.Text &&
                    CanPaste(target, Win32.GetForegroundWindow(), sequence, Win32.GetClipboardSequenceNumber()))
                {
                    Win32.SendPasteShortcut();
                }
                break;

            case CommandAction.OpenUrl openUrl:
                if (!IsWebUrl(openUrl.Url))
                {
                    toast(Strings.toast_invalid_web_url.CurrentValue);
                    break;
                }
                OpenShell(openUrl.Url, logger, toast);
                hide();
                break;

            case CommandAction.OpenPath openPath:
                if (!TryResolveLocalPath(openPath.Path, out var localPath))
                {
                    toast(Strings.toast_invalid_path.CurrentValue);
                    break;
                }

                OpenShell(localPath, logger, toast);
                hide();
                break;

            case CommandAction.ShowInFolder showInFolder:
                if (!Win32.ShowInFolder(showInFolder.Path))
                {
                    logger.LogWarning("定位文件失败：{Path}", showInFolder.Path);
                }

                hide();
                break;
        }
    }

    internal static bool CanPaste(nint target, nint foreground, uint sequence, uint currentSequence) =>
        target != 0 && target == foreground && sequence != 0 && sequence == currentSequence;

    internal static bool IsWebUrl(string? target) =>
        Uri.TryCreate(target, UriKind.Absolute, out var uri) &&
        uri.Scheme is "https" or "http" && uri.Host.Length > 0 &&
        uri.IsWellFormedOriginalString();

    internal static bool TryResolveLocalPath(string? target, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(target))
        {
            return false;
        }

        var trimmed = target.Trim();
        // 拒绝任何 URI 协议（包括 file://、ms-msdt: 等），只允许已存在的本地文件或目录路径。
        // Reject URI schemes (including file:// and ms-msdt:) and allow only existing local file or folder paths.
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (!uri.IsFile || trimmed.StartsWith("file:", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (!Path.IsPathFullyQualified(trimmed))
        {
            return false;
        }

        try
        {
            var resolved = Path.GetFullPath(trimmed);
            if (!File.Exists(resolved) && !Directory.Exists(resolved))
            {
                return false;
            }

            fullPath = resolved;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static void OpenShell(string target, ILogger logger, Action<string> toast)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "打开目标失败：{Target}", target);
            toast(string.Format(Strings.toast_open_failed.CurrentValue, ex.Message));
        }
    }

}
