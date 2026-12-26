# XTools

[中文](README.zh.md) · [Plugin development](xtools-plugins-dev.md) · [Contributor guide](AGENT.md)

XTools is a Windows x64 launcher built with .NET and Avalonia. Press **Alt+Space** to search for an app, calculate a value, retrieve clipboard entries or run a plugin. Commands can act on text, images and files.

| Light mode | Dark mode |
| :---: | :---: |
| [![XTools launcher in light mode](docs/screenshots/home-light.png)](docs/screenshots/home-light.png) | [![XTools launcher in dark mode](docs/screenshots/home-dark.png)](docs/screenshots/home-dark.png) |
| [![Sample file search results in light mode](docs/screenshots/file-search-light.png)](docs/screenshots/file-search-light.png) | [![Sample file search results in dark mode](docs/screenshots/file-search-dark.png)](docs/screenshots/file-search-dark.png) |

The second row shows the **File Search** plugin with sample file names, paths and sizes.

## Get started

If you have a published build, keep its files together and run **XTools.exe**. The welcome window shows your shortcut on first launch. Choose **Open launcher** to try it or press Esc to dismiss the window. XTools stays in the system tray. You can open Settings or exit from the tray menu. To run the repository checkout, follow [Build from source](#build-from-source).

Press **Alt+Space** and try the examples below. Clear the search box and any pasted items to return to the home grid.

| Try | What happens |
| --- | --- |
| Type part of an app name | XTools searches Start menu and desktop shortcuts and apps listed by Windows. Chinese names also support pinyin and initials |
| Enter `12*(3+4)` | Select the calculator result and press Enter to copy `84` |
| Enter `cb` | Browse clipboard history. Select an entry and press Enter to copy it back to the clipboard |
| Type a phrase and choose **Web search** | Opens a Bing search for that text in your browser |
| Enter `settings` | Open Settings to change the launcher shortcut, appearance, language or startup behavior |
| Press **Ctrl+V** with an image or files on the clipboard | Find installed commands that accept the pasted items |
| Paste several lines of text | XTools passes the text to the command with its indentation and trailing line breaks intact |

### Keyboard navigation

| Key | Behavior |
| --- | --- |
| **Alt+Space** | Show or hide the launcher with the default shortcut |
| **Arrow keys** | Navigate the home grid. In search, use Left/Right on the command strip and Up/Down in the results |
| **Tab** / **Shift+Tab** | Move forward or backward on the home grid or switch focus between search sections |
| **Enter** | Run the selected command, open an app or activate a result |
| **Esc** | Leave a plugin layout or close the launcher |

Inside a plugin layout, its controls handle normal keyboard input. Esc remains available to leave the layout.

## Choose what happens to clipboard content

**Settings → General** has two independent controls.

- **Auto-paste into the search box** decides what appears when the launcher opens. Choose **Off**, **Images and files only** or **Everything**. The default is Everything.
- **Record clipboard history** saves recent text, images and file entries locally. It is on by default. The history holds up to 60 entries. Large items have additional limits. File entries refer to paths, so moving or deleting a file can make an entry unusable. Clearing history removes saved entries, recovery copies and history images. The current Windows clipboard stays available.

For a blank search box with history still available through `cb`, turn off auto-paste only. If you frequently copy sensitive material, disable recording and use **Clear** to remove saved history. Clearing XTools history and changing the Windows clipboard are separate operations.

## Install and configure extensions

Extensions run inside the XTools process. Install only packages you trust.

When you open a plugin panel, XTools chooses the window width based on its content. The window adjusts its height as results load or you expand and collapse details.

### Install from a folder

1. Locate the folder containing `plugin.json`, the entry DLL and any private dependencies. Extract an archive first.
2. Open **Settings → Installed extensions → Install from folder**. Select that folder and check the preview before confirming.
3. Open the extension's details. The overview displays its packaged README when available. An enabled, loaded extension can also provide a **Settings** tab for its own options. Relative links to other `.md`/`.markdown` files inside the extension folder open directly in the same README view; external links still open through the system browser.
4. Use the extension actions to reload it after changing installed files, disable it temporarily or roll back when a previous version is available. Disabled extensions stay disabled after updates and rollbacks. To use a rebuilt local package, install the new folder again.

### Use an extension store

**Settings → Extension store** uses `https://github.com/yiszza/XTools.Store` by default. To switch sources, expand **Plugin source**, enter a public GitHub repository URL, an HTTPS URL ending in `/index.json`, or a local store directory and choose **Refresh**. GitHub sources use the default branch. The store fetches indexes and icons when browsing and downloads a README when you open it.

The default action installs the highest compatible version. Open **Versions** to see the recommended release, compatibility, dates and changes, or select an older version. Before updating or downgrading, check the source and both version numbers in the confirmation window. Updates reuse matching files. If verification fails, refresh and retry. SHA256 checks cannot establish publisher identity, so check the source before switching stores.

Legacy stores still support `plugins/<id>/plugin.json`. Use the HTTPS clone URL ending in `.git` for a legacy GitHub repository without an index. To install one plugin locally, select the version directory containing `plugin.json`.

### Assign a global command shortcut

Open **Settings → Global hotkeys**, search for the plugin or command, and choose **Assign** or **Change**. Press the desired combination, or Esc to cancel. **Remove** leaves the command unbound. **Restore default** uses the shortcut supplied by the plugin, if any. The launcher's own shortcut is separate and can be changed under **General**.

An action can run directly while the launcher is hidden. A plugin interface or results command opens the launcher. For a complete example with editable settings and a shortcut, see [Quick Note](xtools-plugins-dev.md#build-and-install-quick-note).

## Build from source

Use Windows x64 and a stable .NET SDK in the 11.0.1xx feature band selected by [global.json](global.json). Run PowerShell from the repository root. The build copies the native pinyin DLL when present. If it is missing, see [Native pinyin](AGENT.md#native-pinyin).

```powershell
dotnet --version
dotnet build .\XTools.sln
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
dotnet test .\XTools.sln --no-build
```

Run `.\src\XTools\bin\x64\Debug\net11.0\win-x64\XTools.exe` after a successful Debug solution build. A second launch from the same executable path signals the existing instance. To use a different data directory, exit that instance first.

### Publish and install for the current user

The [publish script](tools/publish-host.ps1) creates a self-contained Windows x64 build. The optional [install script](tools/install-host.ps1) copies it to `%LOCALAPPDATA%\Programs\XTools`. Exit any instance running from that directory first.

**Use dedicated output directories.** Publishing clears `artifacts\host` by default. Installation mirrors the source and removes files found only in the destination. Omit `-NoLaunch` to start the installed copy immediately.

```powershell
.\tools\publish-host.ps1
.\tools\install-host.ps1 -NoLaunch
```

## Local data and troubleshooting

Open **Settings → My data** to locate the active profile. The default root is `%LOCALAPPDATA%\XTools`. Set `XTOOLS_DATA_DIR` before launch to [use an isolated profile](AGENT.md#isolated-desktop-tests).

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
