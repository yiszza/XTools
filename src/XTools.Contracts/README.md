# XTools.Contracts

Build plugins for [XTools](https://github.com/yiszza/XTools), a Windows x64 desktop launcher. This package provides the interfaces and data types that plugins use to handle commands, return search results, and display Avalonia views.

## Create a plugin

Install the .NET 11 SDK and open PowerShell in a working directory of your choice. Create a standalone class library and add the contracts from NuGet.

```powershell
dotnet new classlib -n HelloPlugin -f net11.0
Set-Location HelloPlugin
dotnet add package XTools.Contracts --version 1.0.1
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

Save this manifest as `plugin.json` beside the project file. The command ID must match the key in `GetHandlers()`. Set `contractVersion` to the package version used to build the plugin. XTools checks the major version. Set `version` independently for your plugin release.

```json
{
  "schemaVersion": 1,
  "contractVersion": "1.0.1",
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

XTools supplies `XTools.Contracts.dll` and Avalonia at runtime. Leave those assemblies out of the plugin folder. For this example, you only need three files.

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
| `IUiCommandHandler` | Create an Avalonia layout inside the launcher. |

## Launcher layouts

Return a fresh `ILayout` from `IUiCommandHandler.CreateLayout`. Supply an unattached Avalonia control through `Root`. XTools measures the control when it opens, keeps the window width stable and adjusts the height as content changes.

Apply asynchronous updates on the UI thread through `ILayoutContext.Dispatcher`. Give long content a `ScrollViewer` so users can reach it when the panel reaches the [launcher size limits](https://github.com/yiszza/XTools/blob/master/xtools-plugins-dev.md#how-the-launcher-sizes-a-panel).

See the [plugin development guide](https://github.com/yiszza/XTools/blob/master/xtools-plugins-dev.md) for input matching, storage, settings pages, localization, and distribution.
