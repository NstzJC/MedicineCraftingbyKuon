using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

public static partial class WaterQualityChecks
{
    public static string AuditProfileRoot;
    private static int stockUpperBound;

    public static int DrawItemTestInt(int minimum, int maximum) =>
        maximum == stockUpperBound && minimum >= 2400 ? maximum - 1 : minimum;

    private static void SelectPurityStandard(string grade)
    {
        var setting = (ConfigEntry<string>)ModConfig.Find(ModId).Get("medicine_purity_baseline");
        AccessTools.Method(typeof(ConfigEntry<string>), "ApplyValue").Invoke(setting, new object[] { grade });
        ((Action<string>)AccessTools.Field(typeof(ModHook), "OnModConfigApplied").GetValue(null))(ModId);
    }

    // The scene's translation stub prints only its key. Preserve both native arguments to the labeler template.
    private static void FormatPurityLabel(string __0, object[] __1, ref string __result)
    {
        if (__0 == "mech_label_condition_value") __result = string.Format("{0} ({1}%)", __1);
    }

    private static void AuditPurityPrices(Harmony scene, PlayerStore player, List<GameItem> saleShelf)
    {
        string[] ids = { "phagimycin_pill", "unlicensed_phagimycin_pill", "salve", "black_injector",
            "pink_injector", "large_purple_injector", "pure_white_injector", "blue_blood_bag" };
        foreach (var standard in new[] { ("street_standard", 60, 80), ("near_pharma", 80, 90), ("pharma_grade", 90, 99) })
        {
            SelectPurityStandard(standard.Item1);
            foreach (string id in ids)
            {
                var stock = DirectoryMaster.Item(id, true);
                var grade = ChemicalProductHelper.GetChemicalFeature(stock);
                double percent = ChemicalProductHelper.GetPurity(stock);
                Check(grade != null && grade.GetCurrentItemCondition().identifier == standard.Item1 &&
                    grade.GetCurrentValueMod() == 0 && percent >= standard.Item2 && percent < standard.Item3,
                    "PURITY stock " + id + " at " + standard.Item1 + " has measured purity " + percent + "% and zero price adjustment");
            }
            stockUpperBound = 40 * standard.Item3;
            var last = DirectoryMaster.Item("large_purple_injector", true);
            Check(last.GetTagReadonly("CURRENT_PART_PE_IMMUNIVAX").GetInt() == stockUpperBound - 1 &&
                ChemicalProductHelper.GetChemicalFeature(last).GetCurrentItemCondition().identifier == standard.Item1 &&
                ChemicalProductHelper.GetChemicalFeature(last).GetCurrentValueMod() == 0,
                "PURITY highest possible stock draw stays in " + standard.Item1 + " at " + (stockUpperBound - 1) + "/4000 uL");
            stockUpperBound = 0;
        }

        SelectPurityStandard("near_pharma");
        CheckProductionAtTierZero(fillerOnly: true);
        var original = DirectoryMaster.Item("large_purple_injector", true);
        var outside = DirectoryMaster.Item("fanta_pill", true);
        var control = ItemConditionList.CreateNearPharma();
        ChemicalProductHelper.SetPurityFeature(original, control, control);
        ChemicalProductHelper.SetPurityFeature(outside, control, control);
        var feature = ChemicalProductHelper.GetChemicalFeature(original);
        var other = ChemicalProductHelper.GetChemicalFeature(outside);
        var pharma = ItemConditionList.CreatePharmaGrade();
        Check(feature.GetCurrentValueMod() == 0 && other.GetCurrentValueMod() == 40 &&
            ReferenceEquals(feature.realCondition, other.realCondition), "PURITY items share a condition but use separate prices");
        AuditPricingReload(scene, player, feature);
        feature.fakeCondition = pharma;
        feature.isFeatureMatch = false;
        Check(original.GetNegociatedValue() == 211 && feature.GetFormattedFakeModifier().Contains("+32%") &&
            feature.GetFormattedActualModifier().Contains("(0%)") && other.GetCurrentValueMod() == 40,
            "PURITY mislabeled purple injector quotes 211 and shows separate +32% / 0% modifiers");
        var before = ChemicalHelper.GetTotalVolume(original);
        original.unitCount = 2;
        var part = original.GetSplitItem(1);
        var partFeature = ChemicalProductHelper.GetChemicalFeature(part);
        Check(original.unitCount == 1 && part.unitCount == 1 && partFeature.GetCurrentValueMod() == 32 &&
            partFeature.realCondition.identifier == "near_pharma" && partFeature.fakeCondition.identifier == "pharma_grade",
            "PURITY native split retains both grades and links the child's new feature");
        feature.SetExposed(true);
        Check(original.GetNegociatedValue() == 160 && partFeature.GetCurrentValueMod() == 32 &&
            other.GetCurrentValueMod() == 40 && control.modValue == 40 && pharma.modValue == 85,
            "PURITY revealing the parent changes its quote alone; shared source grades retain +40 and +85");

        var row = StandIn<LabelerElement>();
        scene.Patch(AccessTools.Method(typeof(LocHelper), "GetLocalizedMechanic"),
            postfix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(FormatPurityLabel)));
        AccessTools.Field(typeof(LabelerElement), "thisFeature").SetValue(row, feature);
        string[] Options() => ((IEnumerable)AccessTools.Method(typeof(LabelerElement), "CreateOptionList")
            .Invoke(row, new object[] { feature.category })).Cast<object>()
            .Select(option => (string)AccessTools.Property(option.GetType(), "text").GetValue(option, null)).ToArray();
        var managedOptions = Options();
        Check(managedOptions.Any(label => label.Contains("+32")) && !managedOptions.Any(label => label.Contains("+85")),
            "PURITY labeler options use the selected medicine's prices: " + string.Join(" / ", managedOptions));
        AccessTools.Field(typeof(LabelerElement), "thisFeature").SetValue(row, other);
        Check(Options().Any(label => label.Contains("+85")) && Options().Any(label => label.Contains("+40")),
            "PURITY native control's labeler options retain the original values");

        var foreignMix = DirectoryMaster.Item("pink_injector", true);
        ChemicalHelper.InitChemItem(foreignMix, true, true);
        ChemicalHelper.SetChemContentUL(foreignMix, "caffeine", 850);
        ChemicalHelper.SetChemContentUL(foreignMix, "starch", 150);
        ChemicalProductHelper.InitChemicalProduct(foreignMix, "caffeine");
        Check(ChemicalProductHelper.GetChemicalFeature(foreignMix).GetCurrentValueMod() == 40,
            "PURITY a registered pink injector repurposed for caffeine now uses the original price");

        var rebuilt = DirectoryMaster.Item("large_purple_injector", true);
        var retired = ChemicalProductHelper.GetChemicalFeature(rebuilt);
        rebuilt.RemoveFeatureByCategory(retired.category);
        ChemicalProductHelper.SetPurityFeature(rebuilt, control, control);
        Check(ChemicalProductHelper.GetChemicalFeature(rebuilt).GetCurrentValueMod() == 0 && retired.GetCurrentValueMod() == 40,
            "PURITY original three-argument setter tracks the replacement feature and releases the detached one");
        foreach (var end in new[] { (0, "starch_grade", -96), (99, "lab_pure", 68) })
        {
            ChemicalHelper.InitChemItem(rebuilt, true, true);
            ChemicalHelper.SetChemContentUL(rebuilt, "pe_immunivax", end.Item1 * 40);
            ChemicalHelper.SetChemContentUL(rebuilt, "starch", 4000 - end.Item1 * 40);
            ChemicalProductHelper.InitChemicalProduct(rebuilt, "pe_immunivax");
            var measured = ChemicalProductHelper.GetChemicalFeature(rebuilt);
            Check(measured.GetCurrentItemCondition().identifier == end.Item2 && measured.GetCurrentValueMod() == end.Item3 &&
                ChemicalProductHelper.GetPurity(rebuilt) == end.Item1, "PURITY measured " + end.Item1 + "% is valued at " + end.Item3 + "%");
        }

        var nodes = SaveManager.EncodeNodes(original);
        foreach (var node in nodes) { node.OnBeforeSerialize(); node.OnAfterDeserialize(); }
        SelectPurityStandard("pharma_grade");
        var decoded = SaveManager.DecodeNodes(nodes);
        AuditModMethod("SessionItems", "ReprojectItem").Invoke(null, new object[] { decoded });
        var decodedGrade = ChemicalProductHelper.GetChemicalFeature(decoded);
        Check(ChemicalHelper.GetTotalVolume(decoded) == before &&
            ChemicalProductHelper.GetPurity(decoded) == ChemicalProductHelper.GetPurity(original) &&
            decodedGrade.GetCurrentItemCondition().identifier == "near_pharma" && decodedGrade.GetCurrentValueMod() == -24 &&
            feature.GetFormattedActualModifier().Contains("(-24%)"), "PURITY native node round-trip preserves dose; higher baseline reprices to -24%");
        SelectPurityStandard("street_standard");
        Check(original.GetNegociatedValue() == 224 && partFeature.GetCurrentValueMod() == 85 && other.GetCurrentValueMod() == 40,
            "PURITY switching back restores original pricing without refilling or relabeling inventory");

        SelectPurityStandard("near_pharma");
        GeneralHelper.SetItemOwned(original, false);
        var optionField = AccessTools.Field(typeof(EmporiumOption), "<Instance>k__BackingField");
        var previousOption = optionField.GetValue(null);
        var previousReputations = player.storeReputations;
        var previousBuyer = player.currentClientInstance;
        try
        {
            var options = StandIn<EmporiumOption>();
            options.moveBoughtItemsToInventory = false;
            optionField.SetValue(null, options);
            player.storeReputations = new List<StoreReputation>();
            player.playerCash = 1000;
            player.BuyItem(original);
            Check(player.playerCash == 840 && GeneralHelper.IsItemOwned(original) &&
                original.GetTagReadonly("BOUGHT_PRICE_TAG").GetInt() == 160, "PURITY native BuyItem pays and records 160");
            var purchaser = new StoreClient { useClientBudget = true };
            purchaser.clientBuyingIdList.Add(original.identifier);
            purchaser.OverrideBudget(150);
            var holder = StandIn<StoreClientInstance>();
            AccessTools.Field(typeof(StoreClientInstance), "storeClient").SetValue(holder, purchaser);
            player.currentClientInstance = holder;
            int received = 0;
            purchaser.onItemBought = (sold, amount) => { if (ReferenceEquals(sold, original)) received += amount; };
            player.SellItem(original);
            var receipt = player.soldItemsTracker.Single(record => record.itemUniqueId == original.uniqueId);
            Check(player.playerCash == 990 && received == 150 && receipt.soldPrice == 150 &&
                purchaser.GetBudget() == 0 && saleShelf.Contains(original), "PURITY native SellItem caps quote 160 at budget 150 and records the payment");
            player.soldItemsTracker.Remove(receipt);
            saleShelf.Remove(original);
        }
        finally
        {
            player.currentClientInstance = previousBuyer;
            player.storeReputations = previousReputations;
            optionField.SetValue(null, previousOption);
            SelectPurityStandard("street_standard");
        }
    }

    private static int foreignPriceReads;
    private static void CountForeignPriceRead() => foreignPriceReads++;

    private static void AuditPricingReload(Harmony scene, PlayerStore player, ItemFeature baselineGrade)
    {
        var holder = StandIn<StoreClientInstance>();
        AccessTools.Field(typeof(StoreClientInstance), "storeClient").SetValue(holder, new StoreClient {
            clientIntent = StoreClient.ClientIntent.BUY, clientFaction = "FACTION_LOWER_LEVEL", CanExposeChem = true
        });
        var dose = DirectoryMaster.Item("large_purple_injector", true);
        GeneralHelper.SetItemOwned(dose);
        AuditModMethod("BrandCertification", "MarkOutput").Invoke(null, new object[] { dose });
        var pendingId = (string)AccessTools.Field(itemsMod.GetType(ModId + ".SaveKeys"), "PendingFeature").GetRawConstantValue();
        var pending = dose.FindItemFeatureByID(pendingId);
        var shared = AccessTools.Method(typeof(ItemFeature), nameof(ItemFeature.GetCurrentValueMod));
        var observer = new HarmonyMethod(typeof(WaterQualityChecks), nameof(CountForeignPriceRead));
        var owner = new Harmony(Owner);
        var previousBuyer = player.currentClientInstance;
        try
        {
            player.currentClientInstance = holder;
            scene.Patch(shared, postfix: observer);
            long originalQuote = dose.GetNegociatedValue();
            void CheckPrices(string stage)
            {
                foreignPriceReads = 0;
                int discount = pending.GetCurrentValueMod(), purity = baselineGrade.GetCurrentValueMod();
                int reads = foreignPriceReads;
                long quote = dose.GetNegociatedValue();
                var installed = Harmony.GetPatchInfo(shared).Postfixes.Where(p => p.owner == Owner).ToArray();
                Check(discount == -25 && purity == 0 && reads == 2 && quote == originalQuote &&
                    installed.Count(p => p.PatchMethod == AuditModMethod("PendingMedicineQuote", "Postfix")) == 1 &&
                    installed.Count(p => p.PatchMethod == AuditModMethod("MedicinePurityPricing", "Postfix")) == 1,
                    $"PRICE RELOAD {stage}: analyzer {discount}%, purity {purity}%, quote {quote}, foreign reads {reads}");
            }
            void ReloadPurity()
            {
                var setter = AccessTools.Method(typeof(ChemicalProductHelper), nameof(ChemicalProductHelper.SetPurityFeature),
                    new[] { typeof(GameItem), typeof(ItemCondition), typeof(ItemCondition) });
                owner.Unpatch(setter, AuditModMethod("PurityFeatureOwner", "Postfix"));
                AuditModMethod("StorePatches", "InstallLocalized").Invoke(null, null);
                CheckPrices("purity");
            }
            void ReloadCounter()
            {
                var target = AccessTools.Method(typeof(ContrabandHelper), nameof(ContrabandHelper.ApplyContrabandFeature));
                owner.Unpatch(target, AuditModMethod("PendingContrabandPremium", "Prefix"));
                AuditModMethod("StorePatches", "OnInventoryReady").Invoke(null, null);
                CheckPrices("counter");
            }
            CheckPrices("baseline");
            ReloadPurity();
            ReloadCounter();
            ReloadPurity();
        }
        finally
        {
            scene.Unpatch(shared, observer.method);
            player.currentClientInstance = previousBuyer;
        }
    }
}
