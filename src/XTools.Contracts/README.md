<!-- markdownlint-disable -->
# XTools.Contracts

Build plugins for [XTools](https://github.com/yiszza/XTools), a Windows x64 desktop launcher. This package provides the interfaces and data types that plugins use to handle commands, return search results, and display AwAUI layouts. UI contract version: **2.0.0**.

## Create a plugin

Install the .NET 11 SDK and open PowerShell in a working directory of your choice. Create a standalone class library and add the contracts (or reference `src/XTools.Contracts/XTools.Contracts.csproj` directly from a source checkout of this repository until 2.0.0 is published to NuGet).

```powershell
dotnet new classlib -n HelloPlugin -f net11.0
Set-Location HelloPlugin
dotnet add package XTools.Contracts --version 2.0.0
```

Replace `Class1.cs` with the following code. When the user runs the command, XTools copies a greeting to the clipboard.

```csharp
using XTools.Contracts;

namespace HelloPlugin;

public sealed class GreetingPlugin : IPlugin, IActionCommandHandler
{
    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken)
        => Task.CompletedTask;

    public IReadOnlyDictionary<string, ICommandHandler> GetHandlers()
        => new Dictionary<string, ICommandHandler> { ["greet"] = this };

    public Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input)
        => Task.FromResult<CommandAction>(new CommandAction.CopyText("Hello from XTools!"));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
```

Save this manifest as `plugin.json` beside the project file. The command ID must match the key in `GetHandlers()`. Set `contractVersion` to the contract used at build time. XTools requires major **2**. The JSON format (`schemaVersion`) and your release (`version`) have independent versions.

The major check allows later v2 releases. If your plugin needs a newer host API or UI runtime, set `minHostVersion` to the first XTools release that supports it. Test the packaged DLL on that release. `ContractVersion.Current` is a compile-time constant. Use `IPluginContext.HostVersion` for the running host version.

```json
{
  "schemaVersion": 1,
  "contractVersion": "2.0.0",
  "id": "hello-plugin",
  "name": "Hello Plugin",
  "description": "Copy a greeting to the clipboard.",
  "version": "1.0.0",
  "entryAssembly": "HelloPlugin.dll",
  "entryType": "HelloPlugin.GreetingPlugin",
  "commands": [
    {
      "id": "greet",
      "name": "Copy greeting",
      "description": "Copy a greeting to the clipboard.",
      "returnType": "action",
      "match": { "inputTypes": ["text"], "keywords": ["greet"] }
    }
  ]
}
```

## Build and install

XTools supplies `XTools.Contracts.dll`, all `AwAUI*.dll` and `AwA.Arc*.dll` assemblies at runtime from its default load context. Leave those assemblies out of the plugin folder even if they appear in your build output. For this example, you only need three files.

```powershell
$ErrorActionPreference = 'Stop'
dotnet build .\HelloPlugin.csproj -c Release
if ($LASTEXITCODE -ne 0) { throw 'HelloPlugin build failed' }
$package = Join-Path $PWD ('artifacts\hello-plugin-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $package | Out-Null
Copy-Item plugin.json, bin/Release/net11.0/HelloPlugin.dll, bin/Release/net11.0/HelloPlugin.deps.json -Destination $package
$package
```

In XTools, open **Settings → Installed extensions → Install from folder** and select the folder printed above. Search for `greet`, run **Copy greeting**, and paste into a text editor. You should see `Hello from XTools!`.

## Choose a command handler

| Interface | Use it to |
| --- | --- |
| `IActionCommandHandler` | Return a host action such as copying text or opening a URL. |
| `IResultsCommandHandler` | Return a list of results and handle the user's selection. |
| `IUiCommandHandler` | Create an AwAUI layout inside the launcher. |
| `IPlugin.GetSettingsPage()` | Return an optional settings layout shown on the plugin's settings tab. |

## Result lists

Each query owns its result list. Leave it unchanged after returning. Pass `context.CancellationToken` to asynchronous work. The host cancels the token even on success, and callbacks may complete later. Give each `CommandResultItem` a title and a stable, nonempty ID unique within the batch. Keep the ID when the title, subtitle or icon changes. In `ActivateAsync`, use the supplied `itemId` to look up the current record and confirm it is still available.

## Launcher layouts (contract v2)

Return a fresh `ILayout` from `IUiCommandHandler.CreateLayout`. `Root` is an `AwAUI.UI.Node` (for example a `Div` or a custom `Component`).

- Use `LayoutBuilder.CreatePanel`, `CreateCard`, `CreateTitle`, `CreateBody` and `CreateButton` for common panels. They apply the host's shared `.xt-contract-*` CSS classes rather than inline styles.
- For interactive or frequently updated layouts, override `BuildNode()` to return a fresh plain node tree and raise `LayoutInvalidated` when state changes (the host renders it inside `PluginLayoutHost`), or make `Root` a custom `Component` subclass and call `Invalidate()` on it. Preferring `BuildNode()` with plain element roots avoids caching plugin `Component` types in the host window across hot reloads, helping old plugin `AssemblyLoadContext`s get collected.
- Use `ILayoutContext.ResolveThemeColor("--xt-accent-ink", fallback)` (default implementation returns `fallback`) to read host CSS theme tokens for dynamically generated SVG/image fills without depending on a mounted `Component.Root`.
- Apply asynchronous updates through `ILayoutContext.Dispatcher` (or post back to the UI context captured on mount). Check `CancellationToken` inside callbacks.
- Give long content a scrollable container and set reusable styles with `Class` instead of repeating inline `Style` strings.

See the [plugin development guide](https://github.com/yiszza/XTools/blob/master/xtools-plugins-dev.md) for input matching, storage, settings pages, localization, and distribution.
