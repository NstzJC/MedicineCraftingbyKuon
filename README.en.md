# Patent Medicine Crafting & Certification

**A gameplay mod for *Probably Stolen* by Kuon** · [简体中文](README.md) · [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3847108241) · [Build & test](BUILDING.md) · [Report an issue](https://github.com/NstzJC/MedicineCraftingbyKuon/issues)

[![The Centrifuge and Medicine Certifier in motion, plus all seven craftable medicines](src/Workshop/preview.gif)](https://steamcommunity.com/sharedfiles/filedetails/?id=3847108241)

> **You made it in the back room last night. This morning, the serial number checks out.**

Three corporations hold the patents. You know a retired chemist, you have a machine that can extract a manufacturer's signature isotope, and you just got hold of a chip that can write to the company registry.

**Craft seven medicines from the base game starting on day one.** Two new machines with pixel animations and sound effects let you separate ingredients, stamp a batch, irradiate it and register it online. How much of that is worth doing? Take a look at who's standing across the counter.

[Your first sale](#your-first-sale) · [The three brands](#the-three-brands) · [Making Blue Blood](#making-blue-blood) · [Machines and settings](#machines-and-settings) · [Installation and saves](#installation-and-saves) · [Development](#development)

## Your first sale

You've filled a batch of Immunivax injectors. The purity is excellent. **The space for the manufacturer's mark is blank.**

- **Sell now.** Uncertified patent medicine counts as contraband. A willing buyer normally values it at half price. A buyer with an analyzer who isn't security may go to 75%. Upper-level customers refuse it outright.
- **Stamp the batch.** The Carmicheal master plate is reusable. A casual buyer might take the mark at face value. Someone who can spot counterfeit cigarettes can also catch a stamp-only job.
- **Finish the paperwork.** Extract Carmicheal's isotope from genuine stock and irradiate your Immunivax. With the right stamp and isotope, the batch is fully certified. Now you can negotiate over purity and price.

That same stamp is all you need for a white Naloxgone injector. For a black Synaprest injector, Pastel expects a registry entry as well as its stamp and isotope.

## The three brands

Upgrade the **Retired Chemist** to Tier II to get the in-game guide. Each promotion adds pages to the same book and brings new master plates to the counter. If you already know a recipe, you can start cooking before you get the book.

| Plate | Guide tier | Medicine | Full certification |
|:---:|:---:|---|---|
| <img src="src/Art/pe_carmicheal_master_plate.png" width="60" alt="Carmicheal plate"> | II | **Carmicheal** · Phagimycin Pills, Oxymo (pink), Naloxgone (white) | Stamp only for Naloxgone. Add Carmicheal isotope for the pills and Oxymo. |
| <img src="src/Art/pe_carmicheal_master_plate.png" width="60" alt="Carmicheal plate"> | III | **Carmicheal** · Immunivax (large purple) | Stamp and Carmicheal isotope. The Carmicheal plate has no online registration step. |
| <img src="src/Art/pe_ashvins_master_plate.png" width="60" alt="Ashvin Medical plate"> | III | **Ashvin Medical** · Bag of Blue Blood | Ashvin stamp and online registration. Blue Blood can't be irradiated or used as an isotope donor. |
| <img src="src/Art/pe_pastel_master_plate.png" width="60" alt="Pastel plate"> | IV | **Pastel** · Synaprest (black) | Stamp, Pastel isotope and a valid registry entry. |
| — | III | **Nightingale Salve** | Ordinary medical supplies. Sell straight from the Chem Finisher. |

At Tier IV the Chemist also brings **five factory Synaprest injectors at 15% off** on every visit. Resell them, use them or extract their isotope. Open the certifier to see eligible factory donors outlined in green and medicines with incomplete certification in orange.

<details>
<summary><strong>What about relabeling, bartering and pouring a dose back into a bottle?</strong></summary>

- A label can fool a buyer. It won't change the ingredients or the effects of taking the dose yourself.
- The Underground Exchange trades two Oxymo injectors for one Immunivax. Each injector needs at least 60% real Oxymo. A 100% dose can't make up for a 59.975% dose. Only qualifying doses are taken from mixed stock. If the selection hooks fail, this order pauses and you keep your materials and quota.
- Drag your own crafted or genuine factory Immunivax onto a bottle you own to pour in one dose, including its impurities. Counterfeit, expired, unusable or recalled factory stock cannot be poured. Leave room for the liquid. Normal overflow rules apply.
- Crafted and factory Immunivax share the base game's large purple injector ID. Origin, composition and credentials stay with the item across saves. An inspection can change the deal at the counter. Mod-specific post-sale claims are disabled.

</details>

## Making Blue Blood

**What's a piece of Graft Tilapia roe worth? Ask again after you've turned it into Blue Blood.**

1. **Blend.** Feed the blender Graft Tilapia Roe or Skin Grafts, manually or automatically. Whole items that won't fit in the bottle stay in the machine.
2. **Separate.** At default yield, combine 50 mL of Active Gel Mash with 100 mL of stabilizer. Hold at 140–160°C for about 20 seconds. You'll get 25 mL of Active Gel, 25 mL of impurities and all 100 mL of your stabilizer back.
3. **Spin and react.** Isolate the gel with the Centrifuge. Add an equal volume of Phagimycin and hold at 70–90°C for about 20 seconds. That 25 mL of gel makes 50 mL of Blue Blood ingredient.
4. **Pack and sell.** Separate and dry the product. The Chem Finisher packs 200 mL per bag. Fit the Ashvin plate, stamp the batch and register it online.

Reactions advance one second at a time. Heated steps pause outside their temperature range and resume when the temperature recovers. **You can save and reload halfway through a batch.**

## Machines and settings

Dr. Jackson sells both machines. To save filters, pick the component you want and spin it into a second bottle. The **Centrifuge** starts at up to 20 mL per run. Performance raises throughput, Quality separates finer particles and Efficiency cuts power use.

The **Medicine Certifier** starts with 24 cells. Every four metal ingots add four columns, up to 72 cells. Online registration costs one, two or three chip charges per batch as the tray expands. Fill that big tray before spending your charges.

<details>
<summary><strong>Where do I find plates, isotopes and chip charges?</strong></summary>

- **Master plates** become available as the Chemist levels up. Dr. Jackson can replace the last missing plate of an unlocked brand. Plates in your machines or held by a hireling count as yours.
- **Isotopes** are stored by company in each machine. Ordinary extraction takes 20 µL from each eligible factory dose. Smart extraction preserves the donor's isotope by spending the amount needed for one irradiation. Better Efficiency leaves you more to use on the next batch.
- **Check the packaging.** ZeroChew yields Carmicheal isotope. Fresh Nutrifruit and Galaxy Blend pouches yield Pastel isotope. Eligible branded goods yield 3 µL per unit, once only. Seeds and master plates are ineligible.
- **Network Intrusion Chips** are available from Dr. Jackson every Monday, with a 10% chance on other days. The Hypertech Smuggler may bring one if you own none. An installed chip earns 50 points per night at base performance. Every 100 points buys one charge.

</details>

| Want to… | Mod setting |
|---|---|
| Focus on chemistry | Choose **No certification required** to treat crafted stock as certified. Switching back restores each item's actual credentials. Origin and purity stay intact. |
| Increase one ingredient's yield | Set a global yield or override any of seven medicinal ingredients and Active Gel separately. Range 10–300%, default 100%. Time and input costs stay the same. Excess output is lost if the bottle fills up. |
| Tune the premium on purer stock | Choose Street Standard, Near Pharma or Pharma Grade as the retail baseline. Higher grades earn a premium. Existing stock keeps its composition. |
| Adjust machines | Scale Performance, Efficiency and Quality individually from 0.2× to 2×. Animations can run continuously, on use, stay still or follow the vanilla machine animation mod. |

## Installation and saves

**[Subscribe on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3847108241)**, enable the mod in the game's Mods menu and restart. For local builds, copy the generated `MedicineCraftingbyKuon` folder into the game's `Mods` directory. Use one installation method at a time.

Available in Simplified Chinese, English, Russian, French, Spanish (Spain), German, Japanese and Polish. This page describes the [source version](src/manifest.xml). The Workshop build may differ.

<details>
<summary><strong>Upgrading an old save or disabling the mod</strong></summary>

**Back up your saves first.** Load and save each slot used with the first public release (November 27, 2026) or later. Old crafted Immunivax converts to the base game's large purple injector. Certifiers, Carmicheal plates and supplier receipts adopt new IDs. Machines keep their contents and expansions. Old recipe notes become one guide if you don't already own it. Bottles still using retired IDs load as missing items and can be discarded. Identifiable retired claims are cleared without a refund.

**Before disabling**, empty both machines. Move bottles, batteries, medicines and standard modules to the base game's backpack or shelves. Save normally and keep a complete backup with the mod enabled. Restart after disabling and continue in a separate slot. To recover mod items and progress, re-enable the mod and load that backup.

</details>

## Development

The base game previews a barter and collects payment through different methods. In a fault test, removing just the payment filter left the preview showing zero eligible doses while the night shift accepted two starch-only injectors. The [trade regression](tests/AuditItems.cs) now removes the filters, checks stock and quota, restores the hooks and verifies that only the two qualifying doses are taken.

- [Core rules](src/Core) run without Unity. The [reaction suite](tests/CoreRules/ReactionInvariants.cs) tests seven recipes across four batch sizes and five yield settings, checking inputs, outputs, catalysts and pauses at each step.
- The [host tests](tests/WaterQuality.ps1) use local game assemblies and Mono to exercise startup in eight languages, items, trading and suppliers. The [migration suite](tests/LegacySaveRetirement.ps1) runs on a private copy of an old save and checks that migrated items still load after removing the compatibility modules.

```sh
dotnet run --project tests/CoreRules/CoreRules.csproj -c Release
```

[Build and test instructions (Chinese)](BUILDING.md) · [Report an issue](https://github.com/NstzJC/MedicineCraftingbyKuon/issues) · [Apache-2.0](LICENSE) · [Licensing details (Chinese)](LICENSING.md)
