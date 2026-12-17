# 专利药制作与认证

[English](#english)

**Patent Medicine Crafting & Certification** 是 Kuon 为《深空当铺》（Probably Stolen）制作的玩法扩展。Mod ID 为 `MedicineCraftingbyKuon`，当前版本为 `2026.12.17.1`，支持简体中文、英语、俄语、法语、西班牙语（西班牙）、德语、日语和波兰语。

七种药从开局即可反应和成型。退休化学家按等级为指南添页，II 级起出售卡迈克尔母版，III 级起出售阿什文医疗母版，IV 级起出售帕斯泰尔母版。阿什文医疗母版基础售价为 1000，提取该厂同位素需要性能 +80%。玩家可以用离心机分离混合液，在制剂成型机完成生产，再选择直接出售或送入药品认证机。认证会改变成品的交易身份，买家的检测能力仍会影响成交。自制免疫宁与市售大紫针使用同一原版物品 ID，来源、真实纯度和认证凭证随实物保存。柜台识破会影响本笔交易，MOD 专属售后索赔已停用。

搅碎机可手动或自动将植皮罗非鱼卵和植皮片加工成活性凝胶糊，瓶子装不下的原料会保留。蓝血每袋 200 mL，以阿什文厂标和联网登记完成认证。纳洛通注射器每支 2 mL，只需卡迈克尔厂标。

地下交易用两支奥克西莫换一支免疫宁时，每支奥克西莫的真实纯度都须达到 60%。混放不同纯度的粉针时，交易所只取合格的两支。

把自己的自制免疫宁或原厂正品拖到自己的瓶子上，每次倒入一支的实有成分。假冒、过期、失效或召回的原厂针剂无法回瓶。瓶内空间不足时沿用原版溢出规则。

博士按退休化学家的等级出售你缺少的厂牌母版。放在后柜、装在自有认证机里或交给雇员的母版都算持有。丢失某厂最后一张母版后，可以再到博士处补买。

认证机也可从合格的厂牌商品提取同位素，普通和智能模式均为每件 3 µL，每件只可提取一次。「一板零嚼」提供卡迈克尔同位素，「营养果」和袋装「繁星果糊」提供帕斯泰尔同位素。其余食品仍须有包装，种子和认证母版不可提取。

卡迈克尔的噬菌霉素、奥克西莫和免疫宁凭正确厂标与本厂同位素完成认证。装入卡迈克尔母版时，机器无法联网登记。帕斯泰尔药品还需联网登记。

尚未持有网络入侵芯片时，超科技走私贩每次来访有机会带一枚。已经持有芯片时，走私贩只带其他货物。装在自有认证机里或交给雇员保管的芯片也算持有。博士每周一供应一枚，其他日期有 10% 的机会供货。

将金属锭逐个拖到药品认证机上，每投入 4 个，药品区向右增加 4 列，最多扩容两次。4、8、12 列药品区的每批联网登记分别消耗 1、2、3 次芯片次数，扩容进度随每台机器保存。

### 安装与存档

在本模组的设置齿轮中，「机身模组加成」提供性能、效率、质量三个倍率，认证机与离心机共用。范围为 0.2～2.0 倍，默认 1.0 倍。拖动滑块或手动输入倍率，可从信息图标预览 +50% 模组加成的效果。按「应用」后更新机器。悬停左侧显示已安装模组的标称加成，右侧显示当前倍率下的实际效果。

「药品 → 市售可制作专利药品纯度标准（价格基线）」默认选街头标准，也可选近药用级或药用级。普通新货按选定标准配药。模组管理的市售药和自制药按同一基线买卖，基准档按原价，更高档享受纯度溢价。切换后已有药品保留实际成分。

Steam 玩家可以订阅现版工坊条目，在游戏的模组菜单启用并重启。自行编译的玩家可将生成的 `MedicineCraftingbyKuon` 文件夹复制到游戏的 `Mods` 目录。同一存档使用一种安装方式，避免重复加载同一 Mod ID。[Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3847108241)

升级前备份存档。用本版逐个载入 2026 年 11 月 27 日公开首版及以后使用过本 MOD 的槽位，在游戏中正常保存一次。旧自制紫针转为原版大紫针。认证机、卡迈克尔母版和供货回执使用新编号，机器里的物品与扩容随实物保留。手上有旧配方笔记且没有新版指南时，多份笔记合换一本。仍用旧货号的试剂瓶由游戏按缺失物品处理，可以丢弃。已停用的专属索赔在能够确认来源时清理，不发生退款。已生成的化学家清单按原计划结束。

停用前，取出离心机和认证机内的瓶子、电池、药品及通用模组，放回原版背包或柜台，再正常保存并保留一份启用本 MOD 的完整存档副本。停用后重启游戏，使用单独的槽位继续游玩。要恢复模组物品与进度，请重新启用并载入该备份。

### 开发

源码按制药、药品、机器、柜台交易和供货划分。每个功能通过适配器读取游戏数据、执行玩法规则和写回结果。纯 C# 回归可独立运行，三套游戏回归使用开发者本机安装的程序集。功能入口、构建与测试命令见[开发说明](BUILDING.md)。

### 许可证

本 Mod 的代码、脚本、配置、文本和文档，以及随附的图片、音效、工坊预览图和构建生成的动画图集，统一采用 Apache License 2.0。游戏本体和外部依赖适用各自的许可条款。见[许可证全文](LICENSE)与[许可说明](LICENSING.md)。

## English

**Patent Medicine Crafting & Certification** is a gameplay mod for *Probably Stolen* by Kuon. The mod ID is `MedicineCraftingbyKuon`. Version `2026.12.17.1` supports Simplified Chinese, English, Russian, French, Spanish (Spain), German, Japanese, and Polish.

You can make all seven medicines from day one. Use the Centrifuge to separate your mixture, then use the Chem Finisher to turn it into doses. You can sell them straight away or run them through the Medicine Certifier first. Higher Retired Chemist tiers add guide pages and unlock Master Plates for Carmicheal at Tier II, Ashvin Medical at Tier III and Pastel at Tier IV. The Ashvin Medical plate has a base price of 1000. Extracting Ashvin isotopes requires +80% Performance.

Certification affects how buyers assess a dose. A buyer with the right equipment or expertise can spot a defect at the counter and change the deal. Crafted Immunivax uses the same item ID as the large purple injector sold in shops. Each dose keeps its own origin, actual purity, and certification records when you save. Mod-specific post-sale claims are disabled.

The blender can process Graft Tilapia Roe and Skin Grafts into Active Gel Mash manually or automatically. Ingredients that do not fit stay in the blender. Each bag contains 200 mL of “Blue Blood” and requires an Ashvin stamp and online registration. Each Naloxgone Injector uses 2 mL and requires only the Carmicheal stamp.

The Underground Exchange takes two Oxymo injectors for one Immunivax. Each injector must contain at least 60% Oxymo. If the bin contains a mix of purities, the exchange takes only two qualifying injectors.

Drag your crafted or genuine factory Immunivax injector onto a bottle you own to transfer one dose with all its ingredients. Counterfeit, expired, unusable and recalled stock cannot be poured. The game's usual overflow rules apply.

Dr. Jackson sells unlocked master plates for brands you are missing. Plates on your back counter, in your certifier or with your hireling count as yours. If you lose your last plate for a brand, you can buy a replacement from him.

The certifier also extracts 3 µL from each eligible branded item in either mode, once per unit. ZeroChew yields Carmicheal isotope. Fresh Nutrifruit and Galaxy Blend pouches yield Pastel isotope. Other foods qualify only if packaged. Seeds and master plates are ineligible.

Carmicheal Phagimycin, Oxymo and Immunivax need the correct stamp and signature isotope for full certification. The Carmicheal plate cannot register batches online. Pastel medicines also require a registry entry.

The Hypertech Smuggler may bring one Network Intrusion Chip per visit if you own none. Chips installed in your certifier or held by a hireling count as yours. Dr. Jackson offers a chip every Monday and has a 10% chance to offer one on other days.

To expand the Medicine Certifier, drag metal ingots onto it one at a time. Every four ingots add four columns on the right of its medicine tray, up to two expansions. Network registration uses one chip charge per batch with a four-column tray, two with eight columns, and three with twelve. Each machine saves its own expansion progress.

### Installation and saves

Open the mod's settings gear to adjust the Performance, Efficiency and Quality multipliers under **Machine module effects**. Each ranges from 0.2× to 2.0× and defaults to 1.0×. Drag the slider or type a multiplier. The info icon previews the result for a +50% module bonus. Press **Apply** to use them on both the certifier and the centrifuge. Their tooltips show the installed bonus alongside its actual effect.

Under **Medicine**, choose the retail grade and price baseline. Street Standard is the default. Near Pharma and Pharma Grade are also available. Ordinary new stock uses the chosen grade. Supported medicines trade at the original price at that grade and earn a premium at higher grades. Existing doses retain their composition.

Subscribe on Steam Workshop, enable the mod in the game's mod menu, and restart. If you build it yourself, copy the generated `MedicineCraftingbyKuon` folder into the game's `Mods` directory. Use one installation method per save to avoid loading the same mod ID twice. [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3847108241)

Back up your saves before upgrading. For each slot you played with the first public release (November 27, 2026) or any later version, load the slot with this version and save normally once. Old crafted Immunivax converts to the base game's large purple injector. Certifiers, Carmicheal plates and supplier receipts adopt new identifiers. Machines retain their contents and expansion progress. Players holding old recipe notes receive one guide if they do not already own one. The game loads reagent bottles that still have a retired item ID as missing items. They can be discarded. Recognizable retired claims are cleared without settling a refund. A visit already in progress keeps its existing stock plan.

Before disabling the mod, empty both the Centrifuge and the Medicine Certifier. Move bottles, batteries, medicines, and standard modules back to the base game's backpack or shelves. Save normally and keep a full backup made while the mod is enabled. After disabling it, restart and continue in a separate slot. To recover mod items and progress later, re-enable the mod and load the backup.

### Development

The source is organized around chemistry, medicines, machines, counter sales, and suppliers. Each uses an adapter to read game state, apply the mod's rules, and write back the result. The C# rules can be tested independently. The three game regression suites use assemblies from a local installation of *Probably Stolen*. [Build instructions, test commands, and code map (Chinese)](BUILDING.md)

### License

The mod's code, scripts, configuration, text, documentation, images, sound effects, Workshop preview, and generated animation atlases are released under the Apache License 2.0. The game and external dependencies retain their own licenses. [License](LICENSE) · [Licensing details (Chinese)](LICENSING.md)
