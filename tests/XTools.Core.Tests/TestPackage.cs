using System.Text.Json;
using XTools.Contracts;

namespace XTools.Core.Tests;

internal static class TestPackage
{
    public static string Write(string directory, string version = "1.0.0", string id = "sample",
        string name = "Sample", string commandId = "run", string returnType = "action")
    {
        Directory.CreateDirectory(directory);
        File.Copy(typeof(PackagePlugin).Assembly.Location, Path.Combine(directory, "sample.dll"), overwrite: true);
        var manifest = new
        {
            schemaVersion = 1,
            contractVersion = ContractVersion.Current,
            id,
            name,
            version,
            entryAssembly = "sample.dll",
            entryType = typeof(PackagePlugin).FullName,
            tags = new[] { "utilities", "test" },
            commands = new[]
            {
                new
                {
                    id = commandId,
                    name = $"Run {version}",
                    returnType,
                    match = new { inputTypes = new[] { "text" }, keywords = new[] { "sample" } },
                },
            },
        };
        File.WriteAllText(Path.Combine(directory, "plugin.json"), JsonSerializer.Serialize(manifest));
        return directory;
    }
}

// Loaded from a copy of this assembly by the real plugin host.
public sealed class PackagePlugin : IPlugin, IActionCommandHandler
{
    public Task InitializeAsync(IPluginContext context, CancellationToken token) => Task.CompletedTask;

    public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() =>
        new Dictionary<string, ICommandHandler> { ["run"] = this };

    public Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input) =>
        Task.FromResult<CommandAction>(new CommandAction.CopyText(input.Text));

    public Task<CommandAction> ExecuteHotkeyAsync(CommandContext context, LauncherInput input) =>
        Task.FromResult<CommandAction>(new CommandAction.CopyText("hotkey:" + input.Text));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
