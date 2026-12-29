# Developing XTools plugins

[User guide](README.md) · [Contributor guide](AGENT.md) · [XTools.Contracts on NuGet](https://www.nuget.org/packages/XTools.Contracts/)

This guide builds **Quick Note**, a plugin that copies a saved line of text. The same command works from search and from a global hotkey. Its settings page lets the user edit the line without rebuilding the plugin.

- [Build and install Quick Note](#build-and-install-quick-note)
- [Internationalization with Echoes](#internationalization-with-echoes)
- [Settings pages](#settings-pages)
- [Command hotkeys](#command-hotkeys)
- [Manifest reference](#manifest-reference)
- [Matching and command handlers](#matching-and-command-handlers)
- [Launcher layouts](#launcher-layouts)
- [Lifecycle and distribution](#lifecycle-and-distribution)
- [Submit a plugin to the official store](#submit-a-plugin-to-the-official-store)
- [Troubleshooting](#troubleshooting)
- [Publisher script](tools/publish-plugin.ps1)

## Build and install Quick Note

Use the .NET 11 SDK and PowerShell on Windows x64. Install XTools to test the finished plugin. NuGet supplies the development libraries, so you can build Quick Note without checking out the XTools repository.

### Create a standalone project

Open PowerShell in a folder outside the XTools source tree. Create the project directory and keep this session open for the build steps.

```powershell
New-Item -ItemType Directory -Path .\QuickNote | Out-Null
Set-Location .\QuickNote
New-Item -ItemType Directory -Path .\Translations | Out-Null
```

Save the next five files as UTF-8. The project file declares all NuGet dependencies. If you already have a .NET 11 class library, you can add the contracts with `dotnet add package XTools.Contracts --version 2.0.0` and use the package settings below. Until version 2.0.0 is published to NuGet, reference `src/XTools.Contracts/XTools.Contracts.csproj` from a checkout of this repository instead of the `XTools.Contracts` package.

### QuickNote.csproj

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <EnableDynamicLoading>true</EnableDynamicLoading>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="XTools.Contracts" Version="2.0.0" ExcludeAssets="runtime" PrivateAssets="all" />
    <PackageReference Include="AwAUI.UI" Version="0.3.25" ExcludeAssets="runtime" PrivateAssets="all" />
    <PackageReference Include="Echoes" Version="0.5.0" ExcludeAssets="runtime" PrivateAssets="all" />
    <PackageReference Include="Echoes.Generator" Version="0.5.0" ExcludeAssets="runtime" PrivateAssets="all" />
    <EmbeddedResource Include="Translations\*.toml" />
    <AdditionalFiles Include="Translations\quick-note.toml" />
    <None Update="plugin.json" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

The project name sets the entry assembly name to `QuickNote.dll`. XTools supplies `XTools.Contracts`, `AwAUI*`, `AwA.Arc*` and Echoes at runtime from its default load context. `ExcludeAssets="runtime"` keeps their runtime assets out of the plugin output. `PrivateAssets="all"` keeps the references private to this project. `Echoes.Generator` runs during the build. Plugins target **contract v2 (`2.0.0`)**; the host rejects manifests whose `contractVersion` has a different major version.

For a simple action that uses neither controls nor translations, keep only the `XTools.Contracts` package reference and omit the translation resources and files. See the [minimal greeting plugin](https://www.nuget.org/packages/XTools.Contracts/).

### plugin.json

Quick Note targets `contractVersion: 2.0.0`. The manifest format uses `schemaVersion: 1`. The plugin’s own `version` starts at `1.0.0`. These three values evolve independently.

A matching contract major allows installation on a host with an earlier v2 feature set. When a new API, UI runtime or host behavior is essential, declare the earliest tested XTools release in `minHostVersion`. For optional features, keep a working path using only the oldest supported API. A default interface implementation helps older plugins on a newer host. A new plugin can still fail to load on an older host if its types depend on newer APIs.

Use `IPluginContext.HostVersion` for the running host. `ContractVersion.Current` is compiled into your plugin. The install preview also inspects direct references to `XTools.Contracts` and `AwAUI.UI` in the entry DLL. Editing a manifest cannot retarget a binary. Test the packaged DLL on both your minimum and current hosts, including private dependencies and layout rendering.

```json
{
  "schemaVersion": 1,
  "contractVersion": "2.0.0",
  "id": "quick-note",
  "name": "Quick Note",
  "description": "Copy a line of text configured in Settings.",
  "tags": ["Clipboard", "Text"],
  "locales": {
    "zh": {
      "name": "快捷便签",
      "description": "复制在设置中保存的一行文字。",
      "tags": ["剪贴板", "文本"]
    }
  },
  "version": "1.0.0",
  "entryAssembly": "QuickNote.dll",
  "entryType": "QuickNote.NotePlugin",
  "commands": [
    {
      "id": "copy",
      "name": "Copy my note",
      "description": "Copy the saved note to the clipboard.",
      "locales": {
        "zh": {
          "name": "复制便签",
          "description": "把保存的便签复制到剪贴板。",
          "keywords": ["常用语", "短句", "快捷文本", "模板", "摘录"]
        }
      },
      "returnType": "action",
      "hotkey": "Ctrl+Alt+Shift+N",
      "match": {
        "inputTypes": ["text"],
        "keywords": ["qnote", "note", "snippet", "phrase", "template"]
      }
    }
  ]
}
```

### Translations/quick-note.toml

Define every key in English in the unsuffixed file. The generator reads this file to create `QuickNote.Localization.Strings`.

```toml
[echoes_config]
generated_class_name = "Strings"
generated_namespace = "QuickNote.Localization"

[translations]
editor_label = "Text to copy"
save = "Save"
empty_note = "Enter a line of text."
saved = "Saved"
default_note = "Follow up tomorrow"
```

### Translations/quick-note_zh.toml

Put only translated keys in the localized file. The sample leaves `default_note` out to demonstrate English fallback before the first save.

```toml
editor_label = "要复制的文字"
save = "保存"
empty_note = "请输入一行文字。"
saved = "已保存"
```

### NotePlugin.cs

```csharp
using System.Globalization;
using AwAUI.UI;
using Echoes;
using QuickNote.Localization;
using XTools.Contracts;

namespace QuickNote;

public sealed class NotePlugin : IPlugin, IActionCommandHandler
{
    private const string StorageKey = "note";
    private static string DefaultNote => Strings.default_note.CurrentValue;
    private IPluginStorage _storage = null!;

    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _storage = context.Storage;
        return Task.CompletedTask;
    }

    public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() =>
        new Dictionary<string, ICommandHandler> { ["copy"] = this };

    public ILayout? GetSettingsPage() => new NoteSettings(_storage);

    public Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input) =>
        Task.FromResult<CommandAction>(
            new CommandAction.CopyText(_storage.Get(StorageKey) ?? DefaultNote));

    public bool PreserveLauncherOnHotkey => true;

    public Task<CommandAction> ExecuteHotkeyAsync(CommandContext context, LauncherInput input)
    {
        context.Plugin.Log.Debug("Quick Note activated by hotkey");
        return ExecuteAsync(context, input);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class NoteSettings(IPluginStorage storage) : ILayout
    {
        private readonly NoteSettingsRoot _root = new(storage);
        public Node Root => _root;
        public string? SearchBoxPlaceholder => null;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class NoteSettingsRoot(IPluginStorage storage) : Component
    {
        private string _text = storage.Get(StorageKey) ?? DefaultNote;
        private string? _status;

        protected override void OnMount()
        {
            base.OnMount();
            TranslationProvider.OnCultureChanged += OnCultureChanged;
        }

        protected override void OnUnmount()
        {
            TranslationProvider.OnCultureChanged -= OnCultureChanged;
            base.OnUnmount();
        }

        private void OnCultureChanged(object? sender, CultureInfo e) => Invalidate();

        private void Save()
        {
            var text = _text.Trim();
            if (text.Length == 0)
            {
                _status = Strings.empty_note.CurrentValue;
            }
            else
            {
                storage.Set(StorageKey, text);
                _status = Strings.saved.CurrentValue;
            }
            Invalidate();
        }

        protected override Node Build()
        {
            var panel = LayoutBuilder.CreatePanel();
            panel.Children.Add(new Text(Strings.editor_label.CurrentValue) { Class = "xt-contract-title" });
            panel.Children.Add(new AwAUI.UI.Input
            {
                Value = _text, Class = "xt-input",
                OnInput = e => _text = e.Value,
                AriaLabel = Strings.editor_label.CurrentValue,
            });
            panel.Children.Add(LayoutBuilder.CreateButton(Strings.save.CurrentValue, Save));
            if (_status is not null)
                panel.Children.Add(new Text(_status) { Class = "xt-contract-body" });
            return LayoutBuilder.CreateCard(panel);
        }
    }
}
```

### Package the example

Run these commands from `QuickNote`. NuGet restores the packages listed in `QuickNote.csproj`. The script copies the three files XTools needs into a new folder and prints its full path.

```powershell
$ErrorActionPreference = 'Stop'
dotnet restore .\QuickNote.csproj
if ($LASTEXITCODE -ne 0) { throw 'NuGet restore failed' }
dotnet build .\QuickNote.csproj -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Quick Note build failed' }
$build = '.\bin\Release\net11.0'
$package = Join-Path $PWD ('artifacts\quick-note-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $package | Out-Null
'plugin.json', 'QuickNote.dll', 'QuickNote.deps.json' | ForEach-Object {
    Copy-Item -LiteralPath (Join-Path $build $_) -Destination $package
}
$package
```

Quick Note embeds its translations in `QuickNote.dll`. Leave `XTools.Contracts.dll`, all `AwAUI*.dll`, `AwA.Arc*.dll`, Echoes and the generator out of the installation folder. If your plugin uses private runtime dependencies, include those files as described under [Lifecycle and distribution](#lifecycle-and-distribution).

### Verify the installed plugin

1. Open **Settings → Installed extensions → Install from folder**. Select the printed folder and confirm the name and version.
2. Open **Quick Note → Settings**. Enter `Review the draft`, click **Save**, leave the details page and reopen it. The editor should still contain that line.
3. Search for `qnote`, select **Copy my note** and press **Enter**. Paste into a scratch editor. The clipboard should contain `Review the draft`.
4. With the launcher hidden, press **Ctrl+Alt+Shift+N** and paste again. The same text should be available without the launcher opening. This replaces the current clipboard contents.
5. In **Global hotkeys**, change the binding, remove it, then restore its default. Check the effective shortcut after each change. If Windows rejects the default, assign a free combination.
6. Reload the plugin and check the saved text again. Rebuilding the source does not update the installed copy. Reinstall the rebuilt package to test code changes.
7. Follow the [localization checks](#verify-language-switching) to verify both the manifest and the settings page.

## Internationalization with Echoes

Use the same two sources of localized text as the host. **Echoes** supplies strings owned by the running plugin, including labels, placeholders, result subtitles and validation messages. **The manifest** supplies metadata that XTools can read before it loads the assembly, including names, descriptions and tags. Keep the fallback in English in both places.

### Name translation files by plugin ID

Use the exact lowercase `id` from `plugin.json` as the filename stem. The English fallback is `{plugin-id}.toml`. Each translation is `{plugin-id}_{locale}.toml`. Separate the ID and locale with an underscore. Use a hyphen within a regional locale, for example `zh-CN`.

| Display name | Manifest ID | English fallback | Chinese | Optional regional override |
| --- | --- | --- | --- | --- |
| Test | `test` | `test.toml` | `test_zh.toml` | `test_zh-CN.toml` |
| Quick Note | `quick-note` | `quick-note.toml` | `quick-note_zh.toml` | `quick-note_zh-CN.toml` |

Keep the stem stable when a display name changes. It also distinguishes one plugin's resources from another's in the shared Echoes provider. Put English in the unsuffixed file. A file such as `test_en.toml` cannot serve as the invariant fallback.

For `zh-CN`, Echoes resolves **each key** in this order.

1. `test_zh-CN.toml` for regional wording, if present.
2. `test_zh.toml` for general Chinese.
3. `test.toml` for the English fallback.

The host's [language resolver](src/XTools.Core/Settings/AppLanguages.cs) currently selects `en-US` or `zh-CN`. Adding another suffix supplies translations for that locale without changing the languages offered in General.

### Generate and use strings

The [host localization project](src/XTools.Localization/XTools.Localization.csproj) embeds all translation files and passes only the invariant file to `Echoes.Generator`. Apply the same pattern in [QuickNote.csproj](#quicknotecsproj).

- Put `[echoes_config]` and `[translations]` in the base file. Give the generated `Strings` class a plugin-specific namespace and declare all keys there.
- Put translated keys directly at the top level of each suffixed TOML file. Omit untranslated keys to allow fallback. Keep placeholder numbers consistent across languages.
- Package the assembly that embeds the TOML files. Use the host's Echoes runtime so [LocalizationHost](src/XTools/Platform/LocalizationHost.cs) controls the shared culture. Keep `TranslationProvider.SetCulture` in the host.
- Read `Strings.saved.CurrentValue` when an event needs a string. It is a snapshot of the current culture.

In AwAUI layouts, read `Strings.*.CurrentValue` inside `Build()` and refresh on language change by subscribing to Echoes' static `TranslationProvider.OnCultureChanged` event in `OnMount` and unsubscribing in `OnUnmount` (or calling `Invalidate()` from the handler on your `Component` root). Keep user-entered text in your own fields on the `Component` so re-rendering for a language change never resets what the user typed, as in [NotePlugin.cs](#noteplugincs).

### Localize the manifest

Write the base names and descriptions in English. Use plugin `tags` to categorize the extension and command `keywords` to make its commands searchable. The [complete manifest](#pluginjson) shows where each field belongs.

| Scope | English fields | Chinese overrides |
| --- | --- | --- |
| Plugin | `name`, `description`, `tags` | `locales.zh.name`, `locales.zh.description`, `locales.zh.tags` |
| First command | `commands[0].name`, `commands[0].description`, `commands[0].match.keywords` | `commands[0].locales.zh.name`, `commands[0].locales.zh.description`, `commands[0].locales.zh.keywords` |

[ManifestLocalization](src/XTools.Core/Manifest/ManifestLocalization.cs) resolves display fields independently by exact culture, two-letter language and then the base field. A plugin can take its name from `zh-CN`, its description from `zh` and its tags from English. A translated plugin tag list replaces the base list for display. Plugin tags do not participate in command matching.

### Search by localized keywords

Each command can have **five base keywords plus five keywords per locale**. The [search index](src/XTools.Core/Search/CommandIndex.cs) combines the base list with one active translation for a maximum of **ten distinct keywords**.

1. Put up to five English keywords in `match.keywords`. These remain searchable in every language.
2. Put up to five additional keywords directly in each `locales.<locale>.keywords` array. A locale can contain just keywords. Keep IDs, hotkeys and input filters outside `locales`.
3. For `zh-CN`, the host uses the first nonempty keyword list from `zh-CN` and then `zh`. If neither has keywords, the base list alone is active. Switching languages rebuilds the index.

The [validator](src/XTools.Core/Manifest/ManifestValidator.cs) trims entries, skips blanks and removes case-insensitive duplicates within each list. It keeps the first five distinct keywords and warns about excess entries. Duplicates across the two selected lists are indexed once. Keywords support the same pinyin and initials matching as other indexed terms. The original first base keyword still seeds a results command launched by hotkey.

### Verify language switching

1. Install the sample with a fresh profile. In English, check the plugin and command names against the base fields. Open the settings page and confirm the default text matches `default_note`.
2. Switch to Chinese in **Settings → General**. Check the localized plugin name, command name and settings labels. Before saving a custom value, reopen the page to confirm the omitted key falls back to the English default note.
3. Submit an empty note to check the localized validation message. Save a nonempty note, switch languages and reopen the page. Your saved text should be unchanged.
4. With Chinese selected, search separately for `snippet`, `常用语` and `cyy`. All three should find Quick Note. Switch back to English and verify that `snippet` still works while the Chinese-only keyword `常用语` no longer matches.
5. Reload the plugin and repeat the language switch. If text stays in the previous language, check the `OnCultureChanged` subscription lifetime, embedded filenames and package contents for a private copy of Echoes.

## Settings pages

### How the host discovers a page

The default [IPlugin.GetSettingsPage](src/XTools.Contracts/Plugin.cs) returns `null`. To expose settings, implement that method on the plugin class. No manifest field or separate command is required. [PluginManager](src/XTools.Core/Plugins/PluginManager.cs) checks the interface mapping of a **loaded** plugin to decide whether to show Settings. It does not construct a preview to make this decision.

[ExtensionsPageView](src/XTools/Desktop/Views/Pages/ExtensionsPageView.awaui.cs) mounts the settings panel when the user opens the **Settings** tab of the plugin details page. Construct the layout quickly. Defer expensive work and avoid changing persistent state simply because the page opened.

| Concern | Settings page | Launcher command |
| --- | --- | --- |
| Entry point | `IPlugin.GetSettingsPage()` | `IUiCommandHandler.CreateLayout(context, input)` |
| State | Read the plugin context saved during initialization | Use the supplied `ILayoutContext` and `LauncherInput` |
| Container | A settings panel with its own scrolling and navigation | A layout inside the launcher |
| Completion | Save edits in the page. The host controls navigation | Call `context.Close(action)` or let the user press Esc |
| Lifetime | Ends when the host releases the settings session | Ends when the launcher closes the layout |

Both paths return [ILayout](src/XTools.Contracts/Layout.cs) with an AwAUI `Node` as `Root` (`AwAUI.UI.Div`, a custom `Component`, or a tree from `LayoutBuilder`). Create a fresh layout on every call. [PluginSettingsPanel](src/XTools/Desktop/Views/Components/PluginSettingsPanel.awaui.cs) mounts `Root` inside the plugin settings tab, refreshes when `LayoutInvalidated` fires, and releases it through `ClosingSettings` when the page or window closes. An override that returns `null` shows an unavailable page.

### Persisting edits

Quick Note reads the value when constructing the editor and again when executing the command. This keeps the next invocation in sync with the last save without storing a reference to the page. Closing the page discards unsaved edits. Choose explicit Save or immediate updates according to the cost and frequency of each change.

- `IPluginStorage` exposes `Get`, `Set`, `Remove` and `GetAll`. Keys are case-sensitive. `Set(key, null)` removes the key. Store small strings or serialized preferences. Writes persist to `plugins-data/<plugin-id>/storage.json`. If a write fails, the host retains the previous values and propagates the I/O or access error. Handle the error before reporting success. Keep secrets out of this file and the logs.
- Use `IPluginContext.DataDirectory` for larger plugin-owned files. Use `PluginDirectory` to read packaged resources. An update can replace that directory.
- The settings factory receives no `ILayoutContext`. For background work, keep the plugin's `Dispatcher`, own a cancellation source for the page, and marshal control changes through `Post` or `InvokeAsync`. Ignore late completions after disposal.
- The host unmounts the view and awaits `DisposeAsync` with a three-second timeout. Release subscriptions, `Component` timers and background cancellation there. During unload the host requests closure through `ClosingSettings` before disposing the plugin instance. Keep page disposal independent of plugin disposal.

## Command hotkeys

### Declaring a default

Place `hotkey` directly on a command next to `returnType`, as in Quick Note. Omit the field to ship a command without a default. A user can still assign a shortcut in **Settings → Global hotkeys**. An empty string in the manifest fails validation.

[HotkeyGesture](src/XTools.Core/Settings/HotkeyGesture.cs) accepts Ctrl, Alt, Shift and Win, with Control and Windows as aliases. Modifiers normalize to that order. Letters, digits, navigation keys and supported punctuation require a modifier. F1 through F24 may stand alone.

| Value | Interpretation |
| --- | --- |
| `"shift+control+n"` | Normalized to `Ctrl+Shift+N` |
| `"Alt+PageDown"` | Modified navigation key |
| `"F8"` | Valid without a modifier |
| `"N"` or `"Ctrl+"` | Invalid. Supply a complete combination |
| Missing field | User assignment only |

A valid combination can still be occupied by Windows, the launcher or another application. Leave registration to the host. The plugin should remain usable from search if registration fails.

### Overrides, removal and conflicts

The host identifies a binding by `pluginId:commandId`. Quick Note uses `quick-note:copy`. Keep IDs stable across versions so the user's preferences continue to apply.

| User action | Entry in `CommandHotkeys` | Effective shortcut |
| --- | --- | --- |
| Assign or change | A gesture string | User's choice |
| Remove | Empty string | Unbound, even if the plugin declares a default |
| Restore default | Entry deleted | Manifest value, or unbound when omitted |

[HotkeyPageViewModel](src/XTools/ViewModels/Settings/HotkeyPageViewModel.cs) attempts the binding before persisting a change. During [synchronization](src/XTools/Desktop/CommandHotkeyController.cs), explicit overrides take priority over defaults. Within each group the host sorts by command key using ordinal comparison. The first occurrence of a normalized gesture wins. A plugin update cannot override an explicit removal.

### What runs when the user presses a hotkey

| Command type | Input and behavior |
| --- | --- |
| `action` | Calls `ExecuteHotkeyAsync` with empty text and no items. The default implementation delegates to `ExecuteAsync`. The host does not open the launcher first. |
| `ui` | Shows the launcher without importing the clipboard, then calls `CreateLayout` with empty input. Provide a useful empty state. |
| `results` | Shows the launcher, seeds the search with the first keyword or the command name, and refreshes that command. The user still chooses a result. |

For an action, `PreserveLauncherOnHotkey` defaults to `false`. The normal hotkey path closes an open plugin layout before dispatch. Quick Note sets it to `true` so an ongoing task stays visible. This also skips the usual refresh after `CopyText` or `KeepOpen`. The host still applies the returned action. Returning `Hide` hides the launcher. `PasteText` hides it after a successful clipboard write to a valid paste target.

A command that normally needs pasted files should handle empty input explicitly. Check [MainViewModel.Activation](src/XTools/ViewModels/Main/MainViewModel.Activation.cs) for dispatch and [CommandActivationTests](tests/XTools.Ui.Tests/CommandActivationTests.cs) for coverage.

## Manifest reference

The root file is `plugin.json`. [ManifestLoader](src/XTools.Core/Manifest/ManifestLoader.cs) limits it to 256 KiB. [ManifestValidator](src/XTools.Core/Manifest/ManifestValidator.cs) validates the normalized model before the host loads code.

| Field | Rules |
| --- | --- |
| `schemaVersion` | Required integer, currently `1` |
| `id` | Required, 2–63 characters. Use lowercase ASCII letters, digits and hyphens, starting with a letter or digit |
| `name`, `description` | Name required, up to 50 characters. Optional description up to 200 characters. The same limits apply to commands |
| `version` | Required semantic version of your plugin |
| `contractVersion` | Declare the [contract version](src/XTools.Contracts/Inputs.cs) used to build the plugin. Major 2 is required. Omission produces a warning and the DLL checks still apply |
| `minHostVersion` | Optional semantic version. Set it when you rely on a particular host feature. A lower host version fails validation |
| `entryAssembly`, `entryType` | Required relative DLL path and fully qualified name of a concrete `IPlugin` with a public parameterless constructor |
| `icon`, `author`, `homepage`, `tags` | Optional metadata. Use a relative icon path, preferably SVG. Icons over 1 MiB are ignored. Up to five tags are retained |
| `locales` | Localized names and descriptions, plugin tags and command keywords. Keep base fields in English and put other languages in [locale overrides](#localize-the-manifest) |
| `commands` | Nonempty array. Each command needs a unique `id` (1–63 characters, same alphabet as plugin IDs), `name`, `returnType` and `match` |

Command entries may also specify `description`, `icon`, `hotkey` and `locales`. Keep icons and entry assemblies inside the plugin directory. Absolute paths and parent traversal segments are rejected.

## Matching and command handlers

### Input filters

Every command declares at least one `match.inputTypes` value. A text query without attachments requires `text`. For pasted content, [SearchService](src/XTools.Core/Search/SearchService.cs) checks **every** item. All images require `image`, all files require `file`, and directory items are rejected. A pasted PNG image and a file named `photo.png` are distinct inputs.

```json
{
  "inputTypes": ["image", "file"],
  "keywords": ["inspect", "dimensions"],
  "fileExtensions": ["png", "jpg", "jpeg"]
}
```

This match object accepts pasted images and the listed file types. A batch containing a PDF fails the file filter. Specify lowercase extensions without leading dots. `LauncherInput.Text` and `Items` can coexist. Pasted multiline text retains its leading whitespace and trailing line breaks. When constructing an input with the workspace contracts, use `LauncherInput.FromPastedText` to preserve the original text. `FromText` and `FromItems` trim surrounding whitespace. Use `ImageItem.OpenRead()` to support both in-memory PNG data and file-backed images. Dispose the returned stream. Use `FileItem.Path` for files.

For text search, supply up to five [base keywords and five per locale](#search-by-localized-keywords), plus an optional `regex` of at most 500 characters. The regex contributes to discovery. Always validate input again before executing. Implement `IInputMatcher.CanMatch` for fast content checks and `IsFallback` for a lower-priority match. Keep network requests and side effects out of matching.

### Actions

Map each command ID to the correct interface in `GetHandlers()`. The host captures declared handlers during loading. Changing the dictionary later has no effect on registered commands. An [IActionCommandHandler](src/XTools.Contracts/Plugin.cs) returns a [CommandAction](src/XTools.Contracts/Results.cs). The [window service](src/XTools/Platform/WindowService.cs) applies it.

| Action | Host behavior |
| --- | --- |
| `KeepOpen(message)` | Leaves the launcher in its current state and requests a toast for nonempty text |
| `Hide()` | Hides the launcher and resets the search |
| `CopyText(text)` | Writes the clipboard and requests a success or failure toast |
| `PasteText(text)` | Writes the text and hides the launcher when a target exists. Sends the paste shortcut only if the intended window is in front and the clipboard is unchanged |
| `OpenUrl(url)` | Validates an absolute HTTP or HTTPS URL and opens it through the shell |
| `OpenPath(path)`, `ShowInFolder(path)` | Opens a local target or asks Explorer to locate it |

### Result lists

Return a snapshot of [`CommandResultItem` values](src/XTools.Contracts/Results.cs) from `IResultsCommandHandler.QueryAsync`. Use a separate list for each query. Search skips rows with a blank ID or title and keeps the first valid row per ID. Pass `context.CancellationToken` to asynchronous work and check it during long loops. A new query can cancel the previous one before it finishes. Keep side effects in `ActivateAsync`, which receives the selected `itemId`. Recheck that the item still exists before acting on it.

- **Identity.** Give each item a stable, nonempty `Id` that is unique within the batch. A record key works even if rows move. A list index can point to a different record after sorting. The host keeps the first occurrence of each nonempty ID using ordinal, case-sensitive comparison.
- **Display.** Supply a `Title` and optionally a `Subtitle` and `Icon`. Keep the same ID when these fields change. The launcher can then update the row and follow the user's selection as other groups arrive. Set `Icon` to `null` to use the command icon.
- **Ordering.** Use an optional `Score` from 0 to 1. The host sorts each command's results from highest to lowest after removing duplicates. Ties retain the order you returned. Unscored items follow scored items in their original order.

The launcher initially shows up to four items per group. **Show more** expands the group from the results already returned. The list displays up to 100 items across all groups. Put the most useful matches first if you omit scores.

For example, this handler offers two formats for the same text. Register it under a command whose `returnType` is `results`.

```csharp
using XTools.Contracts;

public sealed class CaseHandler : IResultsCommandHandler
{
    public Task<IReadOnlyList<CommandResultItem>> QueryAsync(
        CommandContext context, LauncherInput input)
    {
        context.CancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<CommandResultItem>>(
        [
            new() { Id = "upper", Title = input.Text.ToUpperInvariant() },
            new() { Id = "lower", Title = input.Text.ToLowerInvariant() }
        ]);
    }

    public Task<CommandAction> ActivateAsync(
        CommandContext context, LauncherInput input, string itemId) =>
        Task.FromResult<CommandAction>(itemId switch
        {
            "upper" => new CommandAction.CopyText(input.Text.ToUpperInvariant()),
            "lower" => new CommandAction.CopyText(input.Text.ToLowerInvariant()),
            _ => new CommandAction.KeepOpen("Select a result again.")
        });
}
```

### Launcher layouts

Implement `IUiCommandHandler.CreateLayout` and return a fresh `ILayout` with an AwAUI `Node` as its `Root`. Set `SearchBoxPlaceholder` and implement `OnSearchTextChanged` to filter content as the user types. Call `context.Close(action)` to finish and dispatch a host action.

#### How the launcher sizes a panel

After each AwAUI layout pass, the launcher measures the rendered content and the space occupied by its own controls. It adjusts the window when a plugin changes size, including when a component calls `Invalidate()` or a layout raises `LayoutInvalidated`. Keep the panel's natural size independent of the current viewport so it can shrink again.

[WindowService](src/XTools/Platform/WindowService.cs) applies these limits to the whole window in device-independent pixels (DIP), including the search bar and borders.

| Dimension | Minimum | Maximum |
| --- | ---: | ---: |
| Window width | 760 | 1100 |
| Home and search height | 184 | 624 |
| Plugin panel window height | 184 | 1024 |

The launcher reserves up to 80 DIP of horizontal space on the current screen and up to 56 DIP of vertical space for plugin windows. It reduces those margins before going below the minimum to fit a smaller work area. Oversized content scrolls inside the window. [Settings pages](#settings-pages) use the settings window's own scroll container.

#### Showing asynchronous results

Use `context.Dispatcher.Post` (or `await context.Dispatcher.InvokeAsync(...)`) to apply background results on the UI thread. Check `context.CancellationToken` inside the callback before applying the result. Build layouts from AwAUI nodes with reusable CSS classes and call `Invalidate()` on your custom `Component` root (or raise `ILayout.LayoutInvalidated`) when state changes. The host already supplies styles `xt-contract-panel`, `xt-contract-card`, `xt-contract-title`, `xt-contract-body`, `xt-contract-button` and `xt-contract-button-accent`—prefer `Class` over inline `Style`.

```csharp
private sealed class ResultRoot(ILayoutContext context) : Component
{
    private string _details = "Loading...";
    public void SetDetails(string value) { _details = value; Invalidate(); }

    protected override Node Build() => new Div
    {
        Class = "xt-contract-panel",
        Children =
        [
            LayoutBuilder.CreateCard(new Div
            {
                Class = "xt-contract-panel",
                Children = [LayoutBuilder.CreateTitle("Status", 18), LayoutBuilder.CreateBody(_details)],
            }),
            LayoutBuilder.CreateButton("Done", () => context.Close(new CommandAction.KeepOpen(null))),
        ],
    };
}
```

Test with a short loading message, a long result and a second short result. The window should grow, stay within the height limit and shrink again when the details shrink. Launcher command layouts close on **Esc** (and on **Backspace** while the launcher search box is empty), restoring the search text from before the command ran. The host waits for the layout component to unmount before calling `ILayout.DisposeAsync`. If the UI cannot complete the frame within two seconds, disposal proceeds. Launcher layouts have five seconds for asynchronous disposal and settings layouts have three. Cleanup should also work if the layout never mounted.

The host calls `BuildNode()` inside `PluginLayoutHost`. The default implementation returns `Root`. For frequent updates or `.awaui` builders, return a fresh tree of plain nodes such as `Div` and raise `LayoutInvalidated` on state changes. This keeps plugin component types out of the window style cache so the plugin load context can unload during a hot reload.

Use CSS custom properties for markup. For SVG or image fills generated in code, read the active theme with `ILayoutContext.ResolveThemeColor("--xt-accent-ink", fallback)`.

- [LayoutBuilder](src/XTools.Contracts/LayoutBuilder.cs) provides panels, cards, headings and buttons.
- [Probe.PureCode](tests/Probe.PureCode/ProbePlugin.cs) shows all three command types and a settings layout backed by a custom AwAUI `Component`.
- [Probe.ComponentLayout](tests/Probe.ComponentLayout/ComponentProbePlugin.cs) shows how to update a component as the user types in the search box.

## Lifecycle and distribution

1. **Load.** The host creates the entry type, awaits `InitializeAsync` and retrieves the handler map. Keep the whole load path within the current five-second budget. Log diagnostics through `IPluginContext.Log`.
2. **Invoke.** [PluginInvocationService](src/XTools.Core/Plugins/PluginInvocationService.cs) dispatches asynchronous handlers on worker threads. At most eight queries per plugin run concurrently. Additional queries are skipped while all slots are occupied. Queries have a two-second timeout and result activation has ten seconds. Direct actions have no fixed invocation timeout. Honor `CommandContext.CancellationToken` and set timeouts on external I/O. This token expires on success, failure, timeout, caller cancellation or plugin unload. Keep cancellation callbacks short. They can finish after the caller resumes. Three consecutive reported failures can disable a loaded plugin.
3. **Unload.** Stop background work, detach static handlers and dispose resources. Plugin disposal has a three-second budget. A collectible [load context](src/XTools.Core/Plugins/PluginLoadContext.cs) can remain alive if something outside the plugin retains its types or instances. Plugins execute inside the host process.
4. **Package.** Include the manifest, entry DLL, dependency metadata, private assemblies, icons and other resources. Preserve native dependency paths such as `runtimes/win-x64/native/`. Avoid copying host-owned assemblies from a shared build output.
5. **Distribute.** For local testing select the folder containing `plugin.json`. To share your plugin, [submit it to the official store](#submit-a-plugin-to-the-official-store). Keep each README within 512 KiB. Include a package `README.md` and optional localized variants such as `README.zh.md`. [PluginReadme](src/XTools.Core/Plugins/PluginReadme.cs) prefers the current language.
6. **Update.** Keep the plugin ID stable and increase `version` for a store update. Local installation supports reinstalling the same version. Test with a saved setting, a customized hotkey and an open layout. Check that the new code loads and the user's preferences survive.

## Submit a plugin to the official store

To submit a compiled plugin to [yiszza/XTools.Store](https://github.com/yiszza/XTools.Store), you need **PowerShell 7.5 or later** (`pwsh`), Git, a GitHub account and XTools for local testing. You can prepare a submission without checking out the XTools source code. The store keeps the original files in version directories, so you can skip ZIP packaging and GitHub Releases.

### Prepare the files

Create a working folder called `submission`. Download [publish-plugin.ps1](tools/publish-plugin.ps1) into that folder using GitHub’s Download raw file button. Keep the script outside both the plugin package and the Git checkout. Run the commands below from `submission` in the same PowerShell session.

```text
submission/
  publish-plugin.ps1
  package/
    quick-note/
      plugin.json
      QuickNote.dll
      QuickNote.deps.json
  XTools.Store/             # Created by git clone in the next step
```

For Quick Note, copy the contents of the [example package](#package-the-example) into `package\quick-note`. For your own plugin, substitute your package directory, ID and version throughout. Check the following before publishing.

- The [manifest](#manifest-reference) declares the correct `id`, semantic `version`, entry type and entry DLL. Match filename casing exactly. For a first submission, pick an ID that is unused in the official store.
- Include private dependencies, native libraries in their original subdirectories, icons and user documentation. Leave host assemblies out. Test the package using **Install from folder**.
- Inspect every file, including hidden files. The publisher copies the directory recursively. Keep credentials, personal settings, build caches and unrelated binaries out. The script generates `files.json` itself.

### Fork and start a branch

Fork [yiszza/XTools.Store](https://github.com/yiszza/XTools.Store) into your GitHub account. Replace `YOUR-USERNAME` with your account name. Run the clone and remote setup once.

```powershell
git clone https://github.com/YOUR-USERNAME/XTools.Store.git
git -C .\XTools.Store remote add upstream https://github.com/yiszza/XTools.Store.git
git -C .\XTools.Store remote -v
```

Check that `origin` points to your fork and `upstream` points to `yiszza/XTools.Store`. Start each submission from the latest official default branch. If `git status` lists changes, save them separately before switching branches.

```powershell
git -C .\XTools.Store status --short
git -C .\XTools.Store fetch upstream HEAD
if ($LASTEXITCODE -ne 0) { throw 'Could not fetch the official store' }
git -C .\XTools.Store switch -c submit/quick-note-1.0.0 FETCH_HEAD
```

### Publish a store version

Use `-PackagePath` for a compiled plugin. Set `-StoreRoot` to the root of your fork, where `index.json` lives. The `-Plugin` build option in the script is for maintainers with a separate source checkout.

```powershell
$store = (Resolve-Path -LiteralPath .\XTools.Store).Path
$package = (Resolve-Path -LiteralPath .\package\quick-note).Path
.\publish-plugin.ps1 -PackagePath $package -StoreRoot $store -Changelog 'Copy a saved note from search or a hotkey'
```

**Published** means the files are ready locally. The script makes no commits or network requests in this mode. For `quick-note` version `1.0.0`, review these changes in your fork.

| Path | What to check |
| --- | --- |
| `plugins/quick-note/1.0.0/` | Contains the original manifest, DLLs, dependencies and resources. Previous versions stay untouched. |
| `plugins/quick-note/1.0.0/files.json` | Lists each package file by relative path, byte length and SHA256 hash. It excludes itself. |
| `plugins/quick-note/versions.json` | Contains the version history, changelog, compatibility requirements and a hash of each file list. |
| `index.json` | Records the highest version and the hash of the version history. Other plugins should remain intact. |
| `.gitattributes` | Preserves the exact bytes under `plugins/` across Git line-ending settings. Include this file if the script added or changed it. |

### Verify the submission locally

1. Run `$store` in PowerShell to display the full checkout path. In XTools, open **Settings → Extension store → Plugin source**. Save your current source, enter the checkout path and choose **Refresh**.
2. Check the plugin name, version, icon and README where supplied. Open **Versions** to verify the changelog. XTools offers the highest compatible version by default.
3. On a fresh test profile, install the plugin through the store and run a command. For Quick Note, save a line in Settings and run `qnote`. For an update, install the previous version first, save a preference, update and check that the preference survives.
4. Restore your previous plugin source. If verification fails, check the package contents and regenerate the submission from a clean branch. Editing a generated file or its line endings can invalidate the hashes checked by XTools.

### Send a pull request

Stage only the files for this submission. Check the staged list against `files.json`, especially DLLs and native libraries that Git might ignore. Use `git check-ignore -v -- <path>` from the checkout to identify the rule for a missing file. Resolve any omissions before committing.

```powershell
git -C $store add -- index.json .gitattributes plugins/quick-note/versions.json plugins/quick-note/1.0.0
git -C $store diff --cached --name-status
git -C $store diff --cached -- index.json plugins/quick-note/versions.json
```

If Git flags every line of a generated file as trailing whitespace, check for preserved Windows line endings with `git -C $store -c core.whitespace=cr-at-eol diff --cached --check`. This changes only the check. Reformatting the files after publishing would change their hashes.

After reviewing the changes, commit and push to **your fork**.

```powershell
git -C $store commit -m "Add quick-note 1.0.0"
git -C $store push -u origin HEAD
```

On GitHub, open a pull request from your fork's `submit/quick-note-1.0.0` branch into the **default branch of `yiszza/XTools.Store`**. Review the file list once more. Include what changed, any new dependencies and what you actually tested. For example, a first submission could read as follows.

> **Add quick-note 1.0.0**
>
> Copies a saved line from search or a global hotkey. Uses the Windows clipboard.
>
> Tested a fresh install from the local store, saved a note, restarted XTools and copied the saved text with `qnote`.

A maintainer reviews and merges the PR. After the merge, refresh the official store in XTools. If the new index and files reach GitHub Raw caches at different times, wait briefly and refresh again.

### Submit an update or resolve a conflict

**For a new version**, keep the plugin ID and increase `version` in the source manifest, for example from `1.0.0` to `1.1.0`. Rebuild into a clean package folder. Repeat the fetch and branch steps with `submit/quick-note-1.1.0`, update the changelog, and stage the new `1.1.0` directory with both indexes. The publisher refuses to overwrite an existing version. Changing only build metadata such as `+build2` does not increase semantic version precedence.

**If another PR changes the shared index**, keep your original branch and package. Fetch `upstream HEAD` again and start a fresh branch at `FETCH_HEAD` with a new name. Run the publisher against that clean checkout so it incorporates the other submission. If the same ID and version have already landed, inspect the merged entry before choosing a new version. Verify the changes again and open a replacement PR linked to the original if needed. Avoid replacing the shared index with an older copy.

## Troubleshooting

| Symptom | First checks |
| --- | --- |
| NuGet cannot find `XTools.Contracts` | Run `dotnet nuget list source`. Check that an enabled source contains the requested version and that any package source mapping allows `XTools.Contracts` |
| Installation rejects the folder | Check the package root, entry filename, manifest diagnostics, version requirements and hotkey syntax |
| A command fails to register or appear | Compare the manifest ID with the handler key, check its interface and try input that meets all filters |
| No Settings button | Confirm the plugin is loaded and the entry class implements `GetSettingsPage` |
| Settings opens as unavailable | Look for a null layout, a reused or parented root, a window, or a factory exception |
| The shortcut does nothing | Check the effective binding, explicit removal, duplicate gestures and Windows registration. Test the command from search separately |
| Search works but the shortcut fails | Test empty input for actions and UI. For results, try the first keyword as a query |
| Edits appear to be lost | Verify that Save ran, the same plugin ID and data root are in use, and storage writes succeeded |

Inspect the active profile's `logs/` directory for load and invocation failures. For an isolated profile see the [desktop test procedure](AGENT.md#isolated-desktop-tests-and-ui-screenshots).
