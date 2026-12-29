<p align="center">
  <img src="src/XTools/Assets/XTools.svg" width="104" alt="XTools">
</p>

<h1 align="center">XTools</h1>

<p align="center">
  A keyboard launcher for Windows. Press <kbd>Alt</kbd> + <kbd>Space</kbd> to open apps, browse clipboard history or run an extension.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-x64-0078D4" alt="Windows x64">
  <img src="https://img.shields.io/badge/.NET-11-512BD4" alt=".NET 11">
  <img src="https://img.shields.io/badge/UI-AwAUI-8056E8" alt="AwAUI">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-238636" alt="MIT License"></a>
</p>

<p align="center">
  <strong>English</strong> · <a href="README.zh.md">简体中文</a>
</p>

<p align="center">
  <a href="#quick-start">Quick start</a> ·
  <a href="#build">Build from source</a> ·
  <a href="https://github.com/yiszza/XTools/releases">Releases</a> ·
  <a href="xtools-plugins-dev.md">Plugin guide</a>
</p>

## ✨ Features

- 🔍 **App search.** Find desktop shortcuts, Start menu entries and Windows apps by name. Chinese names also support pinyin and initials.
- 🧩 **Extensions.** A single extension can provide direct actions, dynamic result lists and custom panels.
- 🔥 **DLL hot-swapping.** Load, unload, reload and update extension DLLs without restarting XTools.
- 📦 **Extension store.** Install extensions, switch versions, roll back updates or add your own source.
- 📋 **Clipboard tools.** Type `cb` to browse history, or paste text, images or files to find matching commands.
- ⌨️ **Global hotkeys.** Assign shortcuts to individual commands and run actions even when the launcher is hidden.

## 🖼️ Screenshots

| Light mode | Dark mode |
| :---: | :---: |
| [![XTools launcher in light mode](docs/screenshots/home-light.png)](docs/screenshots/home-light.png) | [![XTools launcher in dark mode](docs/screenshots/home-dark.png)](docs/screenshots/home-dark.png) |
| [![Sample file search results in light mode](docs/screenshots/file-search-light.png)](docs/screenshots/file-search-light.png) | [![Sample file search results in dark mode](docs/screenshots/file-search-dark.png)](docs/screenshots/file-search-dark.png) |
| [![Rocket icons in IconPacks.Gallery in light mode](docs/screenshots/iconpacks-gallery-light.png)](docs/screenshots/iconpacks-gallery-light.png) | [![Rocket icons in IconPacks.Gallery in dark mode](docs/screenshots/iconpacks-gallery-dark.png)](docs/screenshots/iconpacks-gallery-dark.png) |

From top to bottom, the home grid, **File Search** with sample data, and **IconPacks.Gallery**. Search for `rocket` in the gallery to compare icon packs and preview a design. Click any screenshot to enlarge it.

<a id="quick-start"></a>

## 🚀 Quick start

1. **Get XTools for Windows x64.** [Build from source](#build) or, when available, download `XTools-<version>-win-x64-Setup.exe` from [Releases](https://github.com/yiszza/XTools/releases). Quit any running instance from the tray before installing.
2. **Open the launcher.** Start XTools and choose **Open launcher** in the welcome window, or press **Alt+Space**. If you have an unpacked build, keep its files together and run `XTools.exe`.
3. **Launch an app.** Type `note`, select Notepad with the arrow keys and press **Enter** to open it.

The welcome window shows your current shortcut. Press **Esc** to dismiss it. Clear the search text and pasted items to return home. The tray menu lets you open Settings or quit XTools.

The launcher resizes to fit the home grid, search results and plugin panels. When the window reaches its size limit, scroll to see the remaining content. On smaller displays, the window fits within the available work area.

<details>
<summary>Installation, updates and uninstall</summary>

Setup installs for your account under `%LOCALAPPDATA%\Programs\XTools` and adds desktop and Start menu shortcuts. When migrating an older script installation, Setup keeps a sibling `XTools.backup-<timestamp>` folder. Review any downgrade warning carefully, since newer extensions may require a newer host. Silent setup (`--silent`) refuses downgrades.

In **Settings → About**, choose **Check for updates**, then **Download update**, then **Restart and update** when ready. XTools checks stable GitHub releases only on request. Uninstalling from Windows Settings preserves your profile, including extensions and clipboard history.

</details>

### Find and expand results

The top row holds up to nine shortcuts, with commands first and apps in the remaining spaces. Use **←** and **→** to pick a shortcut. If the app you want is missing, type more of its name to narrow the search.

Press **↓** to move from the top row to the first result. Each group initially shows up to four matches. Select **Show more** and press **Enter** to expand that group. The list displays up to 100 results across all groups.

You can start navigating while extensions are still searching. If another group appears above the result you selected, XTools keeps that result selected as long as it remains in the list.

### More things to try

| Try | What happens |
| --- | --- |
| Enter `cb` | Browse clipboard history. Select an entry and press Enter to copy it back to the clipboard |
| Type a phrase and choose **Web search** | Opens a Bing search for that text in your browser |
| Enter `settings` | Open Settings to change the launcher shortcut, appearance, language or startup behavior |
| Press **Ctrl+V** with one line of text | Insert it at the cursor or replace the selection |
| Press **Ctrl+V** with an image or files on the clipboard | Find installed commands that accept the pasted items |
| Paste several lines of text | XTools passes the text to the command with its indentation and trailing line breaks intact |

## ⌨️ Keyboard shortcuts

| Key | Behavior |
| --- | --- |
| **Alt+Space** | Show or hide the launcher with the default shortcut |
| **Arrow keys** | Navigate the home grid. In search, use Left/Right on the command strip and Up/Down in the results |
| **Tab** / **Shift+Tab** | Move forward or backward on the home grid or switch focus between search sections |
| **Enter** | Run the selected command, open an app or activate a result |
| **Ctrl+F** in Settings | Search settings and press **Enter** to open the first match |
| **Backspace** with an empty search box | Remove the last input chip, or leave the plugin panel if the launcher search box has focus |
| **Esc** | Leave the plugin panel. In the launcher, each press removes one chip, clears the remaining text or hides the empty launcher, in that order |

A long line that no longer fits in the search box appears as a text chip. The command still receives the full text. Inside a plugin’s own text field, **Backspace** edits the text and **Esc** returns to the previous search.

## 🧩 Extensions

> Extensions run inside the XTools process. Install only packages you trust.

Install extensions built for XTools contract v2. The install preview checks the entry DLL’s contract and AwAUI.UI references. If it reports a version mismatch, choose a compatible build of the extension. Editing `plugin.json` alone cannot change the DLL’s dependencies.

### Command types

One extension can provide several kinds of commands. Each command declares its interaction style through `returnType` in `plugin.json`.

| Type | `returnType` | How it works |
| --- | --- | --- |
| Action | `action` | Runs immediately, for example to copy selected text to the clipboard. |
| Results | `results` | Updates a list as you type. Select a result to act on it, such as opening a matching file. |
| UI | `ui` | Displays a custom AwAUI layout below the search box, such as an icon gallery with a live preview. |

### Installation and shortcuts

- **From the store** — Open **Settings → Extension store**, choose an extension and install the newest compatible version.
- **From a folder** — Extract the package. In **Settings → Installed extensions → Install from folder**, select the directory that directly contains `plugin.json`, the entry DLL and its dependencies. Check the name and version before installing.
- **With a shortcut** — Open **Settings → Global hotkeys**, find a command and choose **Assign**. Actions can run in the background. Commands with a panel or results list open the launcher.

### Hot-swapping extension DLLs

XTools loads each external extension DLL in a collectible `AssemblyLoadContext`. You can install, enable, disable or update extensions without restarting XTools. Reloading unloads the old instance, loads the DLL again if the extension is enabled, and refreshes the command list.

If you changed files in the installed folder, open **Settings → Installed extensions** and choose **Reload** from the extension’s menu. If you rebuilt the extension in a separate output folder, install it again from that folder. The menu also offers rollback when a previous version is available.

<details>
<summary>Extension settings, rollback and hotkeys</summary>

Open the extension's details. The overview displays its packaged README when available. An enabled, loaded extension can also provide a **Settings** tab for its own options. Relative links to other `.md`/`.markdown` files inside the extension folder open directly in the same README view; external links still open through the system browser.

When you open a plugin panel, XTools chooses the window width based on its content. The window adjusts its height as results load or you expand and collapse details.

Disabled extensions stay disabled after updates and rollbacks.

Open **Settings → Global hotkeys**, search for the plugin or command, and choose **Assign** or **Change**. Press the desired combination, or Esc to cancel. **Remove** leaves the command unbound. **Restore default** uses the shortcut supplied by the plugin, if any. The launcher's own shortcut is separate and can be changed under **General**.

</details>

<details>
<summary>Store sources and version selection</summary>

**Settings → Extension store** uses [XTools.Store](https://github.com/yiszza/XTools.Store) by default. To switch sources, expand **Plugin source**, enter a public GitHub repository URL, an HTTPS URL ending in `/index.json`, or a local store directory and choose **Refresh**. GitHub sources use the default branch. The store fetches indexes and icons when browsing and downloads a README when you open it.

The default action installs the highest compatible version. Open **Versions** to see the recommended release, compatibility, dates and changes, or select an older version. Before updating or downgrading, check the source and both version numbers in the confirmation window. Updates reuse matching files. If verification fails, refresh and retry. SHA256 checks cannot establish publisher identity, so check the source before switching stores.

Legacy stores still support `plugins/<id>/plugin.json`. Use the HTTPS clone URL ending in `.git` for a legacy GitHub repository without an index. To install one plugin locally, select the version directory containing `plugin.json`.

</details>

### Extension development

Build your first extension with the [Quick Note walkthrough](xtools-plugins-dev.md#build-and-install-quick-note), including a settings page and a global shortcut.

## 🔒 Clipboard privacy

Want an empty search box but still need `cb`? In **Settings → General**, turn off **Auto-paste into the search box** and leave **Record clipboard history** on.

| Setting | Default | Effect |
| --- | --- | --- |
| Auto-paste into the search box | Everything | Choose **Off**, **Images and files only** or **Everything** to control what appears when you open XTools. |
| Record clipboard history | On | Keep up to 60 recent entries locally. Large items have additional size limits. File entries store paths, so moving or deleting a file can break the entry. |

If you copy sensitive data, turn off recording and choose **Clear** to remove saved entries, recovery copies and images. This leaves the current Windows clipboard intact.

<details>
<summary>Local files and troubleshooting</summary>

Open **Settings → My data** to locate the active profile. The default root is `%LOCALAPPDATA%\XTools`. Set `XTOOLS_DATA_DIR` before launch to [use an isolated profile](AGENT.md#isolated-desktop-tests-and-ui-screenshots).

| Path relative to the profile | Contents |
| --- | --- |
| `config/settings.json` | Appearance, language, shortcuts, clipboard preferences and store source |
| `data/usage.json` | Usage records for ranking and home items |
| `data/clipboard-history.json`, `data/clipboard-images/` | Saved history and image files |
| `plugins/` | Installed versions and the installation index |
| `plugins-data/<id>/` | Per-plugin settings and files, retained on uninstall |
| `store/` | Repository cache, catalog and synchronization state |
| `temp/paste/`, `logs/` | Temporary paste files and diagnostic logs |

If a shortcut fails, open Settings from the tray and try an unused combination. If a command is missing, check that the extension is enabled and clear any pasted items that may exclude it. If a store refresh is empty, check the source directory level and inspect the logs for validation errors.

</details>

<a id="build"></a>

## 🛠️ Build from source

Use Windows x64 and a stable .NET SDK in the 11.0.1xx feature band selected by [global.json](global.json). Run PowerShell from the repository root. The build copies the native pinyin DLL when present. If it is missing, see [Native pinyin](AGENT.md#native-pinyin).

```powershell
dotnet --version
dotnet build .\XTools.sln
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
dotnet test .\XTools.sln --no-build
```

Run `.\src\XTools\bin\x64\Debug\net11.0\win-x64\XTools.exe` after a successful Debug solution build. A second launch from the same executable path signals the existing instance. To use a different data directory, exit that instance first.

See the [contributor guide](AGENT.md) for the project structure and test instructions.

<details>
<summary>Windows installer, release notes and updates</summary>

In **Actions → Windows Setup → Run workflow**, select a branch and run the workflow. Download the `XTools-<version>-win-x64` artifact from the run summary. Manual runs only build and test the package.

To publish, set the three-part host version in `Directory.Build.props`, commit the changes and push a matching tag on that commit. For example, for version `0.1.0` use the following commands.

```powershell
git tag v0.1.0
git push origin v0.1.0
```

The [workflow](.github/workflows/windows-setup.yml) runs the Release tests, builds Setup and the update packages, verifies checksums and publishes the files as individual GitHub Release assets. It generates a delta when the highest previous stable release has a matching full package. The tag must match the host version and be newer than published stable versions. Only the publishing job needs write access, using the built-in `GITHUB_TOKEN`.

### Release notes

Write English Markdown in [`docs/releases/<version>.md`](docs/releases/0.1.0.md) without the `v` prefix. If the file is missing or empty, the build groups non-merge commit subjects since the previous stable release by `feat`, `fix`, `perf`, `docs` and other changes. Keep commit subjects in English for this fallback. GitHub and **Settings → About → Release notes** use the same Markdown from the update package.

### Local build

On Windows x64 with the repository SDK and the Windows .NET Framework compiler, run the following from the repository root. The script restores the pinned Velopack tool and publishes a self-contained host.

```powershell
.\tools\build-setup.ps1
```

For a local delta package, use `.\tools\build-setup.ps1 -PreviousReleaseDir .\artifacts\releases` with an earlier full package in that directory. Keep the full package for users who skip releases.

If publishing manually, attach **all files in `artifacts\releases`** to a stable GitHub release tagged `v<version>`. Include the guarded installer, `releases.win.json`, the original full and optional delta packages, and `SHA256SUMS.txt`. The script archives the previous output in `artifacts\setup`. Do not distribute intermediate installers from there. The build does not sign or upload files. Windows may warn about an unknown publisher.

</details>

<details>
<summary>Publish and install a development build for the current user</summary>

The following developer workflow produces a directory build without online updates. The copy script refuses to overwrite a Setup-managed installation.

The [publish script](tools/publish-host.ps1) creates a self-contained Windows x64 build. The optional [install script](tools/install-host.ps1) copies it to `%LOCALAPPDATA%\Programs\XTools`. Exit any instance running from that directory first.

**Use dedicated output directories.** Publishing clears `artifacts\host` by default. Installation mirrors the source and removes files found only in the destination. Omit `-NoLaunch` to start the installed copy immediately.

```powershell
.\tools\publish-host.ps1
.\tools\install-host.ps1 -NoLaunch
```

</details>

## 📄 License

XTools is released under the [MIT License](LICENSE).
