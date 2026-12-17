using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

// Runs in an isolated game-Mono process. Recording the last hand-off keeps the
// supplier's real draft, random indexing and per-visit removal code in the test.
public static partial class WaterQualityChecks
{
    private const string SupplyChipId = "PE_network_registration_chip";
    private const string SmugglerId = "hypertech_smuggler";
    private static readonly List<GameItem> supplyOffers = new List<GameItem>();
    private static Func<GameItem> supplyChipFactory;
    private static int supplyFirstIndex, supplyLaterIndex, supplyDraws;

    private static bool ChooseSupplyIndex(int __0, int __1, ref int __result)
    {
        if (__0 != 0) throw new InvalidOperationException("Unexpected supplier draw bounds");
        __result = Math.Min(supplyDraws++ == 0 ? supplyFirstIndex : supplyLaterIndex, __1);
        return false;
    }

    private static bool AllocateSupplyItem(string __0, ref GameItem __result)
    {
        __result = NewItem(__0);
        return false;
    }

    private static bool MakeSupplyStock(string __0, ref GameItem __result)
    {
        __result = __0 == SupplyChipId ? supplyChipFactory() : NewItem(__0);
        return false;
    }

    private static bool CaptureSupplyOffer(GameItem __0, bool __1, ref bool __result)
    {
        if (__1) throw new Exception("Supplier handed off player-owned stock");
        supplyOffers.Add(__0);
        __result = true;
        return false;
    }

    public static void AuditSupply()
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == ModId);
        var owner = new Harmony(Owner);
        var scene = new Harmony("test.medicine.supply-audit");
        var field = AccessTools.Field(typeof(PlayerStore), "instance");
        var oldPlayer = field.GetValue(null);
        var player = StandIn<PlayerStore>();
        player.networkUpgrade = new Dictionary<string, NetworkUpgrade>();
        player.modData = new Dictionary<string, string>();
        field.SetValue(null, player);
        try
        {
            AuditSmuggler(mod, owner, player);
            AuditChemist(mod, owner);
            AuditNetworkFields(mod, owner, player);
            AuditRecipeConflicts(mod);
            AuditDisplayLabels(owner, mod);
            AuditTooltips(mod, owner);
            AuditConfigChoices(mod, scene);
            AuditDestroyedViews(mod, owner, scene);
        }
        finally
        {
            scene.UnpatchAll(scene.Id);
            field.SetValue(null, oldPlayer);
        }
    }

    private static void AuditSmuggler(Assembly mod, Harmony owner, PlayerStore player)
    {
        var type = mod.GetType(ModId + ".SmugglerChipStock", true);
        var action = (MethodInfo)AccessTools.Method(type, "TargetMethod").Invoke(null, null);
        var originalPool = (string[])AccessTools.Field(typeof(StoreClientListSupplier), "HYPERTECH_SMUGGLER_STOCK").GetValue(null);
        var snapshot = originalPool.ToArray();
        var onlyOnce = (HashSet<string>)AccessTools.Field(typeof(StoreClientListSupplier), "HYPERTECH_SMUGGLER_ONE_PER_VISIT").GetValue(null);
        var originalOnce = new HashSet<string>(onlyOnce);
        var compilerObject = AccessTools.Field(action.DeclaringType, "<>9").GetValue(null);
        var scene = new Harmony("test.medicine.smuggler-stock");
        var shopField = AccessTools.Field(typeof(EmporiumEntry), "<Instance>k__BackingField");
        var oldShop = shopField.GetValue(null);
        var oldManager = player.storeClientManager;
        var oldClient = player.currentClientInstance;
        var oldPermits = player.ActivePermits;
        var oldData = player.modData;
        player.modData = new Dictionary<string, string>(oldData);
        var shop = StandIn<EmporiumEntry>();
        shopField.SetValue(null, shop);
        GameGridInventory Grid(string property)
        {
            var grid = StandIn<GameGridInventory>();
            AccessTools.Field(typeof(GameGridInventory), "items").SetValue(grid, new List<GameItem>());
            AccessTools.Field(typeof(GameGridInventory), "<inventoryShape>k__BackingField").SetValue(grid,
                new GridShapeBuilder().SetDataFill(8, 6, 0).SetDataOutside(1).Build());
            if (property != null) AccessTools.Field(typeof(EmporiumEntry), "<" + property + ">k__BackingField").SetValue(shop, grid);
            return grid;
        }
        var pack = Grid("invElement");
        var counter = Grid("frontInvinvElement");
        var sold = Grid("soldElement");
        shop.hirelingInv = Grid(null);
        var smuggler = new StoreClient { identifier = SmugglerId };
        void BindVisit(Dictionary<string, int> visits)
        {
            player.storeClientManager = StandIn<StoreClientManager>();
            player.storeClientManager.permanentClientTracker = visits;
            var instance = StandIn<StoreClientInstance>();
            AccessTools.Field(typeof(StoreClientInstance), "storeClient").SetValue(instance, smuggler);
            player.currentClientInstance = instance;
        }
        BindVisit(new Dictionary<string, int>());
        void NextVisit() => player.storeClientManager.TrackClientVisit(smuggler);
        // The native draft grew from five to six slots in 1.0.1. Preserve its loop bound.
        int nativeDraws = PatchProcessor.GetOriginalInstructions(action).Any(i => i.LoadsConstant(6)) ? 6 : 5;
        GameItem[] Run(int initial = int.MaxValue, int later = int.MaxValue, int? expectedOffers = null)
        {
            supplyFirstIndex = initial;
            supplyLaterIndex = later;
            supplyDraws = 0;
            supplyOffers.Clear();
            action.Invoke(compilerObject, null);
            if (supplyDraws != nativeDraws || supplyOffers.Count != (expectedOffers ?? nativeDraws) ||
                supplyOffers.Select(i => i.identifier).Where(onlyOnce.Contains).GroupBy(id => id).Any(g => g.Count() > 1))
                throw new Exception($"Supplier drew {supplyDraws}/{nativeDraws}, handed off {supplyOffers.Count}/{expectedOffers ?? nativeDraws}. Check visit limits.");
            return supplyOffers.ToArray();
        }
        int Chips(GameItem[] items) => items.Where(i => i.identifier == SupplyChipId).Sum(i => i.unitCount);
        void Before(MethodBase target, string prefix) =>
            scene.Patch(target, prefix: new HarmonyMethod(typeof(WaterQualityChecks), prefix));
        var gridItems = AccessTools.Field(typeof(GameGridInventory), "items");
        void CheckGrid(GameGridInventory grid, GameItem item, int expect, string reason)
        {
            var items = (List<GameItem>)gridItems.GetValue(grid);
            items.Add(item);
            item.parentInventory = grid;
            NextVisit();
            try { Check(Chips(Run()) == expect, reason); }
            finally { items.Remove(item); item.parentInventory = null; }
        }
        try
        {
            Before(AccessTools.Method(typeof(RNG), "GetRandomInt", new[] { typeof(int), typeof(int) }), nameof(ChooseSupplyIndex));
            Before(typeof(ItemDirectory).GetMethods().Single(m => m.Name == "CreateEmptyItem" && !m.IsGenericMethod), nameof(AllocateSupplyItem));
            Before(typeof(DirectoryMaster).GetMethods().Single(m => m.Name == "Create" && m.GetGenericArguments().Length == 1)
                .MakeGenericMethod(typeof(GameItem)), nameof(MakeSupplyStock));
            Before(AccessTools.Method(typeof(PlayerStore), "TryAddDirectSellingItemToTable",
                new[] { typeof(GameItem), typeof(bool), typeof(bool), typeof(bool), typeof(int) }), nameof(CaptureSupplyOffer));
            supplyChipFactory = (Func<GameItem>)Delegate.CreateDelegate(typeof(Func<GameItem>),
                AccessTools.Method(mod.GetType(ModId + ".CertificationSupplies"), "CreateChip"));
            player.ActivePermits = new List<(string, int)>();

            var on = Enumerable.Range(0, snapshot.Length + 1).Select(i => { NextVisit(); return Run(i)[0].identifier; }).ToArray();
            Check(on.SequenceEqual(snapshot.Concat(new[] { SupplyChipId })), "Every original first-draw slot keeps its weight and index, plus one chip slot");
            NextVisit();
            Check(Chips(Run()) == 1 && Chips(Run()) == 0, "Forced last-slot draws supply one physical chip; re-entering the same visit supplies zero");
            var saved = new Dictionary<string, string>(player.modData);
            var savedVisits = new Dictionary<string, int>(player.storeClientManager.permanentClientTracker);
            player.modData = new Dictionary<string, string>();
            BindVisit(new Dictionary<string, int>(savedVisits));
            Check(Chips(Run()) == 1, "A different save with the same visit number still receives its own chip");
            player.modData = new Dictionary<string, string>(saved);
            BindVisit(new Dictionary<string, int>(savedVisits));
            Check(Chips(Run()) == 0, "Rebuilding the visitor and reloading the receipt for the original save preserves its limit");
            NextVisit();
            Check(Chips(Run(0, 0)) == 0 && Chips(Run()) == 0, "A natural miss stays a miss when the same dialogue is repeated");
            NextVisit();
            Check(Chips(Run()) == 1, "The next smuggler can stock a chip again");
            NextVisit();
            var shape = AccessTools.Field(typeof(GameGridInventory), "<inventoryShape>k__BackingField");
            var openCounter = counter.inventoryShape;
            shape.SetValue(counter, new GridShapeBuilder().SetDataFill(1, 1, 1).Build());
            try { Run(expectedOffers: 0); }
            finally { shape.SetValue(counter, openCounter); }
            Check(Chips(Run()) == 0, "Freeing a full counter does not reroll a chip for the same visit");

            var chip = supplyChipFactory();
            GeneralHelper.SetItemOwned(chip);
            CheckGrid(pack, chip, 0, "A loose player-owned chip blocks smuggler stock");
            Check(Chips(Run()) == 0, "Moving a previously owned chip out of all inventories does not reroll the same visit");
            chip.EnableTag("DISPLAY_ONLY_TAG", false);
            CheckGrid(counter, chip, 1, "A display-only chip on the counter does not block a real unit");
            chip.DisableTag("DISPLAY_ONLY_TAG", false);
            CheckGrid(shop.hirelingInv, chip, 0, "A player-owned chip carried by the hireling blocks stock");
            CheckGrid(sold, chip, 1, "A chip in sold history does not represent player inventory");
            CheckGrid(Grid("trashcanInvElement"), chip, 0, "A recoverable chip in the trashcan inventory blocks stock");
            var cassette = StandIn<GameSlotInventory>();
            AccessTools.Field(typeof(EmporiumEntry), "<cassettePlayerElement>k__BackingField").SetValue(shop, cassette);
            var slotItem = AccessTools.Field(typeof(GameSlotInventory), "currentItem");
            slotItem.SetValue(cassette, chip);
            chip.parentInventory = cassette;
            NextVisit();
            Check(Chips(Run()) == 0, "An owned chip in a modded cassette slot blocks stock");
            slotItem.SetValue(cassette, null);
            chip.parentInventory = null;
            foreach (string id in new[] { "supply_test_bag", "PE_pharma_certifier" })
            {
                var outer = NewItem(id);
                GeneralHelper.SetItemOwned(outer);
                GameInventory inside = id == "supply_test_bag" ? (GameInventory)Grid(null) : StandIn<GameSlotInventory>();
                if (inside is GameGridInventory) ((List<GameItem>)gridItems.GetValue(inside)).Add(chip);
                else slotItem.SetValue(inside, chip);
                var window = StandIn<PixelWindow>();
                AccessTools.Field(typeof(PixelWindow), "<childElement>k__BackingField").SetValue(window, inside);
                AccessTools.Field(typeof(PixelWindow), "<parentItems>k__BackingField").SetValue(window, new List<GameItem> { outer });
                AccessTools.Field(typeof(GameItem), "<contentWindow>k__BackingField").SetValue(outer, window);
                inside.AddParent(window);
                chip.parentInventory = inside;
                CheckGrid(pack, outer, 0, "Owned chip in " + id + " blocks smuggler stock");
                GeneralHelper.SetItemOwned(outer, false);
                CheckGrid(pack, outer, 1, "A seller-owned " + id + " is excluded even if its chip has an ownership tag");
                chip.parentInventory = null;
            }
            GeneralHelper.SetItemOwned(chip, false);
            CheckGrid(counter, chip, 0, "An unpurchased chip already on the front counter prevents a duplicate offer");
            CheckGrid(pack, chip, 1, "A seller-owned chip outside the active counter does not count as a player holding");

            NextVisit();
            var foreignPool = new[] { "a", SupplyChipId, "b", "a", SupplyChipId, "c" };
            var before = foreignPool.ToArray();
            var normalized = (string[])AccessTools.Method(type, "Stock").Invoke(null, new object[] { foreignPool });
            Check(normalized.Count(id => id == SupplyChipId) == 1 &&
                normalized.Where(id => id != SupplyChipId).SequenceEqual(new[] { "a", "b", "a", "c" }) && foreignPool.SequenceEqual(before),
                "Foreign duplicate chips collapse to one slot while other weights, order and the supplied array survive");
            var repeated = (string[])AccessTools.Method(type, "Stock").Invoke(null, new object[] { foreignPool });
            Check(repeated.SequenceEqual(new[] { "a", "b", "a", "c" }),
                "A repeated draft removes every externally supplied chip entry and keeps all other weights");
            Check(originalPool.SequenceEqual(snapshot) && onlyOnce.SetEquals(originalOnce), "Shared host stock and one-per-visit set survive every visit");

            owner.Unpatch(action, HarmonyPatchType.Transpiler, Owner);
            try
            {
                var off = Enumerable.Range(0, snapshot.Length).Select(i => Run(i)[0].identifier).ToArray();
                Check(off.SequenceEqual(snapshot) && Chips(Run()) == 0,
                    "Removing the smuggler patch restores the exact vanilla pool and draw count");
            }
            finally { owner.Patch(action, transpiler: new HarmonyMethod(type, "Transpiler")); }
        }
        finally
        {
            scene.UnpatchAll(scene.Id);
            shopField.SetValue(null, oldShop);
            player.storeClientManager = oldManager;
            player.currentClientInstance = oldClient;
            player.ActivePermits = oldPermits;
            player.modData = oldData;
            supplyChipFactory = null;
        }
    }

    private static void AuditChemist(Assembly mod, Harmony owner)
    {
        var target = AccessTools.Method(typeof(StoreClientListSpec), "CreateRetiredChemist");
        StoreClient Spawn() => (StoreClient)target.Invoke(null, null);
        var withFactory = Spawn();
        Check(withFactory.clientIntent == StoreClient.ClientIntent.SELLNBUY, "Retired chemist factory grants buying immediately on a direct call");
        var type = mod.GetType(ModId + ".RetiredChemistExpansion", true);
        owner.Unpatch(target, HarmonyPatchType.Postfix, Owner);
        try
        {
            var without = Spawn();
            var originalAction = without.mainDialogue.endAction;
            Check(without.clientIntent != StoreClient.ClientIntent.SELLNBUY && originalAction != null,
                "Without the factory postfix, a direct caller receives vanilla intent and the native stock callback");
            int earlier = 0;
            without.mainDialogue.endAction += () => earlier++;
            var manager = StandIn<StoreClientManager>();
            manager.clientStack = new List<StoreClient> { without };
            var configure = AccessTools.Method(mod.GetType(ModId + ".Progress"), "ConfigureClient");
            void Candidate(StoreClientManager sender)
            {
                foreach (var client in sender.clientStack) configure.Invoke(null, new object[] { client });
            }
            var nativeHook = AccessTools.Method(typeof(ModHook), "FireOnGenerateCustomerNormal");
            ModHook.OnGenerateCustomerNormal += Candidate;
            try
            {
                nativeHook.Invoke(null, new object[] { manager });
                var initial = without.mainDialogue.endAction;
                nativeHook.Invoke(null, new object[] { manager });
                Check(without.clientIntent == StoreClient.ClientIntent.SELLNBUY && without.mainDialogue.endAction == initial,
                    "The native event can bind a queued chemist once across two calls");
                var late = Spawn();
                manager.clientStack.Add(late);
                Check(late.clientIntent != StoreClient.ClientIntent.SELLNBUY && earlier == 0,
                    "A chemist added after the candidate event stays unconfigured, and binding never fires stock early");
            }
            finally { ModHook.OnGenerateCustomerNormal -= Candidate; }
        }
        finally { owner.Patch(target, postfix: new HarmonyMethod(type, "Postfix")); }
    }

    private static void AuditNetworkFields(Assembly mod, Harmony owner, PlayerStore player)
    {
        var type = mod.GetType(ModId + ".ChannelPresentation", true);
        var apply = AccessTools.Method(type, "Apply");
        var restore = AccessTools.Method(type, "RestoreNativeRuntime");
        var build = AccessTools.Method(typeof(NetworkUpgrade), "InitUpgradeDict");
        NetworkUpgrade Definition() => ((Dictionary<string, NetworkUpgrade>)build.Invoke(null, null))["RETIRED_CHEMIST"];
        var patched = Definition();
        Check(patched.subtitle == ModId + ".Chemist", "A fresh definition uses the patched chemist group");
        owner.Unpatch(build, HarmonyPatchType.Postfix, Owner);
        try
        {
            var vanilla = Definition();
            Check(vanilla.subtitle != patched.subtitle, "Removing the definition patch restores the native group on a fresh definitions dictionary");
            Console.WriteLine("AUDIT SUPPLY fresh upgrade definitions | original group=" + vanilla.subtitle + " | patched=" + patched.subtitle);
        }
        finally { owner.Patch(build, postfix: new HarmonyMethod(mod.GetType(ModId + ".ChemistChannelDefinitions"), "Postfix")); }
        var native = StandIn<NetworkUpgrade>();
        native.id = "RETIRED_CHEMIST";
        native.subtitle = "pre-existing group";
        native.tab = "pre-existing tab";
        native.iconKey = "pre-existing icon";
        native.recommended = true;
        Func<string> previousTitle = () => "previous title", nextTitle = () => "later title";
        Func<string> previousSubtitle = () => "previous subtitle";
        native.titleProvider = previousTitle;
        native.subtitleProvider = previousSubtitle;
        player.networkUpgrade.Add(native.id, native);
        apply.Invoke(null, new object[] { native });
        var applied = native.subtitle;
        Check(applied == ModId + ".Chemist", "Tier I receives the MOD display group");
        var second = StandIn<NetworkUpgrade>();
        second.id = native.id;
        second.tab = "second tab";
        second.iconKey = "second icon";
        second.subtitle = "second group";
        apply.Invoke(null, new object[] { second });
        second.subtitle = "later group";
        second.tab = "later tab";
        second.recommended = true;
        second.subtitleProvider = nextTitle;
        native.titleProvider = nextTitle;
        native.iconKey = "later icon";
        var installedSubtitle = native.subtitleProvider;
        apply.Invoke(null, new object[] { native });
        Check(ReferenceEquals(native.subtitleProvider, installedSubtitle) && ReferenceEquals(native.titleProvider, nextTitle) &&
            native.iconKey == "later icon", "Repeated refresh leaves the same delegate instance and later external writes intact");
        restore.Invoke(null, null);
        Console.WriteLine("AUDIT SUPPLY tier I restore | prior group=" + native.subtitle + " | later title retained=" +
            (native.titleProvider == nextTitle) + " | later icon retained=" + (native.iconKey == "later icon") +
            " | recommended restored=" + native.recommended);
        Check(native.subtitle == "pre-existing group" && native.tab == "pre-existing tab" && native.recommended &&
            ReferenceEquals(native.subtitleProvider, previousSubtitle) && ReferenceEquals(native.titleProvider, nextTitle) &&
            native.iconKey == "later icon", "Per-field rollback restores earlier values and keeps later title and icon updates");
        Check(second.iconKey == "second icon" && second.subtitle == "later group" && second.titleProvider == null &&
            second.tab == "later tab" && second.recommended && ReferenceEquals(second.subtitleProvider, nextTitle),
            "A second live definition object with the same ID has its own prior values and later group");
        // ES3 serializes subtitle; an older save may already contain our group without its prior value.
        var oldSaveRow = StandIn<NetworkUpgrade>();
        oldSaveRow.id = native.id;
        oldSaveRow.subtitle = applied;
        apply.Invoke(null, new object[] { oldSaveRow });
        restore.Invoke(null, null);
        Check(oldSaveRow.subtitle == applied && oldSaveRow.titleProvider == null,
            "An older saved group with no original value is preserved, while transient providers are released");
        native.subtitle = "third-party later group";
        native.titleProvider = nextTitle;
        restore.Invoke(null, null);
        Check(native.subtitle == "third-party later group" && native.titleProvider == nextTitle,
            "A third-party replacement of the subtitle suppresses the current whole-upgrade restoration");
        player.networkUpgrade.Clear();
    }

    private static void AuditRecipeConflicts(Assembly mod)
    {
        var registry = mod.GetType(ModId + ".ChemistryRegistry", true);
        var synchronize = AccessTools.Method(registry, "EnsureChemistrySynced");
        var recipes = ChemFinisherRecipe.chemFinisherRecipes;
        const string liquidId = "pe_salve";
        var oldLiquid = Liquid.LiquidDict[liquidId];
        int liquidIndex = Liquid.Liquids.IndexOf(oldLiquid);
        var ownRecipe = recipes.Single(r => r.identifier == "salve");
        int recipeIndex = recipes.IndexOf(ownRecipe);
        var foreignRow = new ChemFinisherRecipe { identifier = "salve", activeIngredientId = "foreign-part", requiredVolume = 17, displayName = "foreign recipe" };
        var foreignLiquid = new Liquid { identifier = liquidId, currentPart = "FOREIGN_PART_KEY", displayName = "foreign liquid" };
        var replacement = new Liquid { identifier = liquidId, displayName = "dictionary-only replacement" };
        var owned = (List<ChemFinisherRecipe>)AccessTools.Field(registry, "ownedRecipes").GetValue(null);
        var ownership = owned.ToArray();
        try
        {
            recipes[recipeIndex] = foreignRow;
            Liquid.Liquids[liquidIndex] = foreignLiquid;
            Liquid.LiquidDict[liquidId] = foreignLiquid;
            synchronize.Invoke(null, null);
            Check(recipes.Count(r => r.identifier == "salve") == 1 && ReferenceEquals(ChemFinisherRecipe.GetRecipeById("salve"), foreignRow) &&
                foreignRow.requiredVolume == 17 && foreignRow.activeIngredientId == "foreign-part",
                "An incompatible same-ID finisher recipe remains the effective live recipe");
            Console.WriteLine("AUDIT SUPPLY same-ID liquid | original label retained=" + (foreignLiquid.displayName == "foreign liquid") +
                " | foreign save key=" + foreignLiquid.currentPart);
            Liquid.LiquidDict[liquidId] = replacement;
            synchronize.Invoke(null, null);
            Console.WriteLine("AUDIT SUPPLY divergent shared registries | dictionary-only later replacement retained=" +
                ReferenceEquals(Liquid.LiquidDict[liquidId], replacement) + " | list entry selected=" + ReferenceEquals(Liquid.LiquidDict[liquidId], foreignLiquid));
        }
        finally
        {
            recipes[recipeIndex] = ownRecipe;
            Liquid.Liquids[liquidIndex] = oldLiquid;
            Liquid.LiquidDict[liquidId] = oldLiquid;
            owned.Clear();
            owned.AddRange(ownership);
        }
    }

    private static List<string> SupplyTooltipText(RichTextBuilder builder)
    {
        var slices = (System.Collections.IEnumerable)AccessTools.Field(typeof(RichTextBuilder), "slices").GetValue(builder);
        return slices.Cast<object>().Select(s => (string)AccessTools.Field(s.GetType(), "text").GetValue(s))
            .Where(s => !string.IsNullOrEmpty(s)).ToList();
    }

    private static void AuditTooltips(Assembly mod, Harmony owner)
    {
        var target = AccessTools.Method(typeof(GameItemElement), "GetTooltipBasic");
        var patchType = mod.GetType(ModId + ".MedicineTooltipHeader");
        var print = (Action<RichTextBuilder, GameItem>)Delegate.CreateDelegate(typeof(Action<RichTextBuilder, GameItem>),
            AccessTools.Method(mod.GetType(ModId + ".MedicineTooltip"), "Tooltip"));
        var item = NewItem("pink_injector");
        item.name = "Audit dose";
        GeneralHelper.SetItemOwned(item);
        AccessTools.Method(mod.GetType(ModId + ".BrandCertification"), "MarkOutput").Invoke(null, new object[] { item });
        var probeRows = new RichTextBuilder(200);
        print(probeRows, item);
        string status = SupplyTooltipText(probeRows).First();
        List<string> Render() => SupplyTooltipText((RichTextBuilder)target.Invoke(item, null));
        var prior = OverlayHandler.current;
        OverlayHandler.current = StandIn<OverlayHandler>();
        const string neighbor = "Other tooltip extension";
        void Foreign(RichTextBuilder b, GameItem i) { if (i == item) b.AddLine(neighbor); }
        ModHook.OnCreateTooltipEarly += Foreign;
        try
        {
            var baseline = Render();
            Check(baseline.IndexOf(status) == baseline.IndexOf(item.name) + 1 && baseline.IndexOf(neighbor) > baseline.IndexOf(status),
                "Certification follows the native title and precedes a third-party Early tooltip line");
            owner.Unpatch(target, HarmonyPatchType.Transpiler, Owner);
            try
            {
                Check(!Render().Contains(status), "The shipped Late handler alone does not emit the certification block");
                ModHook.OnCreateTooltipEarly += print;
                try
                {
                    var alternate = Render();
                    Check(alternate.Count(r => r == status) == 1 && alternate.IndexOf(neighbor) < alternate.IndexOf(status),
                        "A native Early candidate emits one certification block after the earlier third-party subscriber");
                    Console.WriteLine("AUDIT SUPPLY tooltip status slice (zero-based): header=" + baseline.IndexOf(status) +
                        " Early=" + alternate.IndexOf(status) + " third-party=" + alternate.IndexOf(neighbor));
                }
                finally { ModHook.OnCreateTooltipEarly -= print; }
            }
            finally { owner.Patch(target, transpiler: new HarmonyMethod(patchType, "Transpiler")); }
        }
        finally
        {
            ModHook.OnCreateTooltipEarly -= Foreign;
            OverlayHandler.current = prior;
        }
        var bonus = AccessTools.Method(typeof(MachineryHelper), "AddTooltipModuleBonus");
        const string key = ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT;
        List<string> ModuleRows(string id, int performance = 25, int efficiency = 0, int width = 200)
        {
            var machine = NewItem(id);
            machine.ModifyTag(ModuleHelper.IS_RECEIVING_BONUS_FROM_MODULE_BOOL, t => t.Enable().SetBool(true), false);
            machine.ModifyTag(key, t => t.Enable().SetInt(performance), false);
            machine.ModifyTag(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT, t => t.Enable().SetInt(efficiency), false);
            var builder = new RichTextBuilder(width);
            bonus.Invoke(null, new object[] { builder, machine, null, null, null });
            return SupplyTooltipText(builder);
        }
        var effect = (string)AccessTools.Method(mod.GetType(ModId + ".Centrifuge"), "ModuleEffect").Invoke(null, new object[] { key, 25 });
        var with = ModuleRows("PE_centrifuge");
        var sentinel = ModuleRows("foreign_machine");
        var certifier = ModuleRows("PE_pharma_certifier", 480, 64, 120);
        string progress = ModHelper.GetLocalized(ModId, "certifier_mod_perf", "+480");
        string costs = ModHelper.GetLocalized(ModId, "certifier_mod_eff", 5, "−60", "−60");
        Check(certifier.Contains(progress) && certifier.Contains(costs) && progress.Contains("+480") &&
            costs.Split(new[] { ExpectedPercent("−60") }, StringSplitOptions.None).Length == 3 && costs.IndexOfAny(new[] { '·', '→', '\n' }) < 0,
            Locale + " narrow certifier tooltip receives both localized effects with all costs in one wrappable sentence");
        owner.Unpatch(bonus, HarmonyPatchType.Prefix, Owner);
        try
        {
            Check(with.Contains(effect) && !ModuleRows("PE_centrifuge").Contains(effect) && ModuleRows("foreign_machine").SequenceEqual(sentinel),
                "Ablating module tooltip removes the centrifuge's calculated effect and leaves foreign machine output intact");
        }
        finally { owner.Patch(bonus, prefix: new HarmonyMethod(mod.GetType(ModId + ".MachineBonusTooltip"), "Prefix")); }
    }

    private static string[] supplyVisibleOptions;
    private static int supplySelected;
    private static bool RecordSupplyOptions(IList<string> __0, CustomUIElement __instance, ref CustomUIElement __result)
    {
        supplyVisibleOptions = __0.ToArray();
        __result = __instance;
        return false;
    }

    private static bool RecordSupplyChoice(int __0, bool __1, CustomUIElement __instance, ref CustomUIElement __result)
    {
        if (__1) throw new Exception("Config drawing must not apply settings");
        supplySelected = __0;
        __result = __instance;
        return false;
    }

    private static void AuditConfigChoices(Assembly mod, Harmony scene)
    {
        var motion = mod.GetType(ModId + ".MachineMotion");
        var values = (string[])AccessTools.Field(motion, "ModeChoices").GetValue(null);
        var settingField = AccessTools.Field(motion, "setting");
        var previous = settingField.GetValue(null);
        var setting = StandIn<ConfigEntry<string>>();
        settingField.SetValue(null, setting);
        AccessTools.Field(typeof(ConfigEntry), "<Key>k__BackingField").SetValue(setting, "choice");
        AccessTools.Field(typeof(ConfigEntry), "<Section>k__BackingField").SetValue(setting, "group");
        var nativeValue = AccessTools.Field(typeof(ConfigEntry<string>), "value");
        var window = StandIn<CustomUIWindow>();
        AccessTools.Field(typeof(CustomUIWindow), "elements").SetValue(window, new Dictionary<string, CustomUIElement> {
            { "section_group", StandIn<CustomUIElement>() }, { "choice", StandIn<CustomUIElement>() }
        });
        var post = AccessTools.Method(mod.GetType(ModId + ".MachineMotionConfigWindow"), "Postfix");
        scene.Patch(AccessTools.Method(typeof(CustomUIElement), "SetOptions"),
            prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(RecordSupplyOptions)));
        scene.Patch(AccessTools.Method(typeof(CustomUIElement), "SetIndex"),
            prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(RecordSupplyChoice)));
        try
        {
            supplyVisibleOptions = null;
            window.id = "mod_config:foreign";
            post.Invoke(null, new object[] { window });
            Check(supplyVisibleOptions == null, "Foreign configuration windows receive no choice edits");
            window.id = "mod_config:" + ModId;
            for (int i = 0; i < values.Length; i++)
            {
                nativeValue.SetValue(setting, values[i]);
                supplySelected = -1;
                post.Invoke(null, new object[] { window });
                if (supplyVisibleOptions.Length != 4 || supplySelected != i % 4 || setting.Value != values[i])
                    throw new Exception("Config choice/alias was mapped or persisted incorrectly: " + values[i]);
            }
            Console.WriteLine("AUDIT SUPPLY option values=" + values.Length + " rendered=" + string.Join(" | ", supplyVisibleOptions));
            Check(values.Length == 12 && supplyVisibleOptions.Distinct().Count() == 4,
                "Four stable choices and eight legacy aliases map to four localized options without rewriting the stored value");
        }
        finally { settingField.SetValue(null, previous); }
    }

    private static UnityEngine.GameObject supplyWatchedFrame;
    private static int supplyFrameDisposals;

    private static void ObserveSupplyFrame(UnityEngine.Object __0)
    {
        if (ReferenceEquals(__0, supplyWatchedFrame)) supplyFrameDisposals++;
    }

    private static void AuditDestroyedViews(Assembly mod, Harmony owner, Harmony scene)
    {
        var motion = mod.GetType(ModId + ".MachineMotion");
        var highlights = mod.GetType(ModId + ".IsotopeHighlights");
        var views = (System.Collections.IDictionary)AccessTools.Field(motion, "views").GetValue(null);
        var frames = (Dictionary<object, UnityEngine.GameObject>)AccessTools.Field(highlights, "frames").GetValue(null);
        var track = AccessTools.Method(motion, "Track");
        var remove = AccessTools.Method(highlights, "Remove");
        var target = AccessTools.Method(typeof(GameItemElement), "Destroy");
        scene.Patch(AccessTools.Method(typeof(UnityEngine.Object), "Destroy", new[] { typeof(UnityEngine.Object) }),
            prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(ObserveSupplyFrame)));
        GameItemElement SetUpView()
        {
            var machine = NewItem("PE_centrifuge");
            var handler = StandIn<TreeNodeRender>();
            AccessTools.Field(typeof(GameItemElement), "<handler>k__BackingField").SetValue(machine, handler);
            track.Invoke(null, new object[] { machine });
            supplyWatchedFrame = StandIn<UnityEngine.GameObject>();
            frames.Add(machine, supplyWatchedFrame);
            supplyFrameDisposals = 0;
            Check(views.Contains(machine) && frames.ContainsKey(machine), "Destruction fixture tracks one animated view and its test highlight frame");
            return machine;
        }
        var with = SetUpView();
        GameItem baseReference = with;
        baseReference.Destroy();
        baseReference.Destroy();
        Check(with.IsDestroyed() && !frames.ContainsKey(with) && !views.Contains(with) && supplyFrameDisposals == 1,
            "Virtual GameItem.Destroy cleans both MOD registries immediately; repeated destruction requests frame disposal once");
        owner.Unpatch(target, HarmonyPatchType.Postfix, Owner);
        try
        {
            var without = SetUpView();
            GameItem otherReference = without;
            otherReference.Destroy();
            Check(without.IsDestroyed() && frames.ContainsKey(without) && views.Contains(without) && supplyFrameDisposals == 0,
                "With the Destroy postfix removed, native destruction succeeds but both view references remain");
            AccessTools.Method(motion, "Tick").Invoke(null, null);
            AccessTools.Method(highlights, "Tick").Invoke(null, null);
            Check(!views.Contains(without) && frames.ContainsKey(without),
                "An explicit animation tick prunes a destroyed machine; an unfocused highlight tick leaves the test frame");
            remove.Invoke(null, new object[] { without });
            Check(!frames.ContainsKey(without) && supplyFrameDisposals == 1,
                "Explicit highlight removal drops the test frame and requests native disposal once");
        }
        finally
        {
            supplyWatchedFrame = null;
            owner.Patch(target, postfix: new HarmonyMethod(mod.GetType(ModId + ".InventoryViewDestroyed"), "Postfix"));
        }
    }

    private static void AuditDisplayLabels(Harmony owner, Assembly mod)
    {
        var target = AccessTools.Method(typeof(TypeHelper), "GetTypeDisplayName");
        string Label(string id) => (string)target.Invoke(null, new object[] { id });
        var applied = Label("CHEMICAL");
        var other = Label("TEST_FOREIGN_CATEGORY");
        owner.Unpatch(target, HarmonyPatchType.Prefix, Owner);
        try
        {
            var original = Label("CHEMICAL");
            Check(applied != original && other == Label("TEST_FOREIGN_CATEGORY"),
                "Ablating the global type-label prefix changes CHEMICAL and preserves the unrelated test category");
            Console.WriteLine("AUDIT SUPPLY CHEMICAL category | original=" + original + " | with MOD=" + applied);
        }
        finally { owner.Patch(target, prefix: new HarmonyMethod(mod.GetType(ModId + ".ChemicalTypeLabel"), "Prefix")); }
    }
}
