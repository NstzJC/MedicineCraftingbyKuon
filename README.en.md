# Patent Medicine Crafting & Certification

[简体中文](README.md) · [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3847108241) · [Build and test](BUILDING.md) · [Report an issue](https://github.com/NstzJC/MedicineCraftingbyKuon/issues)

Kuon's mod for *Probably Stolen* adds recipes for **seven medicines from the base game**. Two new machines, the **Centrifuge** and the **Medicine Certifier**, let players separate ingredients, manufacture their own stock and certify it for sale.

[![Animated Centrifuge and Medicine Certifier with the seven craftable medicines](src/Workshop/preview.gif)](https://steamcommunity.com/sharedfiles/filedetails/?id=3847108241)

## Gameplay improvements

| Gameplay problem | What the mod adds |
|---|---|
| Medicines such as Immunivax and Synaprest lack crafting recipes, leaving players dependent on outside suppliers. | Use the game's existing bottle reactions and Chem Finisher. All seven recipes work from day one. The Retired Chemist provides an in-game guide at Tier II and adds pages at higher tiers. |
| Removing impurities uses filters and can take several passes. | Select an ingredient on the Centrifuge, preview the amount and transfer it to a second bottle. Performance increases throughput, Quality separates finer particles and Efficiency reduces power consumption. |
| Refining a batch costs extra time and electricity. | Higher purity earns a premium above a configurable retail standard. Factory and crafted medicines use the same price baseline. Players can also adjust the yield of each ingredient. |
| Two doses of equal purity can have different origins and credentials. | The Medicine Certifier supports batch stamping, isotope extraction, irradiation and online registration. Buyers consider purity, certification and their own ability to spot defects when deciding whether to buy and how much to offer. |

## Medicines and certification

The Retired Chemist's tier determines which recipes appear in the guide and which master plates go on sale. Players who know a recipe can use it before obtaining the guide. Dr. Jackson sells both machines and can replace missing plates for unlocked brands.

| Master plate | Medicines and guide tier | Full certification |
|:---:|---|---|
| <img src="src/Art/pe_carmicheal_master_plate.png" width="56" alt="Carmicheal"><br>Carmicheal | Tier II · Phagimycin Pills, Oxymo, Naloxgone<br>Tier III · Immunivax | Naloxgone requires only the stamp. The other three also require Carmicheal isotope. |
| <img src="src/Art/pe_ashvins_master_plate.png" width="56" alt="Ashvin Medical"><br>Ashvin Medical | Tier III · Bag of Blue Blood | Ashvin stamp and online registration. No irradiation required. |
| <img src="src/Art/pe_pastel_master_plate.png" width="56" alt="Pastel"><br>Pastel | Tier IV · Synaprest | Pastel stamp, Pastel isotope and a valid registry entry. |
| Ordinary medical supplies | Tier III · Nightingale Salve | Ready to sell without certification. |

By default, uncertified patent medicines count as contraband. Upper-level buyers refuse them. Willing buyers normally value them at 50% of the regular price. Buyers with an analyzer who are not security officers may offer 75%. Partially certified medicines can pass some inspections. If a buyer spots a defect, the game reassesses the item and its price.

To focus on crafting, select **No certification required** under Medicine in the mod settings. This temporarily treats all crafted patent medicines, including existing stock, as fully certified. Switching back restores each item's actual certification status. Origin, purity and isotope donor eligibility stay unchanged.

<details>
<summary>Production, machine upgrades and trading details</summary>

- **Batch progress.** Heated reactions pause outside their temperature range and resume when the temperature recovers. Progress is saved with the bottle. The base game's blender can process Graft Tilapia Roe and Skin Grafts manually or automatically into Active Gel Mash for Blue Blood.
- **Machine upgrades.** The Centrifuge starts at up to 20 mL per run. Every four metal ingots add four columns to the certifier tray. A batch that needs online registration costs one, two or three chip charges at 24, 48 or 72 cells respectively.
- **Certification supplies.** Master plates are reusable. Eligible factory doses and certain branded goods can each donate isotope once. An installed Network Intrusion Chip accumulates progress overnight and provides charges for online registration.
- **Composition and trade.** Actual ingredients determine drug effects. The Underground Exchange requires two Oxymo injectors of at least 60% purity each for one Immunivax. Players can pour crafted or eligible factory Immunivax back into a bottle they own.
- **Balance settings.** Set the yield of the seven medicinal ingredients and Active Gel together or individually from 10% to 300%. Input costs and reaction times stay the same. Excess output is lost when a bottle fills up. Machine Performance, Quality and Efficiency bonuses each scale from 0.2× to 2.0×.

</details>

## Engineering

The mod uses C#, Unity Mono, the game's mod API and Harmony. Item registration, configuration and lifecycle events use the official API. Harmony patches integrate with the game's internal reaction order and trade settlement methods.

| Design | Implementation and verification |
|---|---|
| Independently testable gameplay rules | [Core](src/Core) runs without Unity. The [reaction tests](tests/CoreRules/ReactionInvariants.cs) cover seven recipes, four batch sizes and five yield settings. |
| Rollback on failed batch operations | The [certifier](src/Machines/CertifierBatchAdapter.cs) rechecks items and costs before committing. [Machine tests](tests/CertificationDisplayAndDose.ps1) simulate a failed final power draw and verify credentials, isotope balances, chip charges and the contents of both centrifuge bottles. |
| Fault isolation in trading | Barter previews and payments use separate game methods. If a required filter fails, only the Immunivax order pauses. Materials and quota are preserved. [Fault tests](tests/AuditItems.cs) cover missing patches, failed registration and settlement after recovery. |
| Save migration | The [compatibility layer](src/Compatibility) handles legacy items, supplier receipts and settings. [Migration tests](tests/LegacySaveRetirement.ps1) use the game's save methods on a private copy and check that migrated saves still load after removing compatibility modules. |
| Integration tests against game assemblies | The [host suite](tests/WaterQuality.ps1) uses locally installed game assemblies and Mono to test startup in eight languages, configuration, enabling and disabling, production, suppliers and trading. Visual layout still requires in-game checks. |

With the .NET 10 SDK installed, run the standalone rules suite from the repository root. No game installation is required for this suite.

```sh
dotnet run --project tests/CoreRules/CoreRules.csproj -c Release
```

See [BUILDING.md](BUILDING.md) for build instructions, host tests and a source map in Chinese.

## Installation and saves

[Subscribe on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3847108241), enable the mod in the game's Mods menu and restart. For local builds, copy the generated `MedicineCraftingbyKuon` folder into the game's `Mods` directory. Use one installation method at a time.

Available in Simplified Chinese, English, Russian, French, Spanish (Spain), German, Japanese and Polish. This page describes the [repository version](src/manifest.xml). The Workshop build may differ.

<details>
<summary>Upgrading an old save or disabling the mod</summary>

**Back up your saves before upgrading.** Load and save each slot used with this mod. Old crafted Immunivax converts to the base game's large purple injector. Certifiers, Carmicheal plates and supplier receipts adopt new IDs. Machines keep their contents and expansions. Old recipe notes become one guide if you don't already own it. Bottles still using retired IDs load as missing items and can be discarded. Identifiable retired claims are cleared without a refund.

**Empty both machines before disabling.** Move bottles, batteries, medicines and standard modules to the base game's backpack or shelves. Save normally and keep a complete backup with the mod enabled. Restart after disabling and continue in a separate slot. To recover mod items and progress, re-enable the mod and load that backup.

</details>

[Apache-2.0](LICENSE) · [Licensing details (Chinese)](LICENSING.md)
