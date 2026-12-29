# XTools 插件契约 v2 的演进与验证

v2 的首要目标是让已经编译好的插件在后续宿主上继续运行。每次修改还要验证另一种情况，即新插件装入旧宿主时，能否使用已有能力完成任务，或在安装前明确提示需要升级宿主。两个方向的保证不同。

## 哪些改动需要升级版本

| 需求 | 首选做法 | 版本决策 |
| --- | --- | --- |
| 搜索提速、修复取消时机、改进加载诊断 | 在宿主内实现，保留原有输入、返回值和生命周期约定 | 只发布宿主 |
| 增加可忽略的清单字段 | 定义省略时的行为，并在旧宿主验证该字段可以忽略 | 沿用清单格式和契约主版本 |
| 让部分插件提供新能力 | 增加独立的可选接口。宿主检测实现情况，缺失时沿用原路径 | 发布增量 SDK，沿用 v2 |
| 让插件依赖新宿主能力 | 在清单写入经过验证的最低 `minHostVersion`，同步到商店索引 | 按宿主发布版本判断，沿用 v2 |
| 替换已有参数、强制实现新成员、改变旧动作语义 | 优先提供并行入口，保留原入口的行为 | 必须破坏原有调用时才规划新主版本 |

例如，新增搜索结果预览时，可让支持它的处理器额外实现预览接口。旧处理器仍按 `QueryAsync` 和 `ActivateAsync` 工作。若新插件直接实现旧宿主找不到的接口，加载类型时就可能失败。此时应声明最低宿主版本，仅在方法体内判断版本可能已经太迟。

## 版本各自负责什么

- `schemaVersion: 1` 描述 JSON 格式。插件本身的 `version` 用来区分发布和回滚。两者都不代表插件契约 v1。
- `contractVersion` 填写构建时使用的契约版本，当前为 `2.0.0`。清单与商店按主版本筛选，拒绝 v1 和其他主版本。沿用现有的省略警告，缺失时仍检查入口程序集。新插件应明确填写。
- `minHostVersion` 和 `IPluginContext.HostVersion` 使用 XTools 宿主版本。假设插件声明 `2.7.3` 并只用 v2 初始能力，可以通过主版本筛选。若调用后来才提供的 API，作者必须声明支持该 API 的最低宿主版本。
- `ContractVersion.Current` 是编译期常量，旧插件会保留编译时的值。NuGet 包每次发布新内容都应使用新包版本，避免覆盖已发布包。仅宿主实现变化时无需发布 SDK。
- v2 的 `XTools.Contracts` 程序集版本固定为 `2.0.0.0`。这遵循 [.NET 程序集版本建议](https://learn.microsoft.com/en-us/dotnet/standard/library-guidance/versioning)。[加载上下文的解析规则](https://learn.microsoft.com/en-us/dotnet/core/dependency-loading/understanding-assemblyloadcontext)要求已加载的程序集版本至少达到请求版本。例如，清单写 `2.1.0` 可以通过主版本检查，但如果 DLL 实际要求 `2.1.0.0`，提供 `2.0.0.0` 的宿主会拒绝安装。固定程序集版本能减少绑定失败，无法补齐旧宿主缺少的成员。

## 评审时最容易漏掉的变化

1. **接口和数据类型**。保留构造函数、位置记录的解构方式、参数名、默认值、可空性和枚举数值。不要给现有类型新增必填成员。新增重载要检查旧调用是否出现歧义。接口默认实现要能复现旧行为，例如 `ILayout.BuildNode()` 默认返回 `Root`。参考 [.NET 库兼容性规则](https://learn.microsoft.com/en-us/dotnet/core/compatibility/library-change-rules)。
2. **运行时行为**。保持普通输入的裁剪和粘贴原文的保留规则。宿主在加载期间读取清单对应的命令处理器，在查询结束前复制结果。插件每次返回独立列表，使用稳定的结果 ID。命令令牌随调用结束而取消，插件不能依赖取消回调先于调用方返回。超时后仍在执行的查询继续占用原实例的名额。
3. **界面依赖**。当前最大的外部风险是 `ILayout.Root`、`BuildNode()` 和 `LayoutBuilder` 暴露了 AwAUI 类型。保留既有节点类型、主题回退值和 `.xt-contract-*` 样式约定。更新框架时用旧 DLL 检查渲染、交互和卸载。只有在确实需要更换渲染后端时，再评估与现有布局并行的独立接口。
4. **安装范围**。[安装包校验](../src/XTools.Core/Plugins/PluginPackage.cs)只读取清单与入口 DLL 元数据，检查直接引用的契约和 AwAUI.UI 版本。运行期间[加载上下文](../src/XTools.Core/Plugins/PluginLoadContext.cs)也检查交给它解析的版本请求。预览无法保证每个私有依赖、按需调用或 UI 行为都兼容。插件在宿主进程内执行，只安装可信来源的插件。

## 发布前验证

1. 保存此前发布的 v2 契约包和三套已编译插件目录（含 `plugin.json`）。首次建立基线时，可用改动前源码生成。候选宿主的构建输出应与这些文件分开存放。
2. 构建解决方案并运行测试。[已发布 API 清单](../src/XTools.Contracts/PublicAPI.Shipped.txt)用于检查签名漂移。经过评审的新增声明放入 `PublicAPI.Unshipped.txt`，发布时合入已发布清单。避免用候选版本整体重新生成基线。
3. 用 [SDK 包验证](https://learn.microsoft.com/en-us/dotnet/fundamentals/apicompat/package-validation/baseline-version-validator)比较实际包。以下命令在仓库根目录运行，基线文件放在示例指定位置。项目在传入基线路径时开启验证。

```powershell
$baseline = (Resolve-Path '.tmp/baseline/XTools.Contracts.2.0.0.nupkg').Path
dotnet pack src/XTools.Contracts -c Release "-p:PackageValidationBaselinePath=$baseline" -o .tmp/candidate
```

4. 在隔离配置下安装保存的插件，依次验证 `Probe.Basic` 的快捷键回退、`Probe.PureCode` 的查询与激活、设置页和布局，以及 `Probe.ComponentLayout` 的组件刷新。切换主题、退出、重载和回滚后再次验证。使用[桌面截图和热更新工具](../AGENT.md)保留结果。
5. 在最低支持宿主上测试新插件。在更早宿主上验证必须依赖新能力的插件被拒绝。检查商店与本地清单判断一致，并确认被拒绝的更新没有替换运行中的插件。最后用新 SDK 重编译样例，检查源码兼容性。
