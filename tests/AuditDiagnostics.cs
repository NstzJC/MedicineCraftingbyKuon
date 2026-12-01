using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

public static partial class WaterQualityChecks
{
    private static readonly Dictionary<MethodBase, int> observedCalls = new Dictionary<MethodBase, int>();
    private static MethodBase withheld;
    private static MethodBase withheldFallback;
    private static readonly List<string> guardWarnings = new List<string>();

    private static void CountEntry(MethodBase __originalMethod)
    {
        if (observedCalls.ContainsKey(__originalMethod)) observedCalls[__originalMethod]++;
    }

    private static int AuditCoverage(Harmony owner, Assembly mod, Dictionary<string,string> text, Harmony headless, Action tick)
    {
        var observer = new Harmony("audit.rev13.entry-counts");
        var targets = owner.GetPatchedMethods().OrderBy(m => m.FullDescription()).ToArray();
        void Measure(string workload, Action operation)
        {
            foreach (var m in targets) observedCalls[m] = 0;
            operation();
            foreach (var m in targets)
                Console.WriteLine(string.Join("\t", "COUNT", Locale, workload, m.FullDescription(), observedCalls[m]));
        }
        try
        {
            var counter = new HarmonyMethod(typeof(WaterQualityChecks), nameof(CountEntry)) { priority = Priority.First };
            foreach (var m in targets) observer.Patch(m, prefix: counter);
            Measure("labels-buyer-tooltip", () => CheckAfterLoad(mod, text));
            Measure("guide-readout", () => CheckGuideAndReadout(mod, text));
            Measure("tray", () => CheckTrayExpansion(mod, headless));
            Measure("five-finisher-actions", CheckProductionAtTierZero);
            Measure("supplier-visits", () => CheckStockEvents(mod, tick));
            Measure("machine-motion", () => CheckMotionWakeup(mod, tick));
            Measure("third-party-contraband", () => {
                var dose = NewItem("black_injector");
                dose.name = "audit";
                var restore = AccessTools.Method(mod.GetType(ModId + ".BrandCertification"), "Restore");
                restore.Invoke(null, new object[] { dose });
                ContrabandHelper.InitContrabandItem(dose, 3);
                dose.EnableTag("AUDIT_FOREIGN_PROHIBITION");
                bool before = ContrabandHelper.IsContraband(dose);
                restore.Invoke(null, new object[] { dose });
                bool after = ContrabandHelper.IsContraband(dose);
                Console.WriteLine("FOREIGN_RESTRICTION\tbefore=" + before + "\tafter=" + after + "\tforeign-marker=" + dose.IsTag("AUDIT_FOREIGN_PROHIBITION"));
                using (var sha = System.Security.Cryptography.SHA256.Create())
                using (var dll = System.IO.File.OpenRead(mod.Location))
                {
                    bool baseline = BitConverter.ToString(sha.ComputeHash(dll)).Replace("-", "") ==
                        "FA4377CABD49F9F0E4DC1E1ED91CC5BDD21D686767A0330B5FB8C5EFDAF977A6";
                    Check(before && dose.IsTag("AUDIT_FOREIGN_PROHIBITION") && after == !baseline,
                        baseline ? "Historical package loses independent contraband during certified-dose reprojection" :
                            "Candidate preserves independent contraband during certified-dose reprojection");
                }
            });
        }
        finally { observer.UnpatchAll(observer.Id); observedCalls.Clear(); }
        return 0;
    }

    private static void RefuseRegistration(MethodBase __0)
    {
        if (__0 == withheld || __0 == withheldFallback) throw new MissingMethodException("Audit withheld " + __0.FullDescription());
    }

    private static void RecordGuardWarning(string __0)
    {
        guardWarnings.Add(__0);
        Console.WriteLine("GUARD " + __0.Split('\n')[0]);
    }

    private static int AuditFaults(string language, Harmony owner, Assembly mod, IMod entry, Action loadAssets)
    {
        Ready = true;
        SelectLanguage(language);
        var add = mod.GetType(ModId + ".StorePatches+PatchBatch").GetMethods(AccessTools.all)
            .Single(m => m.Name == "Add" && m.GetParameters()[0].ParameterType == typeof(MethodBase));
        var injection = new Harmony("audit.rev13.missing-registration");
        Action enter = () => {
            loadAssets();
            AccessTools.Method(typeof(ModHook), "FireOnDifficultyApplied").Invoke(null, new object[] { "normal" });
            ((Action)AccessTools.Field(typeof(ModHook), "OnGameLoadedLate").GetValue(null))();
        };
        enter();
        var baseline = owner.GetPatchedMethods().OrderBy(m => m.FullDescription()).ToArray();
        Check(baseline.Any(m => m.Name == "MayStack") && baseline.Any(m => m.Name == "IntroduceImpurity") &&
            !baseline.Any(m => m.DeclaringType == typeof(SlotMarker)), "Fault suite starts with healthy primary guards");
        var orphan = NewItem("salve");
        var clean = NewItem("salve");
        orphan.mayStackItemFunc = clean.mayStackItemFunc = (a,b) => true;
        Check(orphan.MayStack(clean), "Identical control doses can stack");
        orphan.ModifyTag("CURRENT_PART_FOREIGN_ORPHAN", t => t.Enable().SetInt(293));
        Check(!orphan.MayStack(clean) && !clean.MayStack(orphan) && orphan.GetTagReadonly("CURRENT_PART_FOREIGN_ORPHAN").GetInt() == 293,
            "Unregistered saved component protects both directions of stacking and retains its 293 uL");
        var modified = NewItem("salve");
        modified.mayStackItemFunc = clean.mayStackItemFunc;
        const string starch = "CURRENT_PART_STARCH";
        modified.ModifyTag(starch, t => t.Enable().SetInt(763));
        clean.ModifyTag(starch, t => t.Enable().SetInt(500));
        modified.modifiedState = modified.modifiedState.Clone();
        modified.modifiedState.dict[starch] = clean.state.dict[starch].Clone();
        Check(modified.GetTagReadonly(starch).GetInt() == clean.GetTagReadonly(starch).GetInt() &&
            !modified.MayStack(clean) && !clean.MayStack(modified), "Equal effective doses retain distinct saved 763 and 500 uL batches");
        try
        {
            injection.Patch(add, prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(RefuseRegistration)));
            injection.Patch(AccessTools.Method(entry.GetType(), "Warn"),
                prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(RecordGuardWarning)));
            // Configuration and network attributes install in the loader before IMod; this tests manual groups only.
            foreach (var name in new[] { "GetSplitItem", "MayStack", "get_willAcceptItem", "IsClientRefusingItem", "IsClientBuyingThisItem",
                "CanClientExposeThisFeature", "GetCurrentValueMod", "SetCounterfeit", "IntroduceImpurity", "CanOutput", "OnButtonClick", "GetTooltipBasic", "OnLiquidChanged" })
            {
                entry.OnDisable();
                owner.UnpatchAll(Owner);
                owner.PatchAll(mod);
                entry.OnEnable();
                withheld = baseline.Single(m => m.Name == name);
                enter();
                var missing = baseline.Except(owner.GetPatchedMethods()).ToArray();
                bool markingFailed = (bool)AccessTools.Property(mod.GetType(ModId + ".StorePatches"), "MarkingFailed").GetValue(null, null);
                bool patentAvailable = ChemFinisherRecipe.GetRecipeById("large_purple_injector") != null;
                var left = NewItem("salve");
                var right = NewItem("salve");
                left.unitValue = 43;
                right.unitValue = 44;
                left.mayStackItemFunc = right.mayStackItemFunc = (a, b) => true;
                bool canMix = left.MayStack(right);
                var pendingDose = NewItem("black_injector");
                pendingDose.uniqueId = 583;
                pendingDose.name = "audit";
                GeneralHelper.SetItemOwned(pendingDose);
                AccessTools.Method(mod.GetType(ModId + ".BrandCertification"), "MarkOutput").Invoke(null, new object[] { pendingDose });
                var upper = new StoreClient { clientFaction = "FACTION_UPPER_LEVEL", clientIntent = StoreClient.ClientIntent.BUY };
                upper.clientBuyingIdList.Add(pendingDose.identifier);
                bool acceptsPending = upper.IsClientBuyingThisItem(pendingDose, false);
                Console.WriteLine(string.Join("\t", "FAULT", language, name, string.Join(",", missing.Select(m => m.Name)),
                    "patent=" + patentAvailable, "mix=" + canMix, "markingFailed=" + markingFailed, "upperBuysPending=" + acceptsPending));
                foreach (var fallback in owner.GetPatchedMethods().Except(baseline).OrderBy(m => m.FullDescription()))
                    Console.WriteLine(string.Join("\t", "FALLBACK", language, name, fallback.FullDescription()));
                Check(missing.Contains(withheld) && canMix == (name == "MayStack") && !acceptsPending &&
                    markingFailed == (name == "IntroduceImpurity") && patentAvailable != markingFailed, "Business observations after missing " + name);
                if (name == "GetSplitItem" || name == "MayStack")
                {
                    Check(owner.GetPatchedMethods().Contains(AccessTools.Method(typeof(SlotMarker), "TryAcceptOnce")), "Installed slot fallback");
                    CheckFaultInventory(name, left, right);
                }
                if (name == "CanOutput" || name == "IntroduceImpurity")
                    CheckFaultFinisher(name);
                if (name == "get_willAcceptItem")
                    CheckFaultPayment(pendingDose, upper);
                if (name == "SetCounterfeit")
                    Check(missing.Length == 1 && owner.GetPatchedMethods().Any(m => m.DeclaringType == typeof(DirectoryMaster) && m.Name == "Item"),
                        "Unavailable counterfeit variant keeps the real item factory projection installed");
                withheld = null;
                enter();
                Check(new HashSet<MethodBase>(owner.GetPatchedMethods()).SetEquals(baseline) &&
                    !left.MayStack(right) && !upper.IsClientBuyingThisItem(pendingDose, false), "Reinstalled primary protections after recovery of " + name);
            }
            var permit = baseline.Single(m => m.Name == "CanOutput");
            owner.Unpatch(permit, HarmonyPatchType.All, owner.Id);
            withheld = permit;
            withheldFallback = AccessTools.Method(typeof(MachineChemFinisher), "CanOutput");
            guardWarnings.Clear();
            enter();
            Check(!owner.GetPatchedMethods().Contains(permit) && !owner.GetPatchedMethods().Contains(withheldFallback) &&
                guardWarnings.Any(s => s.Contains("saved finisher selections")), "Silent loss plus failed backup reports an unprotected saved selection");
            withheld = withheldFallback = null;
            enter();
            Check(new HashSet<MethodBase>(owner.GetPatchedMethods()).SetEquals(baseline), "Next lifecycle retry repairs an externally removed primary patch");
            CheckFaultFinisher("CanOutput");
        }
        finally { withheld = withheldFallback = null; guardWarnings.Clear(); injection.UnpatchAll(injection.Id); }
        return 0;
    }

    private static void CheckFaultInventory(string missing, GameItem left, GameItem right)
    {
        left.unitCount = 3;
        right.unitCount = 2;
        var slot = new SlotMarker { item = left, numTransfer = 2 };
        if (missing == "MayStack")
        {
            var fast = StandIn<GameGridScrollableInventory>();
            AccessTools.Field(typeof(GameGridScrollableInventory), "items").SetValue(fast, new List<GameItem> { right });
            Check(fast.FastStackUnchecked(left) == null, "Fast-stack fallback keeps incompatible physical batches apart");
            slot.targetItem = right;
        }
        else
        {
            slot.inventory = StandIn<GameGridInventory>();
            slot.itemGridShape = new GridShapeBuilder(1, 1).SetDataFill(1).Build();
        }
        Check(slot.TryAcceptOnce(1) == 0 && left.unitCount == 3 && right.unitCount == 2 &&
            ReferenceEquals(slot.item, left), "Rejected native slot operation leaves both counts intact when missing " + missing);
        var scene = new Harmony("audit.rev13.stack-rendering");
        var overlay = OverlayHandler.current;
        long priorValue = right.unitValue;
        try
        {
            scene.Patch(AccessTools.Method(typeof(OverlayHandler), "UpdateInventoryStateUI"),
                prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(SkipRendering)));
            OverlayHandler.current = StandIn<OverlayHandler>();
            right.unitValue = left.unitValue;
            slot.targetItem = right;
            Check(slot.TryAcceptOnce(1) == 1 && left.unitCount == 2 && right.unitCount == 3,
                "Compatible batches still transfer exactly one real unit when missing " + missing);
        }
        finally { right.unitValue = priorValue; OverlayHandler.current = overlay; scene.UnpatchAll(scene.Id); }
    }

    private static void CheckFaultFinisher(string missing)
    {
        var machine = NewItem("chem_finisher");
        string id = missing == "CanOutput" ? "phagimycin_pill" : "black_injector";
        var foreign = new ChemFinisherRecipe { identifier = id, activeIngredientId = "synaprest", requiredVolume = 4000, isRequireDry = true };
        var bottle = NewItem("fault_test_bottle");
        bottle.EnableTag("LIQUID_CONTAINER_TAG");
        bottle.ModifyTag("LIQUID_CONTAINER_CAPACITY", t => t.Enable().SetInt(50000));
        ChemicalHelper.SetChemContentUL(bottle, "synaprest", 4000);
        var slot = StandIn<GameSlotInventory>();
        AccessTools.Field(typeof(GameSlotInventory), "currentItem").SetValue(slot, bottle);
        machine.ModifyTag("SELECTED_CHEM_ID_TAG", t => t.Enable().SetString(id));
        var factory = AccessTools.Method(typeof(MachineChemFinisher), "ChemFinisher");
        var il = PatchProcessor.GetOriginalInstructions(factory);
        var setCallback = AccessTools.Method(typeof(MachineryButton), "SetCallback");
        var create = AccessTools.Method(typeof(DirectoryMaster), "Item", new[] { typeof(string), typeof(bool) });
        var action = il.Select((i, n) => new { i, n }).Where(x => x.i.Calls(setCallback))
            .Select(x => (MethodInfo)il.Take(x.n).Last(i => i.opcode == System.Reflection.Emit.OpCodes.Ldftn).operand)
            .Single(m => PatchProcessor.GetOriginalInstructions(m).Any(i => i.Calls(create)));
        var closure = Activator.CreateInstance(action.DeclaringType, true);
        AccessTools.Field(action.DeclaringType, "machine").SetValue(closure, machine);
        AccessTools.Field(action.DeclaringType, "containerSlot").SetValue(closure, slot);
        ChemFinisherRecipe.chemFinisherRecipes.Add(foreign);
        try
        {
            ((Action)Delegate.CreateDelegate(typeof(Action), closure, action))();
            Check(WaterHelper.GetTotalVolume(bottle) == 4000, "Saved selection retains every microlitre when missing " + missing);
        }
        finally { ChemFinisherRecipe.chemFinisherRecipes.Remove(foreign); }
    }

    private static void CheckFaultPayment(GameItem pending, StoreClient client)
    {
        var scene = new Harmony("audit.rev13.payment-scene");
        var shopField = AccessTools.Field(typeof(EmporiumEntry), "<Instance>k__BackingField");
        var playerField = AccessTools.Field(typeof(PlayerStore), "instance");
        var previousShop = shopField.GetValue(null);
        var previousPlayer = playerField.GetValue(null);
        try
        {
            var sold = new List<GameItem>();
            var bag = StandIn<GameGridInventory>();
            AccessTools.Field(typeof(GameGridInventory), "items").SetValue(bag, sold);
            var shop = StandIn<EmporiumEntry>();
            AccessTools.Field(typeof(EmporiumEntry), "<soldElement>k__BackingField").SetValue(shop, bag);
            shopField.SetValue(null, shop);
            var player = StandIn<PlayerStore>();
            player.soldItemsTracker = new List<SoldItem>();
            player.secData = new SecData();
            playerField.SetValue(null, player);
            var holder = StandIn<StoreClientInstance>();
            AccessTools.Field(typeof(StoreClientInstance), "storeClient").SetValue(holder, client);
            player.currentClientInstance = holder;
            client.useClientBudget = true;
            client.OverrideBudget(103);
            player.playerCash = 1000;
            foreach (var method in new[] { AccessTools.Method(typeof(StoreReputation), "OnItemTraded"),
                AccessTools.Method(typeof(RunStats), "OnItemSold"), AccessTools.Method(typeof(PixelElement), "SetRenderingParent"),
                AccessTools.Method(typeof(GameGridInventory), "Validate") })
                scene.Patch(method, prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(SkipRendering)));
            Check(!player.CanSellThisItem(pending, false), "Table and bulk checkout reject the affected medicine before payment");
            player.SellItem(pending);
            Check(player.playerCash == 1000 && client.GetBudget() == 103 && GeneralHelper.IsItemOwned(pending) &&
                sold.Count == 0 && player.soldItemsTracker.Count == 0, "Direct sale guard preserves cash, budget, receipt and physical medicine");
            var ordinary = NewItem("ordinary_fault_control");
            ordinary.unitValue = 103;
            GeneralHelper.SetItemOwned(ordinary);
            var table = StandIn<GameGridInventory>();
            AccessTools.Field(typeof(GameGridInventory), "items").SetValue(table, new List<GameItem> { ordinary });
            AccessTools.Field(typeof(EmporiumEntry), "<backInvinvElement>k__BackingField").SetValue(shop, table);
            client.clientBuyingIdList.Add(ordinary.identifier);
            player.currentNegociatedItem = ordinary;
            Check(player.CanSellItemFromTable(false), "Original checkout accepts affordable ordinary stock during dialogue failure");
            player.SellItem(ordinary);
            Check(player.playerCash == 1103 && client.GetBudget() == 0 && !GeneralHelper.IsItemOwned(ordinary) &&
                ReferenceEquals(sold.Single(), ordinary) && player.soldItemsTracker.Single().soldPrice == 103,
                "Ordinary item still transfers with a 103 receipt during dialogue failure");
        }
        finally { scene.UnpatchAll(scene.Id); shopField.SetValue(null, previousShop); playerField.SetValue(null, previousPlayer); }
    }
}
