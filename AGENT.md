Working on XTools

[User guide](README.md) · [Chinese user guide](README.zh.md) · [Plugin development](xtools-plugins-dev.md)

XTools is a Windows x64 desktop launcher. The solution contains the AwAUI desktop host, reusable services, AwAUI plugin contracts (v2), built-in commands, localization and four test projects. Avalonia and XAML (`.axaml`) are completely removed from the host and probes; do not reintroduce them. Use this guide to locate the code that owns a behavior, choose the relevant tests and verify the result in an isolated profile.

## Before editing

1. Run `git status --short` and inspect the relevant diffs, including untracked files. Preserve unrelated work (such as local untracked directories). Follow the implementation and its callers in the current checkout.
2. Identify the smallest reproducible input or sequence of UI actions. For a defect, capture the failing case in the test project closest to the behavior.
3. Check [global.json](global.json), [Directory.Build.props](Directory.Build.props) and the affected project file before changing build options. The repository uses nullable reference types, implicit usings and preview C#. Keep package versions in [Directory.Packages.props](Directory.Packages.props).
4. Follow [.editorconfig](.editorconfig) for UTF-8, CRLF, indentation and final newlines. Keep generated output, local profiles, logs and captures out of source changes.

## UI architecture and style rules (mandatory)

- **Write host UI in `.awaui` files**, not in C# code. Put markup under `src/XTools/Desktop/Views/` (top-level views, `Components/`, `Pages/`, `Dialogs/`).
- **Put state, event handlers and lifecycle logic in `.awaui.cs` code-behind.** Do not construct host screen view trees in C#. (Non-visual `Component` subclasses that draw custom pixels such as `AccentWheel`, or the plugin contract factories in `XTools.Contracts`, are the exceptions.)
- **Extract styles into shared CSS classes** in `src/XTools/Styles/` (`Base.css`, `Launcher.css`, `Settings.css`, `Dialogs.css`, `Contract.css`). Every stylesheet is registered once via `<AwAUIGlobalStylesheet>` in [XTools.csproj](src/XTools/XTools.csproj). Reference classes with `class` / `Class` in markup and compose state classes such as `is-active` or `is-selected`.
- **Do not write inline `style=` or `Style=` in `.awaui` markup, and do not repeat inline CSS strings in C#.** Theme colors and Fluent/Arc variables are set centrally by [DesktopTheme](src/XTools/Desktop/DesktopTheme.cs) through `--xt-*` / `--aw-*` custom properties on the window root. The only acceptable runtime style overrides are genuinely dynamic values such as CSS variables, a live color-preview swatch, or a plugin explicitly passing non-default parameters to `LayoutBuilder`.

### AwAUI markup generator rules

`AwAUI.Markup` generates `public partial class X : Component` from each `.awaui` file.

1. Declare public props inside `@code { ... }` (used for `PropsEqual` / `AdoptProps`). Use public types for public props: host windows take `public object App { get; set; }`, and code-behind casts once with `private LauncherApplication AppCore => (LauncherApplication)App;`.
2. Keep mutable instance fields in `.awaui.cs`, not inside `@code`, so `AdoptProps` never overwrites them.
3. `OnMount` runs **after** the first `Build()`. Any ViewModel or state accessed by `Build()` must be created lazily (for example `private XxxViewModel Vm => _vm ??= CreateViewModel();`) or in a field initializer, never initialized only in `OnMount`.
4. Keep `@using AwAUI.UI` **out** of `_Imports.awaui`. That keeps `<Button>` bound to the Fluent button (`AwAUI.Controls.Button`, with `IsAccent` and `IsEnabled`; size via CSS classes, it has no `MinWidth` property). Use fully qualified native tags when needed: `<AwAUI.UI.Input>` (for `OnPaste`, `OnKeyDownCapture`, `ScrollController`) and `<AwAUI.UI.Div>`. Images use `<img src="...">`, not `<image>`.
5. Give every direct child of a `@foreach` loop an `@key`. Use `Ref<Element>` for `@ref` and pattern-match to runtime `InputElement` for text selection/focus APIs. In `@(...)` C# expressions HTML entities are not decoded—use `"\uE70D"` or an `@if` markup branch with `&#xE70D;` text. For Fluent icon glyphs set a CSS class with `font-family: "Segoe Fluent Icons"` (such as `.xt-symbol`, `.xt-nav-glyph`), and put two `<text>` children in a Fluent button when you need icon + label spacing.

## Build and test

Run PowerShell from the repository root on Windows x64. The SDK selector accepts stable patches in the .NET 11.0.1xx feature band. The solution build supplies the binaries used by `--no-build` (with solution Platform=x64 the exe lands in `src/XTools/bin/x64/Debug/net11.0/win-x64/XTools.exe`). Rebuild after changes or omit that flag.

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

If `vstest.console` cannot connect to `testhost` on a machine whose loopback TCP is filtered by a VPN/TUN/security driver, run the xUnit tests directly in-process instead of sockets: run `tests/XTools.Ui.Tests/bin/x64/Debug/net11.0/win-x64/XTools.Ui.Tests.exe` directly (xUnit v3 in-process runner), and run the xUnit v2 assemblies with `xunit.runner.console`'s `xunit.console.dll` (`dotnet exec --roll-forward LatestMajor <xunit.console.dll> <test.dll> -noColor -parallel none`). Note that `xunit.console.dll` loads assemblies into its own `Xunit.AssemblyHelper` load context, so tests asserting `AssemblyLoadContext.Default` must be verified in a process whose entry assembly runs in Default (like the real host or an apphost).

The probe plugins are separate projects (`tests/Probe.Basic`, `tests/Probe.PureCode`, `tests/Probe.ComponentLayout`). Build the relevant probe directly when changing contracts, assembly resolution or layouts. For a working package and manual checks, see [Quick Note](xtools-plugins-dev.md#build-and-install-quick-note).

## Where behavior lives

| Area | First files to inspect | Test coverage under `tests/` |
| --- | --- | --- |
| Startup, tray and process lifetime | [Program](src/XTools/Program.cs), [LauncherApplication](src/XTools/Desktop/LauncherApplication.cs), [AppHost](src/XTools/Hosting/AppHost.cs), [SingleInstance](src/XTools/Platform/SingleInstance.cs) | `XTools.Ui.Tests/LifecycleTests.cs` and a desktop run |
| Launcher window & search UI | [LauncherView](src/XTools/Desktop/Views/LauncherView.awaui), [LauncherView code-behind](src/XTools/Desktop/Views/LauncherView.awaui.cs), [KeyboardRouter](src/XTools.Core/Input/KeyboardRouter.cs), [MainViewModel.Input](src/XTools/ViewModels/Main/MainViewModel.Input.cs) | `SearchAndSettingsTests`, `CommandActivationTests`, `AwAUIHeadlessComponentTests` |
| Ranking, pinyin and search results | [SearchService](src/XTools.Core/Search/SearchService.cs), [SearchCoordinator](src/XTools/ViewModels/Main/SearchCoordinator.cs), [UsageTracker](src/XTools.Core/Usage/UsageTracker.cs) | `SearchServiceTests`, `PinyinMatcherTests`, `SearchCoordinatorTests` |
| Launcher tiles, rows and icons | [LauncherTile](src/XTools/Desktop/Views/Components/LauncherTile.awaui), [LauncherResultRow](src/XTools/Desktop/Views/Components/LauncherResultRow.awaui), [IconView](src/XTools/Desktop/Views/Components/IconView.awaui), [IconService](src/XTools/Platform/IconService.cs) | `ResultNavigationTests`, `IconServiceTests`, `AwAUIHeadlessComponentTests` |
| App discovery and built-ins | [AppShortcutIndex](src/XTools/Platform/AppShortcutIndex.cs), [built-in manifest](src/XTools.Builtin/builtin.plugin.json), [handler registration](src/XTools.Builtin/BuiltinPlugin.cs) | `AppsFolderTests` and `XTools.Builtin.Tests` |
| Clipboard and pasted images | [ClipboardHistoryService](src/XTools/Platform/ClipboardHistoryService.cs), [ClipboardHistory](src/XTools.Builtin/ClipboardHistory.cs), [input contracts](src/XTools.Contracts/Inputs.cs) | `ClipboardHistoryTests`, `ThumbnailTests` |
| Plugins and packages | [contracts](src/XTools.Contracts), [manifest parsing](src/XTools.Core/Manifest), [runtime](src/XTools.Core/Plugins), [store](src/XTools.Core/Store/StoreService.cs) | `ContractsTests`, `ManifestTests`, `PluginInvocationTests`, `PluginReadmeTests`, `RobustnessTests` |
| Plugin UI layouts & lifecycle | [LauncherLayoutController](src/XTools/Desktop/LauncherLayoutController.cs), [Layout](src/XTools.Contracts/Layout.cs), [LayoutBuilder](src/XTools.Contracts/LayoutBuilder.cs), [PluginSettingsPanel](src/XTools/Desktop/Views/Components/PluginSettingsPanel.awaui.cs), [PluginLoadContext](src/XTools.Core/Plugins/PluginLoadContext.cs) | `LayoutBuilderTests`, `PluginDetailsWindowTests`, headless component tests |
| Settings window and pages | [SettingsView](src/XTools/Desktop/Views/SettingsView.awaui), `src/XTools/Desktop/Views/Pages/`, [DesktopDialogs](src/XTools/Desktop/DesktopDialogs.cs), [Dialogs](src/XTools/Desktop/Views/Dialogs), [DesktopTheme](src/XTools/Desktop/DesktopTheme.cs), [AccentWheel](src/XTools/Desktop/AccentWheel.cs) | `SettingsNavigationTests`, `AccentPickerTests`, `Hotkey` and `Store` tests |
| Stylesheets | `src/XTools/Styles/*.css` registered in [XTools.csproj](src/XTools/XTools.csproj) | Screenshot capture via isolated profile |

## Trace a change across layers

### Search and activation

1. Check the text and pasted items produced by `MainViewModel.BuildInput`. The input may include chips that remain after the visible text changes. Single-line text that exceeds 256 UTF-16 code units or overflows the search box collapses to a chip via `CollapseOverflowIfNeeded` in [LauncherView code-behind](src/XTools/Desktop/Views/LauncherView.awaui.cs).
2. Check `SearchService.AcceptsInput` before changing scoring. Inspect the indexed names, localized variants, keywords and usage data. File filters apply to every file in a batch.
3. Check [SearchCoordinator](src/XTools/ViewModels/Main/SearchCoordinator.cs) for query cancellation and group updates. Reproduce rapid typing or clearing while results are pending. A stale completion must not replace a newer query.
4. Compare [result presentation](src/XTools/ViewModels/Main/MainViewModel.Results.cs) with [activation](src/XTools/ViewModels/Main/MainViewModel.Activation.cs). Preserve item IDs through sorting and expansion. Verify the resulting action in [WindowService](src/XTools/Platform/WindowService.cs).

### Launcher rendering and regression checks

[LauncherView](src/XTools/Desktop/Views/LauncherView.awaui) keys each tile and result row by its view model. Each mount creates a [ComponentRefresh](src/XTools/Desktop/Views/ComponentRefresh.cs) scope for model and collection notifications. Disposing the scope removes subscriptions and ignores queued callbacks from that mount. Keep selection, hover and icon updates local to the affected children. [IconView](src/XTools/Desktop/Views/Components/IconView.awaui.cs) also switches subscriptions when AwAUI adopts a new `Item` on a mounted component.

- **Home and shortcuts.** [RebuildHome](src/XTools/ViewModels/Main/MainViewModel.Home.cs) ranks candidates from a usage snapshot and reuses unchanged tiles. Clearing a query and refreshing an unchanged grid should produce zero `RecentItems` collection changes. The command strip builds tiles for up to nine commands and fills unused slots with apps. Apply this limit after ranking so a narrower query can surface a previously hidden command.
- **Results.** Check [row reuse](src/XTools/ViewModels/Main/MainViewModel.Results.cs) with two groups that finish in reverse order. Select a row before the second group arrives, then verify that Enter activates the same ID. The cache key includes the command instance so a plugin reload cannot reuse old rows. Empty IDs fall back to position and the expansion row has a distinct key. See the [plugin guidance on result IDs and scores](xtools-plugins-dev.md#result-lists).
- **Icons.** [IconCarrierViewModel](src/XTools/ViewModels/IconCarrierViewModel.cs) ignores late loads when the icon changes. Try switching a row from a file icon to an emoji and back. [IconService](src/XTools/Platform/IconService.cs) shares pending loads by case-insensitive path and physical pixel size. Its LRU cache holds up to 240 entries including misses. Idle release reduces the limit to 120 until the launcher resumes.

After a Debug solution build, run the focused tests from the repository root.

```powershell
.\tests\XTools.Ui.Tests\bin\x64\Debug\net11.0\win-x64\XTools.Ui.Tests.exe -noColor -parallel none `
    -class XTools.Ui.Tests.AwAUIHeadlessComponentTests `
    -class XTools.Ui.Tests.CommandActivationTests `
    -class XTools.Ui.Tests.ResultNavigationTests `
    -class XTools.Ui.Tests.SearchCoordinatorTests `
    -class XTools.Ui.Tests.IconServiceTests
```

#### Measuring keyboard navigation allocations

A local Windows x64 Debug run on `experiment/awaui` with .NET SDK 11.0.101 measured **7,782,600 bytes before** and **500,360 bytes after** the launcher changes per 40 key presses, a 93.6% reduction. These figures cover managed allocations on the calling thread. They do not measure total process memory or input latency.

To repeat the comparison, use a temporary probe in [AwAUIHeadlessComponentTests](tests/XTools.Ui.Tests/AwAUIHeadlessComponentTests.cs) before and after a change. Expand a single 100-item group before mounting the launcher in `WithHost`. Start with the first row selected. In each pass, use `Press` to send 20 pairs of Down and Up and take the difference between `GC.GetAllocatedBytesForCurrentThread()` readings around the loop. Check that the first row is still selected. Discard the warm-up pass and compare the median of three further passes under the same SDK and build configuration.

### Hotkeys

The launcher shortcut uses [HotkeyPreferenceSync](src/XTools.Core/Settings/HotkeyPreferenceSync.cs) with AwAUI's global shortcut (`DesktopShortcut`). A successful registration writes the effective gesture to settings. On failure, check both the active shortcut and the stored value.

For command shortcuts, trace [gesture parsing](src/XTools.Core/Settings/HotkeyGesture.cs), [command preferences](src/XTools/ViewModels/Settings/HotkeyPageViewModel.cs), `ResolveBindings` and `OnCommandHotkey` in [CommandHotkeyController](src/XTools/Desktop/CommandHotkeyController.cs), then [native registration](src/XTools/Platform/HotkeyService.cs) (Win32 message-only HWND per command binding, with a capture callback so recording a hotkey does not fire commands). Preserve the distinction between an absent override and an empty override.

Test [command dispatch](xtools-plugins-dev.md#command-hotkeys) for action, results and UI separately. Cover conflicting bindings, removal, reset, plugin disable and re-enable, and an action triggered over an existing layout. Headless tests can exercise dispatch. A desktop run is needed to confirm actual Windows registration and focus changes.

### Plugin settings and lifecycle

The manifest, handler dictionary and return interface must agree. [PluginManager](src/XTools.Core/Plugins/PluginManager.cs) serializes changes and publishes the command index. [PluginRuntimeService](src/XTools.Core/Plugins/PluginRuntimeService.cs) builds and validates entries, loads plugins and coordinates unload. Normal unload reads collection status from a weak reference on demand. Only the hot-swap checks force collection to verify that the load context can be reclaimed. Review [PluginInvocationService](src/XTools.Core/Plugins/PluginInvocationService.cs) for cancellation, timeouts and failure counting. Current contract version is **2.0.0** (`ContractVersion.Major = 2`); manifests with a different major version are rejected. [PluginPackage](src/XTools.Core/Plugins/PluginPackage.cs) reads the entry DLL’s direct contract and UI references before replacing an installed plugin.

Keep `AssemblyVersion` at `2.0.0.0` throughout v2. Review [the public API baseline](src/XTools.Contracts/PublicAPI.Shipped.txt) and put deliberate additions in `PublicAPI.Unshipped.txt`. Use `minHostVersion` for required new features. Follow the [v2 release checks](docs/contract-v2.md) with a saved reference package and previously compiled probes.

- For launcher UI, [PluginLayoutHost](src/XTools/Desktop/Views/Components/PluginLayoutHost.awaui) renders `ILayout.BuildNode()` (defaults to `Root`) and refreshes on `LayoutInvalidated`. `ILayoutContext.ResolveThemeColor(token, fallback)` reads the active host CSS theme token for generated SVG/image fills; the default contract implementation returns the fallback. Hosting plain node trees via `BuildNode()` avoids caching plugin `Component` types in window `UIRoot._styledTypes` (which would otherwise pin plugin `AssemblyLoadContext`s across hot reloads). Also check [LauncherLayoutController](src/XTools/Desktop/LauncherLayoutController.cs) for closing a session, restoring search text, dispatching `Close(CommandAction)` and disposing the layout (5-second timeout). [LauncherView](src/XTools/Desktop/Views/LauncherView.awaui.cs) measures the content.
- Each mounted launcher or settings layout registers a completion task with its owner. `PluginLayoutHost.OnUnmount` completes it after removing the event subscription. The owner waits up to two seconds for detachment before disposing the layout. The runtime bounds each asynchronous close callback at ten seconds so a stalled dispatcher cannot hold the manager lock indefinitely.
- For settings, trace `GetSettingsPage` in [PluginManager](src/XTools.Core/Plugins/PluginManager.cs), the [extensions page](src/XTools/Desktop/Views/Pages/ExtensionsPageView.awaui.cs) and [PluginSettingsPanel](src/XTools/Desktop/Views/Components/PluginSettingsPanel.awaui.cs). Test opening details twice, saving a change, closing the page and unloading while the page is mounted (`DisposeAsync` timeout 3 seconds).
- Host-owned assemblies (`XTools.Contracts`, `AwAUI*`, `AwA.Arc*`) must resolve from `AssemblyLoadContext.Default` in [PluginLoadContext](src/XTools.Core/Plugins/PluginLoadContext.cs) so plugins share the host's `Node` types even if their build output contains copies of those DLLs.
- For installation changes, inspect [PluginManager.Install](src/XTools.Core/Plugins/PluginManager.Install.cs) and [InstalledPluginsStore](src/XTools.Core/Plugins/InstalledPluginsStore.cs). Verify a fresh install, a same-version local reinstall, a failed update and a rollback. Check the command index and the persisted version after each operation.

### Localization and UI

Update [English](src/XTools.Localization/Translations/xtools_i18n.toml) and [Chinese](src/XTools.Localization/Translations/xtools_i18n_zh.toml) keys together. Preserve format argument positions. For built-ins, also check the localized command names in the manifest. Verify both languages with long strings, narrow layouts and keyboard navigation. AwAUI views read `Strings.*.CurrentValue` during render and listen to `LocalizationHost.CultureChanged` (or re-invalidate on language change) to refresh text. Keep control access on the UI thread and cancel work owned by a closing view.

### Native pinyin

The [Rust library](native/XTools.PinyinNative/src) returns readings. [PinyinNative](src/XTools.Core/Search/PinyinNative.cs) reads the native output and [PinyinMatcher](src/XTools.Core/Search/PinyinMatcher.cs) scores matches. [Directory.Build.targets](Directory.Build.targets) copies `native/XTools.PinyinNative/xtools_pinyin_native.dll` into build and publish outputs when present.

A normal build can use the existing DLL. When the DLL is missing or the Rust source changes, use a Windows x64 Rust toolchain with Cargo and run the following. The script replaces the DLL in the native project directory.

```powershell
.\tools\build-pinyin-native.ps1
dotnet build .\XTools.sln
dotnet test .\tests\XTools.Core.Tests --filter "FullyQualifiedName~PinyinMatcherTests"
```

## Isolated desktop tests and UI screenshots

Start a fresh PowerShell session after a Debug solution build. Exit any instance running from the same executable path first. [AppInfo](src/XTools.Core/AppInfo.cs) derives the single-instance identity from the executable path. Changing the environment variable alone cannot change the profile of an existing process.

```powershell
$env:XTOOLS_DATA_DIR = Join-Path $PWD ('.tmp\profile-' + [guid]::NewGuid().ToString('N'))
$exe = '.\src\XTools\bin\x64\Debug\net11.0\win-x64\XTools.exe'
& $exe
```

The profile isolates files. Global hotkeys and the Windows clipboard remain shared. Use disposable clipboard content and avoid competing registrations. For persistence checks, exit from the tray and relaunch from the same PowerShell session. For first-run checks, choose a fresh directory.

For automated desktop screenshots, set `XTOOLS_UI_CAPTURE` to an output PNG path and optionally `XTOOLS_UI_QUERY` (`""` for home, search text, `settings:general`, `settings:custom`, `settings:hotkey`, `settings:extensions`, `settings:data`, `settings:about`, `layout:<commandKey>`, `plugin-settings`, `plugin-detail`, `install-preview`, `readme`, `welcome`), `XTOOLS_UI_THEME` (`light` or `dark`), and `XTOOLS_CAPTURE_PLUGIN` (folder of an external plugin to install first). The app mounts the scene, waits, captures via `CaptureSnapshot` and quits cleanly. For layout captures also set `XTOOLS_UI_LAYOUT_INPUT` (initial command text) or `XTOOLS_UI_LAYOUT_FILE` (an SVG attachment path). `XTOOLS_UI_QUERY=hotswap:<packageFolder>` runs [LauncherApplication.HotSwap](src/XTools/Desktop/LauncherApplication.HotSwap.cs), which writes a JSON report and screenshots to the `XTOOLS_UI_CAPTURE` path and can load additional packages through `XTOOLS_HSWAP_PLUGIN_B`, `XTOOLS_HSWAP_PLUGIN_B2`, `XTOOLS_HSWAP_MARKER_B`, `XTOOLS_HSWAP_MARKER_B2`, `XTOOLS_HSWAP_SAMPLE_SVG`, `XTOOLS_HSWAP_VERSION_A` and `XTOOLS_HSWAP_VERSION_B`.

The Visual Studio host output directory is `%LOCALAPPDATA%\Programs\XToolsDev\bin`. Confirm the active data root in **Settings → My data**. [AppPaths](src/XTools.Core/AppPaths.cs) defines the directory layout.

## Finish a change

Run the focused checks and the solution suite when shared behavior changes. Inspect the working tree for generated artifacts and inline styles. Report what changed, the commands run, any failures and which desktop interactions remain unverified. Update the two user guides together for visible behavior and the [plugin guide](xtools-plugins-dev.md) and `src/XTools.Contracts/README.md` for contract changes.
