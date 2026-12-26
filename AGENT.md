# Working on XTools

[User guide](README.md) · [Chinese user guide](README.zh.md) · [Plugin development](xtools-plugins-dev.md)

XTools is a Windows x64 desktop launcher. The solution contains the Avalonia host, reusable services, plugin contracts, built-in commands, localization and four test projects. Use this guide to locate the code that owns a behavior, choose the relevant tests and verify the result in an isolated profile.

## Before editing

1. Run `git status --short` and inspect the relevant diffs, including untracked files. Preserve unrelated work. Follow the implementation and its callers in the current checkout.
2. Identify the smallest reproducible input or sequence of UI actions. For a defect, capture the failing case in the test project closest to the behavior.
3. Check [global.json](global.json), [Directory.Build.props](Directory.Build.props) and the affected project file before changing build options. The repository uses nullable reference types, implicit usings, preview C# and compiled Avalonia bindings. Keep package versions in [Directory.Packages.props](Directory.Packages.props).
4. Follow [.editorconfig](.editorconfig) for UTF-8, CRLF, indentation and final newlines. Keep generated output, local profiles, logs and captures out of source changes.

## Build and test

Run PowerShell from the repository root on Windows x64. The SDK selector accepts stable patches in the .NET 11.0.1xx feature band. The solution build supplies the binaries used by `--no-build`. Rebuild after changes or omit that flag.

```powershell
dotnet --version
dotnet build .\XTools.sln
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
dotnet test .\XTools.sln --no-build
```

For a focused run, select a project and optionally filter by test class. These commands build their dependencies.

```powershell
dotnet test .\tests\XTools.Core.Tests --filter "FullyQualifiedName~PluginInvocationTests"
dotnet test .\tests\XTools.Ui.Tests --filter "FullyQualifiedName~CommandActivationTests"
dotnet test .\tests\XTools.Builtin.Tests
dotnet test .\tests\XTools.Contracts.Tests
```

The probe plugins are separate projects. Build the relevant probe directly when changing contracts, assembly resolution or layouts. For a working package and manual checks, see [Quick Note](xtools-plugins-dev.md#build-and-install-quick-note).

## Where behavior lives

| Area | First files to inspect | Test coverage under `tests/` |
| --- | --- | --- |
| Startup, tray and process lifetime | [App](src/XTools/App.axaml.cs), [AppHost](src/XTools/Hosting/AppHost.cs), [SingleInstance](src/XTools/Platform/SingleInstance.cs) | `XTools.Ui.Tests/LifecycleTests.cs` and a desktop run |
| Search input and keyboard routing | [MainWindow.Input](src/XTools/MainWindow.Input.cs), [KeyboardRouter](src/XTools.Core/Input/KeyboardRouter.cs), [MainViewModel.Input](src/XTools/ViewModels/Main/MainViewModel.Input.cs) | `SearchAndSettingsTests`, `CommandActivationTests` |
| Ranking, pinyin and search results | [SearchService](src/XTools.Core/Search/SearchService.cs), [SearchCoordinator](src/XTools/ViewModels/Main/SearchCoordinator.cs), [UsageTracker](src/XTools.Core/Usage/UsageTracker.cs) | `SearchServiceTests`, `PinyinMatcherTests`, `SearchCoordinatorTests` |
| App discovery and built-ins | [AppShortcutIndex](src/XTools/Platform/AppShortcutIndex.cs), [built-in manifest](src/XTools.Builtin/builtin.plugin.json), [handler registration](src/XTools.Builtin/BuiltinPlugin.cs) | `AppsFolderTests` and `XTools.Builtin.Tests` |
| Clipboard and pasted images | [ClipboardHistoryService](src/XTools/Platform/ClipboardHistoryService.cs), [ClipboardHistory](src/XTools.Builtin/ClipboardHistory.cs), [input contracts](src/XTools.Contracts/Inputs.cs) | `ClipboardHistoryTests`, `ThumbnailTests` |
| Plugins and packages | [contracts](src/XTools.Contracts), [manifest parsing](src/XTools.Core/Manifest), [runtime](src/XTools.Core/Plugins), [store](src/XTools.Core/Store/StoreService.cs) | `ContractsTests`, `ManifestTests`, `PluginInvocationTests`, `PluginReadmeTests`, `RobustnessTests` |
| Preferences and localization | [settings services](src/XTools.Core/Settings), [settings views](src/XTools/Views/Settings), [translations](src/XTools.Localization/Translations) | `SettingsTests`, `CommandLocalizationTests`, `SettingsNavigationTests` |

## Trace a change across layers

### Search and activation

1. Check the text and pasted items produced by `MainViewModel.BuildInput`. The input may include chips that remain after the visible text changes.
2. Check `SearchService.AcceptsInput` before changing scoring. Inspect the indexed names, localized variants, keywords and usage data. File filters apply to every file in a batch.
3. Check [SearchCoordinator](src/XTools/ViewModels/Main/SearchCoordinator.cs) for query cancellation and group updates. Reproduce rapid typing or clearing while results are pending. A stale completion must not replace a newer query.
4. Compare [result presentation](src/XTools/ViewModels/Main/MainViewModel.Results.cs) with [activation](src/XTools/ViewModels/Main/MainViewModel.Activation.cs). Preserve item IDs through sorting and expansion. Verify the resulting action in [WindowService](src/XTools/Platform/WindowService.cs).

### Hotkeys

The launcher shortcut uses [HotkeyPreferenceSync](src/XTools.Core/Settings/HotkeyPreferenceSync.cs). A successful registration writes the effective gesture to settings. On failure, check both the active shortcut and the stored value.

For command shortcuts, trace [gesture parsing](src/XTools.Core/Settings/HotkeyGesture.cs), [command preferences](src/XTools/ViewModels/Settings/HotkeyPageViewModel.cs), `RefreshCommandHotkeys` and `OnCommandHotkey` in [MainWindow](src/XTools/MainWindow.axaml.cs), then [native registration](src/XTools/Platform/HotkeyService.cs). Preserve the distinction between an absent override and an empty override.

Test [command dispatch](xtools-plugins-dev.md#command-hotkeys) for action, results and UI separately. Cover conflicting bindings, removal, reset, plugin disable and re-enable, and an action triggered over an existing layout. Headless tests can exercise dispatch. A desktop run is needed to confirm actual Windows registration and focus changes.

### Plugin settings and lifecycle

The manifest, handler dictionary and return interface must agree. [PluginManager.Runtime](src/XTools.Core/Plugins/PluginManager.Runtime.cs) validates these when building command entries. Review [PluginInvocationService](src/XTools.Core/Plugins/PluginInvocationService.cs) for cancellation, timeouts and failure counting.

- For launcher UI, check [MainWindow.Layout](src/XTools/MainWindow.Layout.cs) for mounting, sizing, close requests and disposal.
- For settings, trace `HasSettingsPage` in [PluginManager](src/XTools.Core/Plugins/PluginManager.cs), the [extension details view](src/XTools/Views/Settings/ExtensionsPage.axaml.cs) and [PluginSettingsSession](src/XTools/Views/Settings/PluginSettingsWindow.axaml.cs). Test opening details twice, saving a change, closing the page and unloading while the page is mounted.
- For installation changes, inspect [PluginManager.Install](src/XTools.Core/Plugins/PluginManager.Install.cs) and [InstalledPluginsStore](src/XTools.Core/Plugins/InstalledPluginsStore.cs). Verify a fresh install, a same-version local reinstall, a failed update and a rollback. Check the command index and the persisted version after each operation.

### Localization and UI

Update [English](src/XTools.Localization/Translations/xtools_i18n.toml) and [Chinese](src/XTools.Localization/Translations/xtools_i18n_zh.toml) keys together. Preserve format argument positions. For built-ins, also check the localized command names in the manifest. Verify both languages with long strings, narrow layouts and keyboard navigation. Keep control access on the UI thread and cancel work owned by a closing view.

### Native pinyin

The [Rust library](native/XTools.PinyinNative/src) returns readings. [PinyinNative](src/XTools.Core/Search/PinyinNative.cs) reads the native output and [PinyinMatcher](src/XTools.Core/Search/PinyinMatcher.cs) scores matches. [Directory.Build.targets](Directory.Build.targets) copies `native/XTools.PinyinNative/xtools_pinyin_native.dll` into build and publish outputs when present.

A normal build can use the existing DLL. When the DLL is missing or the Rust source changes, use a Windows x64 Rust toolchain with Cargo and run the following. The script replaces the DLL in the native project directory.

```powershell
.\tools\build-pinyin-native.ps1
dotnet build .\XTools.sln
dotnet test .\tests\XTools.Core.Tests --filter "FullyQualifiedName~PinyinMatcherTests"
```

## Isolated desktop tests

Start a fresh PowerShell session after a Debug solution build. Exit any instance running from the same executable path first. [AppInfo](src/XTools.Core/AppInfo.cs) derives the single-instance identity from the executable path. Changing the environment variable alone cannot change the profile of an existing process.

```powershell
$env:XTOOLS_DATA_DIR = Join-Path $PWD ('.tmp\profile-' + [guid]::NewGuid().ToString('N'))
$exe = '.\src\XTools\bin\x64\Debug\net11.0\win-x64\XTools.exe'
& $exe
```

The solution CLI path above differs from the host output used inside Visual Studio, whose base is `%LOCALAPPDATA%\Programs\XToolsDev\bin`. Confirm the active root in **Settings → My data**. [AppPaths](src/XTools.Core/AppPaths.cs) defines the directory layout.

The profile isolates files. Global hotkeys and the Windows clipboard remain shared. Use disposable clipboard content and avoid competing registrations. For persistence checks, exit from the tray and relaunch from the same PowerShell session. For first-run checks, choose a fresh directory.

## Finish a change

Run the focused checks and the solution suite when shared behavior changes. Inspect the working tree for generated artifacts. Report what changed, the commands run, any failures and which desktop interactions remain unverified. Update the two user guides together for visible behavior and the [plugin guide](xtools-plugins-dev.md) for contract changes.
