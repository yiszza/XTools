using XTools.Core.Plugins;
using AwAUI.Imaging;
using AwAUI.UI;
using XTools.Core.Manifest;

namespace XTools.Desktop;

internal sealed partial class LauncherApplication
{
    private static Element? Find(Element node, string id)
    {
        if (node.Id == id) return node;
        foreach (var child in node.Children)
            if (Find(child, id) is { } match) return match;
        return null;
    }

    private async Task CaptureAsync(string output)
    {
        var query = Environment.GetEnvironmentVariable("XTOOLS_UI_QUERY") ?? "";
        if (query.StartsWith("hotswap:", StringComparison.Ordinal))
        {
            await RunHotSwapSmokeAsync(query[8..], output);
            return;
        }
        var pluginFolder = Environment.GetEnvironmentVariable("XTOOLS_CAPTURE_PLUGIN");
        if (!string.IsNullOrWhiteSpace(pluginFolder))
        {
            var install = await Plugins.InstallLocalAsync(pluginFolder);
            await File.WriteAllTextAsync(output + ".install.txt", install.Message);
            if (!install.Success) throw new InvalidOperationException("Probe install failed: " + install.Message);
            Model.RefreshLocalization();
        }

        Window target;
        if (query.StartsWith("settings:", StringComparison.Ordinal))
        {
            OpenSettings();
            target = _preferences!;
            target.Host!.RunFrame();
            if (query == "settings:custom")
            {
                var custom = Find(target.Host.Root.RootElement, "custom-accent") ?? throw new InvalidOperationException("Custom accent button missing");
                target.Host.Root.Input.DispatchClick(custom);
            }
            else
            {
                var item = Find(target.Host.Root.RootElement, "nav-" + query[9..]) ?? throw new ArgumentException(query);
                target.Host.Root.Input.DispatchClick(item);
                // Mount the selected page before waiting for any asynchronous loads.
                target.Host.RunFrame();
                if (query == "settings:extensions")
                {
                    var start = Environment.TickCount64;
                    while (FindFirstByClass(target.Host.Root.RootElement, "xt-busy-bar") is not null)
                    {
                        if (Environment.TickCount64 - start >= 5000)
                            throw new TimeoutException("The installed extensions page did not finish loading.");
                        await Task.Delay(30);
                        target.Host.RunFrame();
                    }
                }
            }
        }
        else if (query == "plugin-settings")
        {
            var info = Plugins.GetPluginInfos().FirstOrDefault(i => i.HasSettings) ?? throw new InvalidOperationException("No configurable plugin");
            OpenSettings("plugin/" + info.Id);
            target = _preferences!;
        }
        else if (query == "plugin-detail")
        {
            var row = Plugins.GetPluginInfos().First(i => i.Id.Length > 0);
            OpenSettings();
            var vmRow = new ViewModels.PluginRowViewModel(row, Icons);
            Dialogs.OpenPluginDetailsWindow(vmRow);
            target = Dialogs["details:" + row.Id];
        }
        else if (query == "install-preview")
        {
            OpenSettings();
            var row = Plugins.GetPluginInfos().First(i => i.Id.Length > 0);
            _ = Dialogs.ShowInstallLocalDialogAsync(Plugins.InspectLocalInstall(row.InstallDirectory), row.InstallDirectory, _preferences);
            await Task.Delay(300);
            target = Dialogs.LastModalWindow!;
        }
        else if (query == "readme")
        {
            var info = Plugins.GetPluginInfos().First(i => PluginReadme.Find(i.InstallDirectory) is not null);
            Dialogs.OpenReadmeWindow(info.Name, info.InstallDirectory);
            target = Dialogs["readme:" + Path.GetFullPath(info.InstallDirectory)];
        }
        else if (query.StartsWith("layout:", StringComparison.Ordinal))
        {
            Show(false);
            var key = query[7..];
            var entry = Plugins.Commands.FirstOrDefault(c => c.CommandId == key || c.Key == key || c.Match.Keywords.Contains(key, StringComparer.OrdinalIgnoreCase));
            if (entry is null) throw new InvalidOperationException("Command not found: " + key + " available: " + string.Join(",", Plugins.Commands.Select(c => c.Key)));
            var layoutFile = Environment.GetEnvironmentVariable("XTOOLS_UI_LAYOUT_FILE");
            if (!string.IsNullOrWhiteSpace(layoutFile) && File.Exists(layoutFile))
                await Model.AddPastedInputAsync(XTools.Contracts.LauncherInput.FromFiles(string.Empty, [new XTools.Contracts.FileItem(layoutFile, false)]));
            var layoutInput = Environment.GetEnvironmentVariable("XTOOLS_UI_LAYOUT_INPUT");
            if (layoutInput is not null) Model.QueryText = layoutInput;
            await Model.ActivateCommandAsync(entry);
            target = _launcher;
        }
        else if (query == "welcome") { Welcome(); target = _welcome!; }
        else
        {
            Show(false);
            target = _launcher;
            target.Host!.RunFrame();
            _view.FocusSearch();
            if (query.Length > 0) target.Host.Root.Input.DispatchTextInput(query);
        }
        await Task.Delay(1800);
        target.Host!.RunFrame();
        target.Host.RunFrame();
        using var shot = target.Host!.CaptureSnapshot(1) ?? throw new InvalidOperationException("No frame");
        PngCodec.Save(shot, output);
        Quit();
    }
}
