# XTools

[English](README.md) · [插件开发指南](xtools-plugins-dev.md) · [项目开发指南](AGENT.md)

XTools 是一款使用 .NET 和 Avalonia 开发的 Windows x64 启动器。按 **Alt+Space** 就能查找应用、计算表达式、找回剪贴板内容或运行插件。插件可以处理文本、图片和文件。

| 浅色模式 | 深色模式 |
| :---: | :---: |
| [![XTools 启动器浅色模式首页](docs/screenshots/zh/home-light.png)](docs/screenshots/zh/home-light.png) | [![XTools 启动器深色模式首页](docs/screenshots/zh/home-dark.png)](docs/screenshots/zh/home-dark.png) |
| [![浅色模式下的文件搜索示例](docs/screenshots/zh/file-search-light.png)](docs/screenshots/zh/file-search-light.png) | [![深色模式下的文件搜索示例](docs/screenshots/zh/file-search-dark.png)](docs/screenshots/zh/file-search-dark.png) |
| [![浅色模式下的图标库画廊与火箭图标预览](docs/screenshots/zh/iconpacks-gallery-light.png)](docs/screenshots/zh/iconpacks-gallery-light.png) | [![深色模式下的图标库画廊与火箭图标预览](docs/screenshots/zh/iconpacks-gallery-dark.png)](docs/screenshots/zh/iconpacks-gallery-dark.png) |

从上到下依次为启动器首页、**文件搜索**和**图标库画廊**。文件名、路径和大小均为示例数据。在 IconPacks.Gallery 中搜索 `rocket`，可以对比不同图标库的火箭图标并预览选中项。点击截图可查看大图。

## 开始使用

Windows x64 用户可在 [GitHub Releases](https://github.com/yiszza/XTools/releases) 发布后下载 **XTools-版本号-win-x64-Setup.exe**。安装前请从托盘退出 XTools。安装包会将程序安装到当前用户的 `%LOCALAPPDATA%\Programs\XTools`，并创建桌面和开始菜单快捷方式。迁移旧脚本安装的版本时，原程序目录会备份到同级的 `XTools.backup-时间戳`。若提示降级，请确认所用插件仍兼容。静默安装（`--silent`）会拒绝降级。

打开「设置 → 关于」，点击「检查更新」，发现新版本后选择「下载更新」，准备好后点击「重启并更新」。应用仅在手动检查时查询 GitHub 正式版。通过 Windows 设置卸载应用时，个人配置、插件和剪贴板历史均会保留。

如果你已有发布包，请保留完整的目录结构，运行其中的 **XTools.exe**。首次运行时，欢迎窗口会显示当前快捷键。点击「打开搜索框」即可试用，按 Esc 可直接关闭欢迎窗口。XTools 常驻系统托盘，可以从托盘菜单打开设置或退出程序。如果你下载的是源码，请先看[从源码构建](#从源码构建)。

按 **Alt+Space** 呼出搜索框，试试下面的操作。清空搜索文字和粘贴的内容即可回到首页。

| 操作 | 用途 |
| --- | --- |
| 输入应用名的一部分 | 查找开始菜单和桌面快捷方式，以及 Windows 应用列表中的应用。中文名称支持拼音和首字母 |
| 输入 `12*(3+4)` | 选中计算结果，按 Enter 复制 `84` |
| 输入 `cb` | 浏览剪贴板历史。选中一项，按 Enter 将其复制回剪贴板 |
| 输入一段文字，选择「网页搜索」 | 在浏览器中使用必应搜索这段文字 |
| 输入 `settings` | 打开设置，调整呼出快捷键、外观、语言或开机启动选项 |
| 复制图片或文件后，在搜索框按 **Ctrl+V** | 查看已安装插件中支持这类输入的命令 |
| 粘贴多行文本 | 命令收到的文本会保留原有缩进和末尾换行 |

### 键盘操作

| 按键 | 作用 |
| --- | --- |
| **Alt+Space** | 默认呼出或隐藏启动器 |
| **方向键** | 在首页移动选择。搜索时用左右键选择命令，用上下键选择结果 |
| **Tab** / **Shift+Tab** | 在首页前后移动，或在搜索界面的命令区和结果区之间切换 |
| **Enter** | 执行命令、打开应用或使用选中的结果 |
| **Esc** | 退出插件界面，未打开插件界面时关闭启动器窗口 |

进入插件界面后，普通按键交给插件中的控件处理，仍可按 Esc 返回。

## 控制剪贴板内容的使用方式

「设置 → 通用设置」里有两个独立选项。

- **自动粘贴搜索框**决定唤起时是否把最新剪贴板内容放进搜索框。可选「关闭」「仅图片和文件」「全部」，默认选中「全部」。
- **记录剪贴板历史**决定是否在本地保存最近复制的文本、图片和文件记录。默认开启，最多保留 60 条，大型内容另有大小限制。文件记录保存的是路径，原文件移动或删除后可能无法使用。清空历史时，XTools 会删除记录、用于恢复的副本和历史图片，保留 Windows 剪贴板当前的内容。

如果希望每次打开搜索框时保持空白，同时还能用 `cb` 查找历史，只需关闭自动粘贴。如果经常复制敏感信息，可以关闭历史记录，再点击「清空」删除已保存的内容。清空 XTools 历史和清除 Windows 当前剪贴板是两个独立操作。

## 安装和配置插件

插件代码在 XTools 进程内运行，请只安装可信来源的插件。

打开带界面的插件命令时，XTools 会根据内容确定窗口宽度。加载完成或展开、收起详情时，窗口会自动调整高度。

### 从本地安装

1. 找到直接包含 `plugin.json`、入口 DLL 和私有依赖的文件夹。若下载的是压缩包，请先解压。
2. 打开「设置 → 已安装插件 → 从本地安装」，选择该文件夹，核对预览中的名称和版本后确认安装。
3. 打开插件详情。随包提供的 README 会显示在概览中。已启用并成功加载的插件还可以提供自己的「设置」页。 README 中指向同一插件目录内其他 `.md`/`.markdown` 文件的相对链接会直接在说明视图中打开；外部链接仍由系统浏览器处理。
4. 通过插件操作菜单可以重新加载、暂时禁用插件，或在有上一版本时回滚。已禁用的插件在更新或回滚后仍保持禁用。若重新编译了本地插件，请从新生成的目录再次安装。

### 使用插件市场

「设置 → 插件市场」默认使用 `https://github.com/yiszza/XTools.Store`。如需切换，展开「插件源」，填写公开 GitHub 仓库地址、以 `/index.json` 结尾的 HTTPS 地址或本地仓库根目录，点击「刷新」。XTools 从 GitHub 仓库的默认分支读取索引。浏览市场时只读取索引和图标，打开说明时再获取 README。

默认安装与当前 XTools 兼容的最高版本。打开「历史版本」可查看推荐版本、兼容性、发布日期和更新说明，也可以选择旧版。更新或降级前，请在确认窗口核对插件来源、当前版本和目标版本。更新会复用本地内容相同的文件，校验失败时请刷新后重试。切换插件源前请核对来源，SHA256 校验无法鉴别发布者身份。

旧版仓库仍可使用 `plugins/<id>/plugin.json` 目录布局。对于没有索引的旧版 GitHub 仓库，填写带 `.git` 后缀的 HTTPS 克隆地址。单个插件也可以从直接包含 `plugin.json` 的版本目录本地安装。

### 为命令绑定全局快捷键

进入「设置 → 全局快捷键」，按插件名或命令名搜索，点击「绑定」或「修改」后按下组合键。按 Esc 取消录制。「移除」会让命令保持未绑定状态。「恢复默认」会重新采用插件声明的快捷键。启动器本身的呼出快捷键可以在「通用设置」中单独修改。

动作命令可以在启动器隐藏时直接执行。带界面或结果列表的命令会打开启动器。想开发一个带设置页和快捷键的插件，可参阅 [Quick Note 完整示例](xtools-plugins-dev.md#build-and-install-quick-note)。

## 从源码构建

在 Windows x64 上安装符合 [global.json](global.json) 的 .NET 11.0.1xx 正式版 SDK。在仓库根目录打开 PowerShell，运行下列命令。构建时会复制已有的拼音原生库。若缺少 DLL，参见[拼音库构建说明](AGENT.md#native-pinyin)。

```powershell
dotnet --version
dotnet build .\XTools.sln
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
dotnet test .\XTools.sln --no-build
```

解决方案的 Debug 构建成功后，运行 `.\src\XTools\bin\x64\Debug\net11.0\win-x64\XTools.exe`。再次启动同一路径下的程序会唤醒已有实例。若要换用其他数据目录，先从托盘退出该实例。

### 构建 Windows 安装包

在 GitHub 的 **Actions → Windows Setup → Run workflow** 选择分支并运行。构建成功后，在运行详情页下载 `XTools-版本号-win-x64` 压缩包。手动运行只测试和打包，不会发布 Release。

正式发布时，先在 `Directory.Build.props` 中修改宿主的三段式版本号，提交改动，再为该提交推送同版本标签。以 `0.1.0` 为例。

```powershell
git tag v0.1.0
git push origin v0.1.0
```

[工作流](.github/workflows/windows-setup.yml) 会运行 Release 测试，构建安装包和更新包，校验文件，并将各文件作为独立附件发布到 GitHub Releases。若上一正式版有对应的完整包，会自动生成增量包。标签必须匹配宿主版本，且版本号须高于已发布的正式版。仅发布任务使用内置 `GITHUB_TOKEN` 的仓库内容写入权限。

#### 发布说明

在 [`docs/releases/版本号.md`](docs/releases/0.1.0.md) 中用英文编写 Markdown，文件名不带 `v` 前缀。文件缺失或为空时，构建脚本会读取上一正式版以来的非合并提交，按 `feat`、`fix`、`perf`、`docs` 和其他变更分组。自动生成时保留提交摘要原文，请用英文编写摘要。GitHub Release 和应用「设置 → 关于 → 更新说明」使用更新包中的同一份说明。

#### 本地打包

在已安装仓库指定 SDK 和 Windows .NET Framework 编译器的 Windows x64 电脑上，从仓库根目录执行下列命令。脚本会自动还原指定版本的 Velopack 工具并发布自包含宿主。

```powershell
.\tools\build-setup.ps1
```

如需在本地生成增量包，保留上一版完整包，再运行 `.\tools\build-setup.ps1 -PreviousReleaseDir .\artifacts\releases`。新版本的完整包仍需保留，供跨版本更新使用。

如需手动发布，在 GitHub 创建标签为 `v版本号` 的正式 Release，上传 **`artifacts\releases` 中的所有文件**。包括带迁移检查的安装包、`releases.win.json`、原名完整包、可选增量包和 `SHA256SUMS.txt`。上次输出会归档到 `artifacts\setup`，请勿分发该目录中的中间安装程序。脚本不会自动上传或签名，Windows 可能提示发布者未知。

### 发布并安装到当前用户目录

以下开发用目录版不支持在线更新。复制脚本会拒绝覆盖由 Setup 管理的安装目录。

[发布脚本](tools/publish-host.ps1) 会生成自包含的 Windows x64 发布包。可选的[安装脚本](tools/install-host.ps1) 会将发布包复制到 `%LOCALAPPDATA%\Programs\XTools`。安装前请退出从该目录运行的实例。

**请使用专用目录。** 发布脚本会清空输出目录，默认为 `artifacts\host`。安装脚本采用镜像复制，会删除仅存在于安装目标目录中的文件。去掉 `-NoLaunch` 即可在安装后立即启动。

```powershell
.\tools\publish-host.ps1
.\tools\install-host.ps1 -NoLaunch
```

## 本地数据与故障排查

打开「设置 → 我的数据」查看实际使用的数据目录。默认根目录为 `%LOCALAPPDATA%\XTools`。需要[隔离测试数据](AGENT.md#isolated-desktop-tests)时，可在启动前设置 `XTOOLS_DATA_DIR`。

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
