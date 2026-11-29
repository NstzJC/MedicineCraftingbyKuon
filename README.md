# 专利药制作与认证

**Patent Medicine Crafting & Certification** 是 Kuon 为《深空当铺》（Probably Stolen）制作的玩法扩展。Mod ID 为 `MedicineCraftingbyKuon`，当前版本为 `2026.11.29.3`，支持简体中文、英语和俄语。

在退休化学家处逐级解锁五种药品的配方。玩家可以用离心机分离混合液，在制剂成型机完成生产，再选择直接出售或送入药品认证机。认证会改变成品的交易身份，买家的检测能力仍会影响成交。游戏内的《专利药制作及认证指南》会随人脉等级更新。

### 安装与存档

Steam 玩家可以订阅现版工坊条目，在游戏的模组菜单启用并重启。自行编译的玩家可将生成的 `MedicineCraftingbyKuon` 文件夹复制到游戏的 `Mods` 目录。同一存档使用一种安装方式，避免重复加载同一 Mod ID。[Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3847108241)

Mod 会把赠书与供货进度写入存档，并给部分物品添加认证、成分与来源数据。若打算在现有存档中启用或移除 Mod，建议先备份存档。

### 开发

`src/` 包含 C# 工程、配方、三语文本、指南和构建资源。`tests/` 包含三组 PowerShell 回归测试。编译时从开发者自己的游戏安装目录读取程序集。环境要求、构建命令、输出位置和测试命令见[构建说明](BUILDING.md)。

### 许可证

本 Mod 的代码、脚本、配置、文本和文档，以及随附的图片、音效、工坊预览图和构建生成的动画图集，统一采用 Apache License 2.0。游戏本体和外部依赖适用各自的许可条款。见[许可证全文](LICENSE)与[许可说明](LICENSING.md)。
