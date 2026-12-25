# 在 Windows 上构建与测试

从仓库根目录打开 PowerShell。需要一份已安装的《深空当铺》、.NET SDK、Windows PowerShell 5.1 和 64 位 .NET Framework 4.x 的 C# 编译器。后者用于运行 `Art/BakeMotion.cs` 生成机器的静态贴图和动画图集。回归测试需要 PowerShell 7。本版在 .NET SDK 10.0.115 和 PowerShell 7.6.9 上验证。

## 1. 指定游戏安装位置

在 Steam 库右键游戏，选择「管理 → 浏览本地文件」。把打开的完整目录粘贴到下方提示中。变量仅对当前 PowerShell 会话及其子进程生效。

```powershell
$env:PROBABLY_STOLEN_DIR = Read-Host 'Probably Stolen 安装目录'
Test-Path -LiteralPath (Join-Path $env:PROBABLY_STOLEN_DIR 'Probably Stolen_Data/Managed/Assembly-CSharp.dll')
Test-Path -LiteralPath (Join-Path $env:SystemRoot 'Microsoft.NET/Framework64/v4.0.30319/csc.exe')
dotnet --version
pwsh --version
```

两个 `Test-Path` 都应返回 `True`。项目从游戏安装中引用 Unity、游戏 Mod API、Harmony 和 Newtonsoft.Json。

## 2. 构建 Release

```powershell
dotnet build ./src/MedicineCraftingbyKuon.csproj -c Release
```

也可以直接给 MSBuild 传入绝对路径，例如 `dotnet build ./src/MedicineCraftingbyKuon.csproj -c Release "-p:GameRoot=$env:PROBABLY_STOLEN_DIR"`。现有的 `./src/Build.ps1 -c Release` 是同一构建入口的简写。

| 输出位置 | 用途 |
| --- | --- |
| `src/bin/MedicineCraftingbyKuon/` | 本地安装目录，含 Mod DLL、清单、运行资源和许可证。把整个文件夹复制到游戏的 `Mods/` 即可测试。 |
| `src/bin/Release/MedicineCraftingbyKuon-Workshop/` | 工坊包，含 `content/`、预览 GIF 和本机生成的 `workshop.vdf`。 |
| `src/obj/` | 临时编译文件及生成的动画图集。 |

开发产物可以增量构建。工坊内容每次从空暂存目录组装，`dotnet clean` 保留上一次生成的工坊包，下一次成功构建再整体替换。可用 `pwsh -NoProfile -File tests/CheckWorkshopContent.ps1` 核对每个包内文件与输入的 SHA-256。构建只生成本地文件。首次构建的工坊模板将条目 ID 设为 `0`。SteamCMD 写入条目 ID 后，在同一输出目录重新构建会保留它。

## 3. 运行回归测试

用 PowerShell 7 分别运行以下三组测试。第一组检查启动、开局配方、贴图，以及八份语言表的键、占位符和富文本标签。第二组模拟物品、机器、认证与实物交易，包括倒液后的制药批次。第三组在游戏自带的 Unity Mono 中分别冷启动简中、英语、俄语、法语、西语、德语、日语和波兰语环境，通过原版加载器读取包内语言表，验证各等级指南、认证机读数和买家质疑文本，并检查品质标签、标签打印机和原版买家对纯水的验货结果。三组默认读取上一步的本地安装包。

```powershell
pwsh -NoProfile -File ./tests/StartupAndSprites.ps1
pwsh -NoProfile -File ./tests/CertificationDisplayAndDose.ps1
pwsh -NoProfile -File ./tests/WaterQuality.ps1
```

运行 `tests/WaterQuality.ps1 -Audit Config` 检查八语设置、产率展开、拖动与直接输入、独立覆盖、跟随、重启和重置。运行 `tests/WaterQuality.ps1 -Audit Chemistry` 检查八项产率、满瓶损失、杂质和半程存读档。隔离回归替代了 Unity 图形层，实机需展开和收起产率区，确认每行可见且能滚动到最后一项。

在 1.0.2.2 上用 PowerShell 7.6 运行认证测试。PowerShell 7.7 自带的 CoreCLR 11 不受当前游戏的 Harmony 支持。运行 `tests/WaterQuality.ps1 -Audit Chemistry` 检查手动和自动搅碎、每支药液回瓶与旧针恢复，`-Audit Items` 检查兑换预览和夜间实际付款。运行 `-Audit Scan` 时确认 `1.0.2` 覆盖当前修订号，旧版条目单独显示不匹配是正常现象。

运行 `-Audit Lifecycle` 比对各阶段的事件、补丁、重复启用及停用后的绑定集合。`-Audit Items` 还会分别撤下地下免疫宁订单的预览和付款筛选，模拟注册失败，再恢复并结算。两者都在隔离进程中运行。用同一候选包运行以下命令，可以把八语生命周期日志对应到本机宿主方法。

```powershell
$evidence = New-Item -ItemType Directory -Force ./src/obj/host-audit
$log = Join-Path $evidence.FullName 'lifecycle.log'
$package = './src/bin/Release/MedicineCraftingbyKuon-Workshop/content'
pwsh -NoProfile -File ./tests/WaterQuality.ps1 -GameRoot $env:PROBABLY_STOLEN_DIR -ModFolder $package -Audit Lifecycle > $log
if ($LASTEXITCODE) { throw 'Lifecycle audit failed' }
pwsh -NoProfile -File ./tests/AuditCallSites.ps1 -GameRoot $env:PROBABLY_STOLEN_DIR -ModFolder $package -LifecycleLog $log -EvidenceDir $evidence.FullName
```

要验证另一个已构建的包，可同时传入 `-GameRoot` 和 `-ModFolder`。例如，验证刚生成的工坊内容目录：

```powershell
$package = './src/bin/Release/MedicineCraftingbyKuon-Workshop/content'
pwsh -NoProfile -File ./tests/StartupAndSprites.ps1 -GameRoot $env:PROBABLY_STOLEN_DIR -ModFolder $package
pwsh -NoProfile -File ./tests/CertificationDisplayAndDose.ps1 -GameRoot $env:PROBABLY_STOLEN_DIR -ModFolder $package
pwsh -NoProfile -File ./tests/WaterQuality.ps1 -GameRoot $env:PROBABLY_STOLEN_DIR -ModFolder $package
```

非药品同位素供体的堆叠与跨进程回读，另用 `pwsh -NoProfile -File ./tests/BrandedDonorStacking.ps1 -GameRoot $env:PROBABLY_STOLEN_DIR -ModFolder $package` 核对。

认证回归还覆盖辐照所需同位素超过 64 位库存容量、报价后堆叠数量增加、以及可正常结算的大批次。八语指南测试在同一窗口往返切换语言，逐一核对配方正文、药名和附录的字号。旧档退役测试在独立进程中回读 C1、原版替代封面和其他 MOD 的封面，检查宿主实际选中的精灵图。

测试通过时各项会输出 `OK` 并以状态码 0 结束。实机验证时可在游戏中打开物品指南、查看机器动画并完成一笔认证药交易。

### 独立规则与官方扫描验收

用 .NET 10 SDK 从仓库根目录运行纯 C# 用例。测试工程直接编译 `src/Core/` 中的源码，只依赖 .NET 标准库。

```powershell
dotnet run --project ./tests/CoreRules/CoreRules.csproj -c Release
```

`WaterQuality.ps1` 还会在游戏自带的 Mono 中运行官方控制台命令 `mod-scan MedicineCraftingbyKuon` 的处理方法，扫描传入的 Release 包。测试使用游戏加载器从实际安装目录收集程序集，检查清单和扫描结果中的能力均为空、没有拒绝项；随后用临时配置验证八语手册、现行平衡配置及旧格式拒绝行为。实机打开 F8 控制台运行同一命令，核对输出指纹与待发包一致。验收要求 `declared: none`、`detected: none`，没有 `DEPRECATED`、未声明能力、拒绝标记或扫描错误。在 100-Rev14 上还要核对 `from December 10, 2026` 没有发现，且 `game versions` 中的 `1.0.0` 匹配当前修订版，模组详情显示绿色。只输出旧版本号 `0.46D` 的安装可用于当前规则扫描，Rev14 项目需在相应游戏版本上另验。

`CertificationDisplayAndDose.ps1` 通过原版 `SaveItemNode.OnAfterDeserialize` 读取 2026 年 11 月 28 日旧档中的药品、认证机和芯片 Tag 样例，并用一组自定义数值比对按钮、模组悬停及实际扣费。

冷启动回归包含资源晚于开局药品、同语言注册表缺项、切换语言、禁用再启用。经营测试使用真实 ModHook 和存档回执，替代 Unity 计时与货架放置服务，统计空闲帧读取次数，并检验满柜赠书、周一芯片续放、换档取消重试和损坏回执保护。

### 冷启动与 Liquid Locale Guard

运行 `WaterQuality.ps1 -Audit ColdLocale`，可在游戏自带 Mono 中检查中、英、俄、法、西、德、日、波冷启动、失效句柄、晚到的字符串表、开局药立即存读，以及原版液体类型先前初始化失败的情况。传入 `-LocaleGuardSource` 和玩家提供的 `LiquidLocaleGuardMod.cs` 文件路径，还会在隔离目录编译 Guard，增加两种加载顺序；每种顺序和语言都使用新进程。

### 按玩法查找代码

| 要维护的功能 | 从这里开始 |
|---|---|
| 启用、进局、切语言、停用 | [Entry](src/Entry.cs) 列出订阅与执行顺序。[SessionItems](src/Runtime/SessionItems.cs) 在读档 Normal 暂存纯度，Late 按实物统一恢复。[StorePatches](src/Runtime/StorePatches.cs) 集中列出原版补丁目标与安装时机。 |
| 药品身份、凭证、拆堆与用药 | [MedicineCatalog](src/Core/MedicineCatalog.cs) 定义身份和存档键。[MedicineItemAdapter](src/Medicine/MedicineItemAdapter.cs) 读取实物凭证，[BrandCertification](src/Medicine/BrandCertification.cs) 盖章、揭标并同步词条。[Medicine](src/Medicine/) 同时收纳堆叠、实物成分与自用入口。 |
| 瓶内反应和成型 | [ReactionRules](src/Core/ReactionRules.cs) 计算反应步进，[BottleReaction](src/Chemistry/BottleReaction.cs) 读写液量与批次 Tag。[ChemistryRegistry](src/Chemistry/ChemistryRegistry.cs) 对齐原版液体与配方表。成型机接点在 [FinisherHooks](src/Chemistry/FinisherHooks.cs)。 |
| 离心机、认证机、芯片 | [MachineRatings](src/Core/MachineRatings.cs) 计算能力、耗材和进度。两台机器的窗口分别调用 [CentrifugeAdapter](src/Machines/CentrifugeAdapter.cs) 和 [CertifierBatchAdapter](src/Machines/CertifierBatchAdapter.cs) 读取槽位、预览并执行。点击时重新读取实物，扣电失败在操作处回滚。 |
| 顾客验货、报价与对话 | [TradeRules](src/Core/TradeRules.cs) 提供未认证拒收、识破与折价规则。[PurchaseHooks](src/Trade/PurchaseHooks.cs) 对真实实物调用买家偏好，[CounterHooks](src/Trade/CounterHooks.cs) 在揭标后触发重新报价。 |
| 旧档迁移 | [LegacySaves](src/Compatibility/LegacySaves/) 保存退役货号和字段转换。[SessionItems](src/Runtime/SessionItems.cs) 负责每次载入所需的实物恢复与本地化。 |
| 化学家、博士和走私贩供货 | [SupplyRules](src/Core/SupplyRules.cs) 处理每日供货资格和未交付数量。[Supply](src/Supply/) 分管人脉、来访和各个供货方。[SupplyCounterAdapter](src/Supply/SupplyCounterAdapter.cs) 处理真实柜台和空位，[SupplySave](src/Supply/SupplySave.cs) 读写回执。 |
| 手册、悬停、动画和高亮 | [Presentation](src/Presentation/) 包含指南、药品标题、机器读数、动画和高亮。机器自己的按钮及其状态文案和窗口放在 [Machines](src/Machines/) 中。 |

原版更新时，在相应玩法的适配器和补丁组核对目标与调用时机。`WaterQuality.ps1` 在游戏 Mono 中单独模拟堆叠、分类名与悬停失配，并验证存档恢复、其他功能、重试和语言切换。成型来源挂接失败时暂停专利药生产。此时普通药和已存在的物品仍可用。

### 旧档迁移与退役演练

[LegacySaves](src/Compatibility/LegacySaves/) 负责旧工厂、旧字段和整局引用。目录初始化时注册旧编号，Normal 事件保存宿主随后会清空的词条，Late 在赠书、供货、评级和重投影前完成转换。规范档仍依赖 UID 关联恢复、成分保护和第三方状态所有权，这些能力保留在现行适配器。详见开发工作区的《历史协议治理》。

[LegacyConfig](src/Compatibility/LegacyConfig/) 单独提供旧机器动画选项和废弃配置格式提示。退役时在临时工程分别去掉旧档、旧配置和两者，重新构建并用正常保存过的文件回读。仍有未转换旧槽的玩家须能取得最后一个过渡版本。

公开接口 `Entry.TryGetCraftingBlockReason(string itemId, out string reason)` 返回是否为本 MOD 管理的制作项目。已管理且可制作时原因是 null；被阻断时给出当前语言的原因。未知货号和退役货号均返回 false。原来的 `IsRecipeUnlocked`、`LockedReason` 已移除。七种药的手册页开放等级不参与制作判定。

传入保留原状的历史槽位和含旧索赔写入器的归档 MOD 目录。本机使用 11 月 28 日的旧槽。若订阅版已更新，使用 `-PublishedModFolder` 显式指定保存的旧 DLL 所在目录。脚本先检查旧写入器，然后在临时目录操作存档副本，分别构建三个退役变体并核对源存档哈希。托管进程执行目标宿主保存方法，Unity 图形、库存内层 JSON 原生服务和其他未参与验收的场景服务使用替身。确保子进程从 PATH 找到 PowerShell 7.6。

```powershell
$legacySlot = Read-Host '旧版 save_1.es3 的完整路径'
$published = Read-Host '含旧索赔写入器的归档 MOD 目录'
$candidate = (Resolve-Path ./src/bin/Release/MedicineCraftingbyKuon-Workshop/content).Path
pwsh -NoProfile -File ./tests/LegacySaveRetirement.ps1 -GameRoot $env:PROBABLY_STOLEN_DIR -LegacySave $legacySlot -ModFolder $candidate -PublishedModFolder $published
```

### 调平衡数值

`2026.12.01.8` 通过原生 `ModConfig` 保存 `module_performance_factor`、`module_efficiency_factor`、`module_quality_factor`。三项跨槽生效，按百分之一倍调节。游戏内「应用」后刷新可见的机器窗口、库存高亮和指南。耗电、进度和液量按整数单位结算，门槛提示按当前倍率向上换算为所需的整数模组加成。[设置接入](src/Runtime/MachineModuleSettings.cs) · [机器结算](src/Core/MachineRatings.cs)

从 `2026.12.01.7` 起，每次启用只读取一次安装目录的 `Balance.json`。若加载器尚未登记当前模组，保留待读取状态；登记后，首次使用数值或收到本模组资源回调时读取。档案切换、语言变化和重复资源回调共用同一份配置。要采用修改后的文件，重新启用模组或重启游戏。文件缺失与校验失败在日志里分别说明。

`src/Balance.json` 是出厂数值，也是安装包中可编辑的配置。药品按药品族命名，两种药片共用一组数值；药品身份、母版、液体和存档键由 `src/Core/MedicineCatalog.cs` 定义。反应产量在 `Core/ReactionRules.cs` 显式定义。芯片基础进度及每点性能增量分别由 `Certifier.BaseNightGain`、`Certifier.NightGainPerPerformance` 调整。温度单位为摄氏度，体积单位为 µL，功耗单位为 kJ。省略的数值继承出厂值，配置损坏或参数互相冲突时整份回退。未知字段在日志中按完整路径提示，其他合法覆盖仍然生效。Revision 18 已停止支持，游戏提示并使用出厂值，原文件保留。加载配置不会写回文件。
