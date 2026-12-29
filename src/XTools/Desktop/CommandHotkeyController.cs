using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Core.Plugins;
using XTools.Core.Search;
using XTools.Core.Settings;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Desktop;

internal sealed class CommandHotkeyController(
    PluginManager plugins, MainViewModel model, LauncherLayoutController layouts,
    Action show, ILogger<HotkeyService> logger) : IDisposable
{
    internal HotkeyService Service { get; } = new(logger);

    internal void Start(Func<string, bool> capture)
    {
        Service.Capture = capture;
        Service.CommandPressed += OnCommandHotkey;
    }

    public void Dispose()
    {
        Service.CommandPressed -= OnCommandHotkey;
        Service.Capture = null;
        Service.Dispose();
    }

    internal void Synchronize(AppSettings settings) =>
        Service.Synchronize(ResolveBindings(plugins.Commands, settings.CommandHotkeys));

    internal static IReadOnlyDictionary<string, string> ResolveBindings(
        IEnumerable<CommandEntry> commands, IReadOnlyDictionary<string, string> overrides)
    {
        var bindings = new Dictionary<string, string>(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in commands.OrderByDescending(e => overrides.ContainsKey(e.Key)).ThenBy(e => e.Key, StringComparer.Ordinal))
        {
            var gesture = overrides.GetValueOrDefault(entry.Key, entry.Hotkey ?? "");
            if (string.IsNullOrWhiteSpace(gesture)) continue;
            if (HotkeyGesture.TryParse(gesture, out var hotkey, out _) && hotkey is not null) gesture = hotkey.Normalized;
            if (used.Add(gesture)) bindings[entry.Key] = gesture;
        }
        return bindings;
    }

    private async void OnCommandHotkey(string key)
    {
        try
        {
            var entry = plugins.Commands.FirstOrDefault(command => command.Key == key);
            if (entry is null || !Service.IsActive(key)) return;
            if (layouts.Current is not null) await layouts.CloseAsync(restoreText: false, refresh: false, forced: true).ConfigureAwait(true);
            if (entry.ReturnType != CommandReturnType.Action) show();
            await model.ActivateHotkeyAsync(entry).ConfigureAwait(true);
        }
        catch (Exception ex) { logger.LogError(ex, "Command hotkey failed for {Key}", key); }
    }
}
