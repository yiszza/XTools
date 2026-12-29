<p align="center">
  <img src="src/XTools/Assets/XTools.svg" width="104" alt="XTools">
</p>

<h1 align="center">XTools</h1>

<p align="center">
  适用于 Windows 的快捷启动器。按 <kbd>Alt</kbd> + <kbd>Space</kbd>，打开应用、查看剪贴板历史，或运行插件。
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-x64-0078D4" alt="Windows x64">
  <img src="https://img.shields.io/badge/.NET-11-512BD4" alt=".NET 11">
  <img src="https://img.shields.io/badge/UI-AwAUI-8056E8" alt="AwAUI">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-238636" alt="MIT License"></a>
</p>

<p align="center">
  <a href="README.md">English</a> · <strong>简体中文</strong>
</p>

<p align="center">
  <a href="#quick-start">快速开始</a> ·
  <a href="#build">源码构建</a> ·
  <a href="https://github.com/yiszza/XTools/releases">下载与发布</a> ·
  <a href="xtools-plugins-dev.md">插件开发</a>
</p>

## ✨ 核心特性

- 🔍 **智能搜索**　按名称搜索桌面快捷方式、开始菜单和 Windows 应用。中文名称支持拼音和首字母。
- 🧩 **插件系统**　一个插件可以提供直接执行的动作、动态结果列表和自定义界面。
- 🔥 **插件热插拔**　无需重启 XTools，即可加载、卸载、重新加载和更新插件 DLL。
- 📦 **插件市场**　在线安装插件、切换版本、回滚更新或添加自己的插件源。
- 📋 **剪贴板增强**　输入 `cb` 浏览历史，或粘贴文本、图片和文件来匹配可用命令。
- ⌨️ **全局快捷键**　为插件命令单独绑定快捷键，隐藏启动器时也能直接执行动作。

## 🖼️ 界面预览

| 浅色模式 | 深色模式 |
| :---: | :---: |
| [![XTools 启动器浅色模式首页](docs/screenshots/zh/home-light.png)](docs/screenshots/zh/home-light.png) | [![XTools 启动器深色模式首页](docs/screenshots/zh/home-dark.png)](docs/screenshots/zh/home-dark.png) |
| [![浅色模式下的文件搜索示例](docs/screenshots/zh/file-search-light.png)](docs/screenshots/zh/file-search-light.png) | [![深色模式下的文件搜索示例](docs/screenshots/zh/file-search-dark.png)](docs/screenshots/zh/file-search-dark.png) |
| [![浅色模式下的图标库画廊与火箭图标预览](docs/screenshots/zh/iconpacks-gallery-light.png)](docs/screenshots/zh/iconpacks-gallery-light.png) | [![深色模式下的图标库画廊与火箭图标预览](docs/screenshots/zh/iconpacks-gallery-dark.png)](docs/screenshots/zh/iconpacks-gallery-dark.png) |

从上到下依次为启动器首页、**文件搜索**和**图标库画廊**。文件名、路径和大小均为示例数据。在 IconPacks.Gallery 中搜索 `rocket`，可以对比不同图标库的火箭图标并预览选中项。点击截图可查看大图。

<a id="quick-start"></a>

## 🚀 快速开始

1. **获取 Windows x64 版。** 可以[从源码构建](#build)，或在版本发布后从 [Releases](https://github.com/yiszza/XTools/releases) 下载 `XTools-版本号-win-x64-Setup.exe`。安装前请从托盘退出正在运行的 XTools。
2. **打开搜索框。** 启动 XTools 后，在欢迎窗口点击「打开搜索框」，或按 **Alt+Space**。如果使用解压后的目录版，请保留完整目录并运行 `XTools.exe`。
3. **搜索并打开应用。** 输入 `记事本` 或拼音首字母 `jsb`，用方向键选中记事本，按 **Enter** 打开。

欢迎窗口会显示当前快捷键，按 **Esc** 可关闭窗口。清空搜索文字和粘贴内容即可回到首页。通过系统托盘菜单可以打开设置或退出 XTools。

启动器会根据首页、搜索结果和插件面板的实际内容自动调整大小。窗口达到上限后可滚动查看其余内容。屏幕工作区较小时，窗口会缩小以适应屏幕。

<details>
<summary>安装位置、更新与卸载</summary>

安装包会将程序安装到当前用户的 `%LOCALAPPDATA%\Programs\XTools`，并创建桌面和开始菜单快捷方式。迁移旧脚本安装的版本时，原程序目录会备份到同级的 `XTools.backup-时间戳`。若提示降级，请确认所用插件仍兼容。静默安装（`--silent`）会拒绝降级。

打开「设置 → 关于」，点击「检查更新」，发现新版本后选择「下载更新」，准备好后点击「重启并更新」。应用仅在手动检查时查询 GitHub 正式版。通过 Windows 设置卸载应用时，个人配置、插件和剪贴板历史均会保留。

</details>

### 查找和展开结果

顶部一行最多显示 9 项，先列出命令，剩余位置显示应用。按 **←** 或 **→** 选择。如果没看到想找的应用，可以多输入几个字，缩小搜索范围。

按 **↓** 可从顶部移到第一条结果。每组默认最多显示 4 条，选中「显示更多」并按 **Enter** 即可展开该组。所有分组合计最多显示 100 条结果。

搜索结果会分批出现。你可以先用方向键选中一条结果。即使上方出现新的分组，只要这条结果仍在列表中，它就会保持选中。

### 更多用法

| 操作 | 用途 |
| --- | --- |
| 输入 `cb` | 浏览剪贴板历史。选中一项，按 Enter 将其复制回剪贴板 |
| 输入一段文字，选择「网页搜索」 | 在浏览器中使用必应搜索这段文字 |
| 输入 `settings` | 打开设置，调整呼出快捷键、外观、语言或开机启动选项 |
| 复制单行文本后，在搜索框按 **Ctrl+V** | 在光标处插入文本或替换选中内容 |
| 复制图片或文件后，在搜索框按 **Ctrl+V** | 查看已安装插件中支持这类输入的命令 |
| 粘贴多行文本 | 命令收到的文本会保留原有缩进和末尾换行 |

## ⌨️ 常用快捷键

| 按键 | 作用 |
| --- | --- |
| **Alt+Space** | 默认呼出或隐藏启动器 |
| **方向键** | 在首页移动选择。搜索时用左右键选择命令，用上下键选择结果 |
| **Tab** / **Shift+Tab** | 在首页前后移动，或在搜索界面的命令区和结果区之间切换 |
| **Enter** | 执行命令、打开应用或使用选中的结果 |
| 设置窗口内按 **Ctrl+F** | 搜索设置，按 **Enter** 打开首个匹配项 |
| 搜索框为空时按 **Backspace** | 移除最后一个输入块。已打开插件界面时，焦点在启动器搜索框内才会退出插件界面 |
| **Esc** | 退出插件界面。在启动器中连续按下时，先逐个移除输入块，再清空文字，输入为空时隐藏窗口 |

单行文字超出搜索框宽度后会折叠成文本块，命令仍能收到完整内容。在插件自己的输入框中，按 **Backspace** 可编辑文字，按 **Esc** 返回之前的搜索。

## 🧩 插件生态

> 插件代码在 XTools 进程内运行，请只安装可信来源的插件。

请安装基于 XTools v2 契约构建的插件。安装预览会检查入口 DLL 引用的契约和 AwAUI.UI 版本。如果提示版本不匹配，请换用适配当前宿主的插件构建版本。只改 `plugin.json` 无法改变 DLL 的依赖。

### 插件命令类型

一个插件可以同时提供多种命令。每条命令在 `plugin.json` 中用 `returnType` 声明交互方式。

| 类型 | `returnType` | 使用方式 |
| --- | --- | --- |
| 动作型 | `action` | 直接执行操作，例如将选中的文本复制到剪贴板。 |
| 结果型 | `results` | 随输入更新候选列表，选中一项后执行操作，例如搜索并打开文件。 |
| 界面型 | `ui` | 在搜索框下方显示自定义 AwAUI 界面，例如浏览图标并预览选中项。 |

### 安装与使用

- **从市场安装**　打开「设置 → 插件市场」，选择插件。默认安装与当前 XTools 兼容的最高版本。
- **从本地安装**　解压插件包，进入「设置 → 已安装插件 → 从本地安装」。选择直接包含 `plugin.json`、入口 DLL 和依赖文件的目录，核对名称和版本后确认。
- **绑定快捷键**　在「设置 → 全局快捷键」中搜索命令，点击「绑定」并按下组合键。动作命令可以直接执行，带界面或结果列表的命令会打开启动器。

### 插件热插拔

XTools 使用可回收的 `AssemblyLoadContext` 加载外部插件 DLL。安装、启用、禁用或更新插件时，无需重启 XTools。重新加载时，XTools 会卸载旧实例，再为已启用的插件加载 DLL 并刷新命令列表。

在「设置 → 已安装插件」中打开插件操作菜单。如果修改了已安装目录中的文件，选择「重新加载」。如果重新编译到了单独的输出目录，请从新目录再次安装。保留了上一版本时，也可以从菜单回滚。

<details>
<summary>插件设置、版本回滚与快捷键管理</summary>

打开插件详情。随包提供的 README 会显示在概览中。已启用并成功加载的插件还可以提供自己的「设置」页。README 中指向同一插件目录内其他 `.md`/`.markdown` 文件的相对链接会直接在说明视图中打开；外部链接仍由系统浏览器处理。

打开带界面的插件命令时，XTools 会根据内容确定窗口宽度。加载完成或展开、收起详情时，窗口会自动调整高度。

已禁用的插件在更新或回滚后仍保持禁用。

进入「设置 → 全局快捷键」，按插件名或命令名搜索，点击「绑定」或「修改」后按下组合键。按 Esc 取消录制。「移除」会让命令保持未绑定状态。「恢复默认」会重新采用插件声明的快捷键。启动器本身的呼出快捷键可以在「通用设置」中单独修改。

</details>

<details>
<summary>插件源与历史版本</summary>

「设置 → 插件市场」默认使用 [XTools.Store](https://github.com/yiszza/XTools.Store)。如需切换，展开「插件源」，填写公开 GitHub 仓库地址、以 `/index.json` 结尾的 HTTPS 地址或本地仓库根目录，点击「刷新」。XTools 从 GitHub 仓库的默认分支读取索引。浏览市场时只读取索引和图标，打开说明时再获取 README。

默认安装与当前 XTools 兼容的最高版本。打开「历史版本」可查看推荐版本、兼容性、发布日期和更新说明，也可以选择旧版。更新或降级前，请在确认窗口核对插件来源、当前版本和目标版本。更新会复用本地内容相同的文件，校验失败时请刷新后重试。切换插件源前请核对来源，SHA256 校验无法鉴别发布者身份。

旧版仓库仍可使用 `plugins/<id>/plugin.json` 目录布局。对于没有索引的旧版 GitHub 仓库，填写带 `.git` 后缀的 HTTPS 克隆地址。单个插件也可以从直接包含 `plugin.json` 的版本目录本地安装。

</details>

### 开发插件

想开发自己的插件？跟着 [Quick Note 示例](xtools-plugins-dev.md#build-and-install-quick-note) 实现设置页和全局快捷键。

## 🔒 剪贴板与隐私

想让搜索框每次打开时保持空白，又能用 `cb` 查找历史？在「设置 → 通用设置」中关闭「自动粘贴搜索框」，保留「记录剪贴板历史」即可。

| 设置 | 默认值 | 作用 |
| --- | --- | --- |
| 自动粘贴搜索框 | 全部 | 控制唤起时粘贴什么，可选「关闭」「仅图片和文件」或「全部」。 |
| 记录剪贴板历史 | 开启 | 在本地保留最近 60 条记录，大型内容另有大小限制。文件记录保存路径，移动或删除原文件后可能失效。 |

如果经常复制敏感信息，可以关闭历史记录，再点击「清空」删除已保存的记录、恢复副本和图片。Windows 剪贴板中的当前内容仍会保留。

<details>
<summary>本地数据与故障排查</summary>

打开「设置 → 我的数据」查看实际使用的数据目录。默认根目录为 `%LOCALAPPDATA%\XTools`。需要[隔离测试数据](AGENT.md#isolated-desktop-tests-and-ui-screenshots)时，可在启动前设置 `XTOOLS_DATA_DIR`。

| 相对路径 | 用途 |
| --- | --- |
| `config/settings.json` | 外观、语言、快捷键、剪贴板偏好和市场来源 |
| `data/usage.json` | 用于排序和首页展示的使用记录 |
| `data/clipboard-history.json`、`data/clipboard-images/` | 剪贴板历史和保存的图片 |
| `plugins/` | 已安装插件的版本目录及安装索引 |
| `plugins-data/<id>/` | 插件自己的配置和文件，卸载后保留 |
| `store/` | 仓库缓存、插件目录和同步状态 |
| `temp/paste/`、`logs/` | 粘贴产生的临时文件及诊断日志 |

快捷键无响应时，可从托盘打开设置，换用未被占用的组合键。搜不到命令时，先确认插件已启用，再清除可能不符合输入条件的粘贴内容。市场刷新后仍为空时，请检查来源目录层级，并查看日志中的清单校验错误。

</details>

<a id="build"></a>

## 🛠️ 从源码构建

在 Windows x64 上安装符合 [global.json](global.json) 的 .NET 11.0.1xx 正式版 SDK。在仓库根目录打开 PowerShell，运行下列命令。构建时会复制已有的拼音原生库。若缺少 DLL，参见[拼音库构建说明](AGENT.md#native-pinyin)。

```powershell
dotnet --version
dotnet build .\XTools.sln
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
dotnet test .\XTools.sln --no-build
```

解决方案的 Debug 构建成功后，运行 `.\src\XTools\bin\x64\Debug\net11.0\win-x64\XTools.exe`。再次启动同一路径下的程序会唤醒已有实例。若要换用其他数据目录，先从托盘退出该实例。

项目结构和测试说明见[项目开发指南](AGENT.md)。

<details>
<summary>Windows 安装包、发布说明与更新包</summary>

在 GitHub 的 **Actions → Windows Setup → Run workflow** 选择分支并运行。构建成功后，在运行详情页下载 `XTools-版本号-win-x64` 压缩包。手动运行只测试和打包，不会发布 Release。

正式发布时，先在 `Directory.Build.props` 中修改宿主的三段式版本号，提交改动，再为该提交推送同版本标签。以 `0.1.0` 为例。

```powershell
git tag v0.1.0
git push origin v0.1.0
```

[工作流](.github/workflows/windows-setup.yml) 会运行 Release 测试，构建安装包和更新包，校验文件，并将各文件作为独立附件发布到 GitHub Releases。若上一正式版有对应的完整包，会自动生成增量包。标签必须匹配宿主版本，且版本号须高于已发布的正式版。仅发布任务使用内置 `GITHUB_TOKEN` 的仓库内容写入权限。

### 发布说明

在 [`docs/releases/版本号.md`](docs/releases/0.1.0.md) 中用英文编写 Markdown，文件名不带 `v` 前缀。文件缺失或为空时，构建脚本会读取上一正式版以来的非合并提交，按 `feat`、`fix`、`perf`、`docs` 和其他变更分组。自动生成时保留提交摘要原文，请用英文编写摘要。GitHub Release 和应用「设置 → 关于 → 更新说明」使用更新包中的同一份说明。

### 本地打包

在已安装仓库指定 SDK 和 Windows .NET Framework 编译器的 Windows x64 电脑上，从仓库根目录执行下列命令。脚本会自动还原指定版本的 Velopack 工具并发布自包含宿主。

```powershell
.\tools\build-setup.ps1
```

如需在本地生成增量包，保留上一版完整包，再运行 `.\tools\build-setup.ps1 -PreviousReleaseDir .\artifacts\releases`。新版本的完整包仍需保留，供跨版本更新使用。

如需手动发布，在 GitHub 创建标签为 `v版本号` 的正式 Release，上传 **`artifacts\releases` 中的所有文件**。包括带迁移检查的安装包、`releases.win.json`、原名完整包、可选增量包和 `SHA256SUMS.txt`。上次输出会归档到 `artifacts\setup`，请勿分发该目录中的中间安装程序。脚本不会自动上传或签名，Windows 可能提示发布者未知。

</details>

<details>
<summary>为当前用户发布并安装开发版</summary>

以下开发用目录版不支持在线更新。复制脚本会拒绝覆盖由 Setup 管理的安装目录。

[发布脚本](tools/publish-host.ps1) 会生成自包含的 Windows x64 发布包。可选的[安装脚本](tools/install-host.ps1) 会将发布包复制到 `%LOCALAPPDATA%\Programs\XTools`。安装前请退出从该目录运行的实例。

**请使用专用目录。** 发布脚本会清空输出目录，默认为 `artifacts\host`。安装脚本采用镜像复制，会删除仅存在于安装目标目录中的文件。去掉 `-NoLaunch` 即可在安装后立即启动。

```powershell
.\tools\publish-host.ps1
.\tools\install-host.ps1 -NoLaunch
```

</details>

## 📄 开源许可

XTools 采用 [MIT 许可证](LICENSE)。
