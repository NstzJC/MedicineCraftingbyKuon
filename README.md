# 专利药制作与认证

[English](#english)

**Patent Medicine Crafting & Certification** 是 Kuon 为《深空当铺》（Probably Stolen）制作的玩法扩展。Mod ID 为 `MedicineCraftingbyKuon`，当前版本为 `2026.12.01.1`，支持简体中文、英语和俄语。

五种药从开局即可反应和成型。退休化学家按等级为指南添页，并提供两家母版及来访货品。玩家可以用离心机分离混合液，在制剂成型机完成生产，再选择直接出售或送入药品认证机。认证会改变成品的交易身份，买家的检测能力仍会影响成交。自制免疫宁与市售大紫针使用同一原版物品 ID，来源、真实纯度和认证凭证随实物保存。柜台识破会影响本笔交易，MOD 专属售后索赔已停用。

将金属锭逐个拖到药品认证机上，每投入 4 个，药品区向右增加 4 列，最多扩容两次。4、8、12 列药品区的每批联网登记分别消耗 1、2、3 次芯片次数，扩容进度随每台机器保存。

### 安装与存档

Steam 玩家可以订阅现版工坊条目，在游戏的模组菜单启用并重启。自行编译的玩家可将生成的 `MedicineCraftingbyKuon` 文件夹复制到游戏的 `Mods` 目录。同一存档使用一种安装方式，避免重复加载同一 Mod ID。[Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3847108241)

升级前备份存档。用本版逐个载入 2026 年 11 月 27 日公开首版及以后使用过本 MOD 的槽位，在游戏中正常保存一次。旧自制紫针转为原版大紫针。认证机、卡迈克尔母版和供货回执使用新编号，机器里的物品与扩容随实物保留。手上有旧配方笔记且没有新版指南时，多份笔记合换一本；旧试剂瓶保留瓶内实物。已停用的专属索赔在能够确认来源时清理，不发生退款。已生成的化学家清单按原计划结束。

停用前，取出离心机和认证机内的瓶子、电池、药品及通用模组，放回原版背包或柜台，再正常保存并保留一份启用本 MOD 的完整存档副本。停用后重启游戏，使用单独的槽位继续游玩。要恢复模组物品与进度，请重新启用并载入该备份。

### 开发

源码按制药、药品、机器、柜台交易和供货划分。每个功能通过适配器读取游戏数据、执行玩法规则和写回结果。纯 C# 回归可独立运行，三套游戏回归使用开发者本机安装的程序集。功能入口、构建与测试命令见[开发说明](BUILDING.md)。

### 许可证

本 Mod 的代码、脚本、配置、文本和文档，以及随附的图片、音效、工坊预览图和构建生成的动画图集，统一采用 Apache License 2.0。游戏本体和外部依赖适用各自的许可条款。见[许可证全文](LICENSE)与[许可说明](LICENSING.md)。

## English

**Patent Medicine Crafting & Certification** is a gameplay mod for *Probably Stolen* by Kuon. The mod ID is `MedicineCraftingbyKuon`. Version `2026.12.01.1` supports Simplified Chinese, English, and Russian.

You can make all five medicines from day one. Use the Centrifuge to separate your mixture, then use the Chem Finisher to turn it into doses. You can sell them straight away or run them through the Medicine Certifier first. Higher Retired Chemist tiers add pages to your guide and unlock supplies he brings on visits, including Master Plates for two brands.

Certification affects how buyers assess a dose. A buyer with the right equipment or expertise can spot a defect at the counter and change the deal. Crafted Immunivax uses the same item ID as the large purple injector sold in shops. Each dose keeps its own origin, actual purity, and certification records when you save. Mod-specific post-sale claims are disabled.

To expand the Medicine Certifier, drag metal ingots onto it one at a time. Every four ingots add four columns on the right of its medicine tray, up to two expansions. Network registration uses one chip charge per batch with a four-column tray, two with eight columns, and three with twelve. Each machine saves its own expansion progress.

### Installation and saves

Subscribe on Steam Workshop, enable the mod in the game's mod menu, and restart. If you build it yourself, copy the generated `MedicineCraftingbyKuon` folder into the game's `Mods` directory. Use one installation method per save to avoid loading the same mod ID twice. [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3847108241)

Back up your saves before upgrading. For each slot you played with the first public release (November 27, 2026) or any later version, load the slot with this version and save normally once. Old crafted Immunivax converts to the base game's large purple injector. Certifiers, Carmicheal plates and supplier receipts adopt new identifiers. Machines retain their contents and expansion progress. Players holding old recipe notes receive one guide if they do not already own one. Old reagent bottles keep their contents. Recognizable retired claims are cleared without settling a refund. A visit already in progress keeps its existing stock plan.

Before disabling the mod, empty both the Centrifuge and the Medicine Certifier. Move bottles, batteries, medicines, and standard modules back to the base game's backpack or shelves. Save normally and keep a full backup made while the mod is enabled. After disabling it, restart and continue in a separate slot. To recover mod items and progress later, re-enable the mod and load the backup.

### Development

The source is organized around chemistry, medicines, machines, counter sales, and suppliers. Each uses an adapter to read game state, apply the mod's rules, and write back the result. The C# rules can be tested independently. The three game regression suites use assemblies from a local installation of *Probably Stolen*. [Build instructions, test commands, and code map (Chinese)](BUILDING.md)

### License

The mod's code, scripts, configuration, text, documentation, images, sound effects, Workshop preview, and generated animation atlases are released under the Apache License 2.0. The game and external dependencies retain their own licenses. [License](LICENSE) · [Licensing details (Chinese)](LICENSING.md)
