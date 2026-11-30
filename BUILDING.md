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

构建只生成本地文件。首次构建的工坊模板将条目 ID 设为 `0`。SteamCMD 写入条目 ID 后，在同一输出目录重新构建会保留它。

## 3. 运行回归测试

用 PowerShell 7 分别运行以下三组测试。第一组检查启动、配方解锁、贴图，以及中英俄三份语言表的键、占位符和富文本标签。第二组模拟物品、机器、认证与交易，包括倒液后的制药批次。第三组在游戏自带的 Unity Mono 中分别冷启动中文、英文和俄文环境，通过原版加载器读取包内语言表，验证各等级指南、认证机读数和买家质疑文本，并检查品质标签、标签打印机和原版买家对纯水的验货结果。三组默认读取上一步的本地安装包。

```powershell
pwsh -NoProfile -File ./tests/StartupAndSprites.ps1
pwsh -NoProfile -File ./tests/CertificationDisplayAndDose.ps1
pwsh -NoProfile -File ./tests/WaterQuality.ps1
```

要验证另一个已构建的包，可同时传入 `-GameRoot` 和 `-ModFolder`。例如，验证刚生成的工坊内容目录：

```powershell
$package = './src/bin/Release/MedicineCraftingbyKuon-Workshop/content'
pwsh -NoProfile -File ./tests/StartupAndSprites.ps1 -GameRoot $env:PROBABLY_STOLEN_DIR -ModFolder $package
pwsh -NoProfile -File ./tests/CertificationDisplayAndDose.ps1 -GameRoot $env:PROBABLY_STOLEN_DIR -ModFolder $package
pwsh -NoProfile -File ./tests/WaterQuality.ps1 -GameRoot $env:PROBABLY_STOLEN_DIR -ModFolder $package
```

测试通过时各项会输出 `OK` 并以状态码 0 结束。实机验证时可在游戏中打开物品指南、查看机器动画并完成一笔认证药交易。

### 独立规则与官方扫描验收

用 .NET 10 SDK 从仓库根目录运行纯 C# 用例。测试工程直接编译 `src/Core/` 的五个源文件，只依赖 .NET 标准库。

```powershell
dotnet run --project ./tests/CoreRules/CoreRules.csproj -c Release
```

`WaterQuality.ps1` 还会在游戏自带的 Mono 中运行官方控制台命令 `mod-scan MedicineCraftingbyKuon` 的处理方法，扫描传入的 Release 包。测试使用游戏加载器从实际安装目录收集程序集，检查清单和扫描结果中的能力均为空、没有拒绝项；随后用临时配置验证三语手册和 Revision 18 兼容。实机打开 F8 控制台运行同一命令，核对输出指纹与待发包一致。验收要求 `declared: none`、`detected: none`，没有 `DEPRECATED`、未声明能力、拒绝标记或扫描错误。在 100-Rev14 上还要核对 `from December 10, 2026` 没有发现，且 `game versions` 中的 `1.0.0` 匹配当前修订版，模组详情显示绿色。只输出旧版本号 `0.46D` 的安装可用于当前规则扫描，Rev14 项目需在相应游戏版本上另验。

`CertificationDisplayAndDose.ps1` 通过原版 `SaveItemNode.OnAfterDeserialize` 读取 2026 年 11 月 28 日旧档中的药品、认证机和芯片 Tag 样例，并用一组自定义数值比对按钮、模组悬停及实际扣费。

冷启动回归包含资源晚于开局药品、同语言注册表缺项、切换语言、禁用再启用。经营测试使用真实 ModHook 和存档回执，替代 Unity 计时与货架放置服务，统计空闲帧读取次数，并检验满柜赠书、周一芯片续放、换档取消重试和损坏回执保护。

### 调平衡数值

`src/Balance.json` 是出厂数值，也是安装包中可编辑的配置。药品按药品族命名，两种药片共用一组数值；药品身份、母版、液体和存档键由 `src/Core/MedicineCatalog.cs` 定义。温度单位为摄氏度，体积单位为 µL，功耗单位为 kJ。省略的数值继承出厂值，配置损坏或参数互相冲突时整份回退。Revision 18 配置按旧字段读入，更早版本会提示使用当前默认值。加载配置不会写回文件或改写存档。
