using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

public static partial class WaterQualityChecks
{
    private const string AuditItemsOwner = "test.audit.items";
    private static Assembly itemsMod;
    private static bool auditBaseline;
    private static int auditFactoryCalls, auditReceiptCalls, auditDirectoryCalls;
    private static int auditForeignVetoes;
    private static int auditNativePreferences;
    private static int auditListedPaths, auditFallbackPaths;
    private static int auditCandidateCalls;
    private static int stockMixRolls;
    private static void CountStockMixRoll() => stockMixRolls++;
    private static bool auditRequireUniqueId;
    private static int auditLastUniqueId;
    private static string auditFactoryId;
    private static GameItem splitObservedChild;
    private static int splitObservedAmount;

    // Replace only allocation of a Unity-rendered item and the atlas shape lookup.
    private static bool AllocateAuditItem(string __0, ref GameItem __result)
    {
        __result = NewItem(__0);
        return false;
    }

    private static bool AuditSprite(GameItem __instance, string __0, string __1, ref GameItem __result)
    {
        __result = __instance.SetSprite(__0, __1);
        return false;
    }

    private static void ObserveAuditFactory(GameItem __result)
    {
        auditFactoryCalls++;
        auditFactoryId = __result.identifier;
    }

    private static void ObserveAuditReceipt() => auditReceiptCalls++;

    private static void ObserveAuditDirectory() => auditDirectoryCalls++;

    private static bool AuditForeignVeto(ref bool __result)
    {
        auditForeignVetoes++;
        __result = false;
        return false;
    }

    private static void AuditForeignPrice(ref long __result) => __result += 17;
    private static void AuditForeignPostfixVeto(ref bool __result) { auditForeignVetoes++; __result = false; }

    private static void AuditCountNativePreference() => auditNativePreferences++;

    // Candidate P. Preserve native false; only ask a preference if a listed order brought about an early acceptance.
    private static void AuditBuyerCandidate(StoreClient __instance, GameItem gameItem, Func<GameItem,bool> ___willAcceptItemPreference, ref bool __result)
    {
        if (!__result || ___willAcceptItemPreference == null ||
            !(bool)AuditModMethod("TradeAdapter", "IsOfferedMedicine").Invoke(null, new object[] { gameItem })) return;
        bool within = (bool)AuditModMethod("TradeAdapter", "WithinOrder")
            .Invoke(null, new object[] { __instance, gameItem, ___willAcceptItemPreference });
        if (!within) __result = false;
        else if (__instance.clientBuyingIdList.Count != 0 || __instance.clientBuyingTagList.Count != 0)
            __result = ___willAcceptItemPreference(gameItem);
    }

    private static bool AuditListedPreference(StoreClient buyer, GameItem item, Func<GameItem,bool> preference)
    {
        auditListedPaths++;
        return preference == null || !(bool)AuditModMethod("TradeAdapter", "IsOfferedMedicine").Invoke(null, new object[] { item }) || preference(item);
    }

    private static bool AuditFallbackPreference(Func<GameItem,bool> preference, GameItem item, StoreClient buyer)
    {
        auditFallbackPaths++;
        if ((bool)AuditModMethod("TradeAdapter", "IsOfferedMedicine").Invoke(null, new object[] { item }) &&
            !(bool)AuditModMethod("TradeAdapter", "WithinOrder").Invoke(null, new object[] { buyer, item, preference })) return false;
        return preference(item);
    }

    private static bool AuditTailResult(bool result, bool usedPreference, StoreClient client, GameItem item, Func<GameItem,bool> preference) =>
        !result || usedPreference ? result : AuditListedPreference(client, item, preference);

    // Keep the native order comparisons. The local belongs to this invocation, including in recursive calls.
    private static IEnumerable<CodeInstruction> AuditBuyerTail(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var code = instructions.ToList();
        var pref = AccessTools.Field(typeof(StoreClient), "willAcceptItemPreference");
        var invoke = AccessTools.Method(typeof(Func<GameItem,bool>), "Invoke");
        var hits = code.Select((i,n) => (i,n)).Where(x => x.i.Calls(invoke)).Select(x => x.n).ToArray();
        if (hits.Length != 1 || hits[0] < 2 || !code[hits[0] - 2].LoadsField(pref) || code[hits[0] - 1].opcode != OpCodes.Ldarg_1)
            throw new InvalidOperationException("Changed native preference call");
        var used = generator.DeclareLocal(typeof(bool));
        int site = hits[0];
        var mark = new CodeInstruction(OpCodes.Ldc_I4_1).MoveLabelsFrom(code[site]);
        code[site] = new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(WaterQualityChecks), nameof(AuditFallbackPreference)));
        code.InsertRange(site, new[] { mark, new CodeInstruction(OpCodes.Stloc, used), new CodeInstruction(OpCodes.Ldarg_0) });
        for (int n = code.Count - 1; n >= 0; n--)
        {
            if (code[n].opcode != OpCodes.Ret) continue;
            var first = new CodeInstruction(OpCodes.Ldloc, used).MoveLabelsFrom(code[n]);
            code.InsertRange(n, new[] { first, new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, pref),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(WaterQualityChecks), nameof(AuditTailResult))) });
        }
        code.InsertRange(0, new[] { new CodeInstruction(OpCodes.Ldc_I4_0), new CodeInstruction(OpCodes.Stloc, used) });
        return code;
    }

    private static bool AuditForeignAssortment(GameItem item) => !item.IsTag("FOREIGN_REFUSE");

    // A representative second owner refines the native ALL_TYPE acceptance, allowing it to veto one item type.
    private static IEnumerable<CodeInstruction> AuditForeignOrderRule(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        int marker = code.FindIndex(i => i.opcode == OpCodes.Ldstr && Equals(i.operand, "ALL_TYPE"));
        int n = marker + 3;
        if (marker < 0 || n + 1 >= code.Count || code[n].opcode != OpCodes.Ldc_I4_1 || code[n + 1].opcode != OpCodes.Ret)
            throw new InvalidOperationException("Competing order patch cannot find its ALL_TYPE acceptance");
        code[n] = new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(code[n]);
        code.Insert(n + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(WaterQualityChecks), nameof(AuditForeignAssortment))));
        return code;
    }

    private static IEnumerable<CodeInstruction> AuditBuyerBranches(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var pref = AccessTools.Field(typeof(StoreClient), "willAcceptItemPreference");
        var invoke = AccessTools.Method(typeof(Func<GameItem,bool>), "Invoke");
        int tail = code.FindIndex(i => i.LoadsField(pref));
        var calls = code.Select((i,n) => (i,n)).Where(x => x.i.Calls(invoke)).Select(x => x.n).ToArray();
        var accepts = Enumerable.Range(0, Math.Max(0, tail)).Where(n => code[n].opcode == OpCodes.Ldc_I4_1).ToArray();
        if (tail < 0 || calls.Length != 1 || calls[0] <= tail || accepts.Length != 4 ||
            !new[] { "ALL_TYPE", "ALL_TYPE_EXCEPT_CONTRABAND", "CONTRABAND" }.SequenceEqual(
                code.Take(tail).Where(i => i.opcode == OpCodes.Ldstr).Select(i => (string)i.operand)) ||
            !code.Take(tail).Any(i => i.Calls(AccessTools.Method(typeof(StoreClient), "IsClientRefusingItem", new[] { typeof(GameItem), typeof(bool) }))) ||
            !accepts.Take(3).All(n => code[n + 1].opcode == OpCodes.Ret) || !code[accepts[3] + 1].IsStloc())
            throw new InvalidOperationException("Changed buyer acceptance branches or preference tail");
        var tailCall = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[calls[0]]);
        code[calls[0]] = new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(WaterQualityChecks), nameof(AuditFallbackPreference)));
        code.Insert(calls[0], tailCall);
        foreach (int n in accepts.Reverse())
        {
            var first = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[n]);
            code[n] = first;
            code.InsertRange(n + 1, new[] { new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, pref), new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(WaterQualityChecks), nameof(AuditListedPreference))) });
        }
        return code;
    }

    // Isolate the proposed four-item change from the separate injector factories.
    private static void AuditCandidateFactory(GameItem __result)
    {
        string id = __result?.identifier;
        if (id != "salve" && id != "phagimycin_pill" && id != "unlicensed_phagimycin_pill" && id != "black_injector") return;
        auditLastUniqueId = __result.uniqueId;
        if (auditRequireUniqueId && __result.uniqueId == 0) return;
        auditCandidateCalls++;
        var spec = AuditModMethod("RecipeSpec", "Find").Invoke(null, new object[] { id });
        AuditModMethod("DoseComposition", "InitializeComposition").Invoke(null, new object[] { __result, spec });
    }

    private static void ObserveSplitChild(GameItem item)
    {
        splitObservedChild = item;
        splitObservedAmount = item.GetTagReadonly("CURRENT_PART_STARCH").GetInt();
    }

    private static MethodInfo AuditModMethod(string type, string method) =>
        AccessTools.Method(itemsMod.GetType(ModId + "." + type, true), method);

    private static void AuditWithPatchRemoved(MethodInfo target, string patchMethod, bool prefix, Action test)
    {
        var current = Harmony.GetPatchInfo(target);
        var installed = (prefix ? current.Prefixes : current.Postfixes)
            .Single(p => p.owner == Owner && p.PatchMethod.Name == patchMethod);
        var owner = new Harmony(Owner);
        owner.Unpatch(target, installed.PatchMethod);
        try { test(); }
        finally
        {
            var patch = new HarmonyMethod(installed.PatchMethod) { priority = installed.priority,
                before = installed.before, after = installed.after };
            if (prefix) owner.Patch(target, prefix: patch);
            else owner.Patch(target, postfix: patch);
        }
    }

    private static void AuditItems()
    {
        itemsMod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == ModId);
        using (var sha = System.Security.Cryptography.SHA256.Create())
        using (var dll = System.IO.File.OpenRead(itemsMod.Location))
            auditBaseline = BitConverter.ToString(sha.ComputeHash(dll)).Replace("-", "") ==
                "FA4377CABD49F9F0E4DC1E1ED91CC5BDD21D686767A0330B5FB8C5EFDAF977A6";
        var scene = new Harmony(AuditItemsOwner);
        var playerSlot = AccessTools.Field(typeof(PlayerStore), "instance");
        var playerBefore = playerSlot.GetValue(null);
        var shopSlot = AccessTools.Field(typeof(EmporiumEntry), "<Instance>k__BackingField");
        var shopBefore = shopSlot.GetValue(null);
        var overlayBefore = OverlayHandler.current;
        var directories = (Dictionary<Type,List<object>>)AccessTools.Property(typeof(DirectoryMaster), "directories").GetValue(null, null);
        bool hadDirectory = directories.TryGetValue(typeof(GameItem), out var previousDirectory);
        try
        {
            void Before(MethodInfo method, string handler) => scene.Patch(method, prefix: new HarmonyMethod(typeof(WaterQualityChecks), handler));
            void After(MethodInfo method, string handler) => scene.Patch(method, postfix: new HarmonyMethod(typeof(WaterQualityChecks), handler));
            Before(typeof(ItemDirectory).GetMethods(AccessTools.all).Single(m => m.Name == "CreateEmptyItem" && !m.IsGenericMethod), nameof(AllocateAuditItem));
            Before(AccessTools.Method(typeof(GameItem), "SetSpriteAndShape"), nameof(AuditSprite));
            Before(AccessTools.Method(typeof(OverlayHandler), "UpdateInventoryStateUI"), nameof(SkipRendering));
            var player = StandIn<PlayerStore>();
            playerSlot.SetValue(null, player);
            player.ActivePermits = new List<(string,int)>();
            player.savedItemFeatureList = new List<ItemFeature>();
            player.soldItemsTracker = new List<SoldItem>();
            OverlayHandler.current = StandIn<OverlayHandler>();
            var directory = StandIn<MedsItemDirectory>();
            var factories = new Dictionary<string,Func<GameItem>>();
            AccessTools.Property(typeof(MedsItemDirectory), "factoryDictionary").SetValue(directory, factories, null);
            AccessTools.Method(typeof(MedsItemDirectory), "InitDirectory").Invoke(directory, null);
            directories[typeof(GameItem)] = new List<object> { directory };
            var directoryItem = AccessTools.Method(typeof(DirectoryMaster), "Item", new[] { typeof(string), typeof(bool) });
            After(directoryItem, nameof(ObserveAuditDirectory));

            string[] ids = { "phagimycin_pill", "unlicensed_phagimycin_pill", "salve", "black_injector" };
            string[] methods = { "PhagimycinPill", "UnlicensedPhagimycinPill", "HealingSalve", "SynaprestInjector" };
            foreach (var pair in ids.Zip(methods, (id, method) => new { id, method }))
            {
                var factory = AccessTools.Method(typeof(MedsItemDirectory), pair.method);
                After(factory, nameof(ObserveAuditFactory));
                auditFactoryCalls = auditDirectoryCalls = 0;
                var direct = factories[pair.id]();
                Check(auditFactoryCalls == 1 && auditDirectoryCalls == 0 && direct.identifier == auditFactoryId,
                    "AUDIT direct " + pair.id + " id=" + (direct.identifier ?? "<null>") + " bypasses DirectoryMaster.Item");
                int directVolume = ChemicalHelper.GetTotalVolume(direct);
                var standard = DirectoryMaster.Item(pair.id, true);
                int baseline = ChemicalHelper.GetTotalVolume(standard);
                int expectedUL = pair.id == "salve" ? 5000 : pair.id == "black_injector" ? 4000 : 1000;
                Check(standard.identifier == pair.id && auditFactoryCalls == 2 && auditDirectoryCalls == 1 &&
                    directVolume == 0 && baseline == (auditBaseline ? 0 : expectedUL),
                    "AUDIT directory " + pair.id + " id=" + standard.identifier + " direct/directory volume=" + directVolume + "/" + baseline);
                Check(Harmony.GetPatchInfo(factory).Postfixes.Any(p => p.owner == Owner) == auditBaseline,
                    "AUDIT historical concrete factory ownership " + pair.id + " = " + auditBaseline);
                if (auditBaseline)
                    AuditWithPatchRemoved(factory, "Postfix", false, () => {
                        var ablated = DirectoryMaster.Item(pair.id, true);
                        Check(ChemicalHelper.GetTotalVolume(ablated) == baseline, "AUDIT early factory ablation " + pair.id + " volume=" + baseline);
                    });
                // Exercise the proposed point with a registered third-party source that already supplied real liquid.
                var original = factories[pair.id];
                try
                {
                    factories[pair.id] = () => {
                        var dose = original();
                        dose.EnableTag("CHEM_ITEM_TAG");
                        ChemicalHelper.SetChemContentUL(dose, "starch", 763);
                        dose.EnableTag("FOREIGN_AUDIT_FIELD");
                        return dose;
                    };
                    var thirdParty = DirectoryMaster.Item(pair.id, true);
                    var spec = AuditModMethod("RecipeSpec", "Find").Invoke(null, new object[] { pair.id });
                    var initialize = AuditModMethod("DoseComposition", "InitializeComposition");
                    initialize.Invoke(null, new object[] { thirdParty, spec });
                    initialize.Invoke(null, new object[] { thirdParty, spec });
                    Check(ChemicalHelper.GetTotalVolume(thirdParty) == 763 && thirdParty.IsTag("FOREIGN_AUDIT_FIELD") &&
                        thirdParty.GetTagReadonly("CURRENT_PART_STARCH").GetInt() == 763, "AUDIT ID-bound projection preserves existing 763 uL and foreign tag " + pair.id);
                    initialize.Invoke(null, new object[] { standard, spec });
                    Check(ChemicalHelper.GetTotalVolume(standard) > 0, "AUDIT ID-bound chemistry " + pair.id + " volume=" + ChemicalHelper.GetTotalVolume(standard));
                }
                finally { factories[pair.id] = original; }
            }
            if (auditBaseline)
            {
                AuditCandidateDirectory(factories, directoryItem, false);
                try
                {
                    auditRequireUniqueId = true;
                    AuditCandidateDirectory(factories, directoryItem, false);
                }
                finally { auditRequireUniqueId = false; }
                var typedCreate = typeof(Directory<GameItem>).GetMethods(AccessTools.allDeclared)
                    .Single(m => m.Name == "Create" && !m.IsGenericMethod);
                AuditCandidateDirectory(factories, typedCreate, true);
            }
            else
            {
                Before(AccessTools.Method(typeof(ChemFinisherRecipe), nameof(ChemFinisherRecipe.SetCompositionByPurity),
                    new[] { typeof(GameItem), typeof(int), typeof(int), typeof(int), typeof(string) }), nameof(CountStockMixRoll));
                AuditReleaseFactories(factories, ids);
            }
            AuditItemsStackAndSplit(factories);
            AuditLocalTargeting();
            AuditItemsTrade(scene, shopSlot);
            if (itemsMod.GetType(ModId + ".DoseActivationBindings") != null) AuditReleasedDoseControls(scene);
        }
        finally
        {
            if (hadDirectory) directories[typeof(GameItem)] = previousDirectory;
            else directories.Remove(typeof(GameItem));
            shopSlot.SetValue(null, shopBefore);
            playerSlot.SetValue(null, playerBefore);
            OverlayHandler.current = overlayBefore;
            scene.UnpatchAll(scene.Id);
        }
    }

    private static void AuditReleaseFactories(Dictionary<string,Func<GameItem>> factories, string[] ids)
    {
        foreach (string id in ids)
        {
            var make = factories[id];
            try
            {
                stockMixRolls = 0;
                var preview = DirectoryMaster.Create<GameItem>(id);
                Check(ChemicalHelper.GetTotalVolume(preview) == 0 && stockMixRolls == 0,
                    "AUDIT released preview remains empty and uses zero stock composition rolls " + id);
                var retail = DirectoryMaster.Item(id, true);
                Check(ChemicalHelper.GetTotalVolume(retail) > 0 && stockMixRolls == 1, "AUDIT real stock uses one composition roll " + id);
                foreach (bool registered in new[] { false, true })
                {
                    if (registered) factories[id] = () => null;
                    else factories.Remove(id);
                    var missing = DirectoryMaster.Item(id, true);
                    Check(missing.identifier == id && missing.uniqueId == 0 && ChemicalHelper.GetTotalVolume(missing) == 0 &&
                        !missing.state.IsTag("PE_PHARMA_ORIGIN_V2") && missing.itemFeatures.Count == 0,
                        "AUDIT released missing " + id + " registered=" + registered + " has no quantity, ID allocation or credentials");
                }
                factories[id] = () => {
                    var dose = make();
                    dose.EnableTag("CHEM_ITEM_TAG");
                    ChemicalHelper.SetChemContentUL(dose, "starch", 763);
                    dose.ModifyTag("FOREIGN_SAVED_FIELD", t => t.Enable().SetInt(198));
                    return dose;
                };
                var item = DirectoryMaster.Item(id, true);
                Check(ChemicalHelper.GetTotalVolume(item) == 763 && item.GetTagReadonly("CURRENT_PART_STARCH").GetInt() == 763,
                    "AUDIT released factory keeps 763 uL of third-party material " + id);
                var nodes = SaveManager.EncodeNodes(item);
                foreach (var node in nodes) { node.OnBeforeSerialize(); node.OnAfterDeserialize(); }
                factories[id] = make;
                var restored = SaveManager.DecodeNodes(nodes);
                Check(restored.uniqueId == item.uniqueId && ChemicalHelper.GetTotalVolume(restored) == 763 &&
                    restored.GetTagReadonly("FOREIGN_SAVED_FIELD").GetInt() == 198 &&
                    restored.GetTagReadonly("PE_PHARMA_ORIGIN_V2").GetString() == item.GetTagReadonly("PE_PHARMA_ORIGIN_V2").GetString(),
                    "AUDIT released native decode preserves source, unique ID and third-party mixture " + id);
            }
            finally { factories[id] = make; }
        }
    }

    private static void AuditCandidateDirectory(Dictionary<string,Func<GameItem>> factories, MethodInfo target, bool coversPreview)
    {
        var candidate = new Harmony("test.audit.items.candidate");
        var salveFactory = factories["salve"];
        var endpoint = target.DeclaringType.Name + "." + target.Name + (auditRequireUniqueId ? "(uniqueId)" : "");
        try
        {
            candidate.Patch(target, postfix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditCandidateFactory)) { before = new[] { Owner } });
            foreach (var id in new[] { "phagimycin_pill", "unlicensed_phagimycin_pill", "salve", "black_injector" })
            {
                auditCandidateCalls = 0;
                var retail = DirectoryMaster.Item(id, true);
                var preview = DirectoryMaster.Create<GameItem>(id);
                var direct = factories[id]();
                int volume = ChemicalHelper.GetTotalVolume(retail);
                Check(volume > 0 && ChemicalHelper.GetTotalVolume(preview) == (coversPreview ? volume : 0) &&
                    auditCandidateCalls == (coversPreview ? 2 : 1) && ChemicalHelper.GetTotalVolume(direct) == 0,
                    "AUDIT real Harmony " + endpoint + " " + id + " retail/preview/direct volumes=" + volume + "/" +
                    ChemicalHelper.GetTotalVolume(preview) + "/0; calls=" + auditCandidateCalls);
            }
            factories["salve"] = () => {
                var dose = salveFactory();
                dose.EnableTag("CHEM_ITEM_TAG");
                ChemicalHelper.SetChemContentUL(dose, "starch", 763);
                dose.EnableTag("FOREIGN_AUDIT_FIELD");
                return dose;
            };
            var item = DirectoryMaster.Item("salve", true);
            Check(item.GetTagReadonly("CURRENT_PART_STARCH").GetInt() == 763 && ChemicalHelper.GetTotalVolume(item) == 763 &&
                item.IsTag("FOREIGN_AUDIT_FIELD"), "AUDIT directory candidate preserves foreign factory mixture and tag");
            item.ModifyTag("FOREIGN_SAVED_FIELD", t => t.Enable().SetInt(198));
            var nodes = SaveManager.EncodeNodes(item);
            foreach (var node in nodes) { node.OnBeforeSerialize(); node.OnAfterDeserialize(); }
            factories["salve"] = salveFactory;
            auditCandidateCalls = 0;
            var restored = SaveManager.DecodeNodes(nodes);
            Check(auditCandidateCalls == 1 && ChemicalHelper.GetTotalVolume(restored) == 763 &&
                restored.GetTagReadonly("FOREIGN_SAVED_FIELD").GetInt() == 198 && restored.IsTag("FOREIGN_AUDIT_FIELD"),
                "AUDIT directory candidate decode calls=1, saved 763 uL and two foreign fields survive native replacement");
            foreach (var id in new[] { "salve", "black_injector", "phagimycin_pill", "unlicensed_phagimycin_pill" })
            {
                var saved = factories[id];
                try
                {
                    foreach (var registered in new[] { false, true })
                    {
                        if (registered) factories[id] = () => null;
                        else factories.Remove(id);
                        auditCandidateCalls = 0;
                        auditLastUniqueId = -1;
                        var fallback = DirectoryMaster.Item(id, true);
                        bool touchesMissing = !coversPreview && !auditRequireUniqueId;
                        Check(DirectoryMaster.Has<GameItem>(id) == registered && fallback.identifier == id &&
                            auditCandidateCalls == (touchesMissing ? 1 : 0) && (ChemicalHelper.GetTotalVolume(fallback) > 0) == touchesMissing,
                            "AUDIT missing item " + id + " registered=" + registered + ", " + endpoint + " candidate calls=" + auditCandidateCalls +
                            ", fallback volume=" + ChemicalHelper.GetTotalVolume(fallback) + ", entry/final uniqueId=" + auditLastUniqueId + "/" + fallback.uniqueId);
                    }
                }
                finally { factories[id] = saved; }
            }
        }
        finally
        {
            factories["salve"] = salveFactory;
            candidate.UnpatchAll(candidate.Id);
        }
    }

    private static void AuditLocalTargeting()
    {
        var gameMaster = AccessTools.Field(typeof(GameMaster), "<current>k__BackingField");
        var old = gameMaster.GetValue(null);
        try
        {
            gameMaster.SetValue(null, StandIn<GameMaster>());
            var ingot = NewItem("metal_ingot");
            ingot.unitCount = 2;
            AccessTools.Field(typeof(GameItemElement), "<handler>k__BackingField").SetValue(ingot, StandIn<TreeNodeRender>());
            var machine = NewItem("PE_pharma_certifier_2026_11_07");
            GeneralHelper.SetItemOwned(ingot);
            GeneralHelper.SetItemOwned(machine);
            ingot.canUseOutsideCombat = true;
            ingot.mayThisTargetItemFunc = ingot.canThisTargetItemFunc = MaterialDirectory.CanIngotTarget;
            var target = AccessTools.Method(typeof(MaterialDirectory), "CanIngotTarget");
            Check(ingot.MayTarget(machine) && ingot.CanTarget(machine), "AUDIT current native ingot targeting on owner machine");
            AuditWithPatchRemoved(target, "Postfix", false, () => {
                Check(!ingot.MayTarget(machine) && !ingot.CanTarget(machine), "AUDIT ingot helper ablation removes highlighting and permission");
                var permit = (Func<GameItem,GameItem,bool>)Delegate.CreateDelegate(typeof(Func<GameItem,GameItem,bool>),
                    AuditModMethod("CertificateMachine", "CanInstallIngot"));
                int calls = 0;
                int permitted = 0;
                Func<GameItem,GameItem,bool> local = (source, targetItem) => {
                    calls++;
                    if (!permit(source, targetItem)) return false;
                    permitted++;
                    return true;
                };
                machine.mayItemTargetThisFunc += local;
                machine.canItemTargetThisFunc += local;
                bool may = ingot.MayTarget(machine);
                bool can = ingot.CanTarget(machine);
                Console.WriteLine("AUDIT target-only ingot callbacks called " + calls + " => MayTarget=" + may + " CanTarget=" + can);
                Check(calls == 2 && permitted == 2 && !may && !can, "AUDIT both target-local predicates returned true; native source rejection still wins");
            });
            var dose = NewItem("black_injector");
            PlayerStore.Instance.healthData = StandIn<HealthData>();
            var addiction = StandIn<StartingPerk>();
            addiction.id = "nicotine_addiction";
            PlayerStore.Instance.startingPerks = new List<StartingPerk> { addiction };
            var inventory = StandIn<GameGridInventory>();
            GeneralHelper.SetItemOwned(dose);
            dose.EnableTag("CHEM_ITEM_TAG", true);
            ChemicalHelper.SetChemContentUL(dose, "synaprest", 4000);
            ChemicalProductHelper.InitChemicalProduct(dose, "synaprest");
            AccessTools.Property(typeof(GameItem), "parentInventory").SetValue(dose, inventory, null);
            int external = 0;
            dose.canActivateSlotItemFunc = (i,grid,slot) => { external++; return false; };
            var bind = AuditModMethod("SynaprestPurity", "Bind");
            bind.Invoke(null, new object[] { dose });
            var first = dose.canActivateSlotItemFunc;
            bind.Invoke(null, new object[] { dose });
            bool canActivate = dose.canActivateSlotItemFunc(dose, inventory, null);
            bool guarded = itemsMod.GetType(ModId + ".DoseActivationBindings") != null;
            Check(ReferenceEquals(first, dose.canActivateSlotItemFunc) && external == (guarded ? 1 : 0) && canActivate != guarded,
                "AUDIT qualifying black injector, prior veto calls=" + external + ", canActivate=" + canActivate);
        }
        finally { gameMaster.SetValue(null, old); }
    }

    private static int auditTreatments;
    private static bool CountAuditTreatment() { auditTreatments++; return false; }

    private static void RestartAuditEntry(GameItem dose, Action checkWhileDisabled)
    {
        var listeners = (Action)AccessTools.Field(typeof(ModHook), "OnGameLoadedLate").GetValue(null);
        var entry = listeners.GetInvocationList().Select(d => d.Target).OfType<IMod>()
            .Single(candidate => candidate.GetType().Assembly == itemsMod);
        var owner = new Harmony(Owner);
        entry.OnDisable();
        owner.UnpatchAll(Owner);
        checkWhileDisabled();
        owner.PatchAll(itemsMod);
        entry.OnEnable();
        var assets = (Action<LoadedMod>)AccessTools.Field(typeof(ModHook), "OnModAssetsLoaded").GetValue(null);
        assets(ModLoader.Mods.Single(m => m.Assembly == itemsMod));
        AccessTools.Method(typeof(ModHook), "FireOnDifficultyApplied").Invoke(null, new object[] { "normal" });
        AuditModMethod("SessionItems", "ReprojectItem").Invoke(null, new object[] { dose });
    }

    private static void AuditReleasedDoseControls(Harmony scene)
    {
        scene.Patch(AccessTools.Method(typeof(HealthData), "RemoveOneRandomAddiction"),
            prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(CountAuditTreatment)));
        var audio = AccessTools.Field(typeof(AudioManager), "mInstance");
        var oldAudio = audio.GetValue(null);
        audio.SetValue(null, StandIn<AudioManager>());
        scene.Patch(AccessTools.Method(typeof(AudioManager), "TryPlayOne"),
            prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(SkipRendering)));
        var inventory = StandIn<GameGridInventory>();
        AccessTools.Field(typeof(GameGridInventory), "items").SetValue(inventory, new List<GameItem>());
        var player = PlayerStore.Instance;
        player.healthData = StandIn<HealthData>();
        var sentinel = StandIn<StartingPerk>();
        sentinel.id = "sentinel";
        var addiction = StandIn<StartingPerk>();
        addiction.id = "nicotine_addiction";
        player.startingPerks = new List<StartingPerk> { sentinel, addiction };
        try
        {
            foreach (bool black in new[] { true, false })
            {
                string id = black ? "black_injector" : "large_purple_injector";
                string ingredient = black ? "synaprest" : "pe_immunivax";
                var dose = NewItem(id);
                GeneralHelper.SetItemOwned(dose);
                dose.unitCount = 4;
                dose.EnableTag("CHEM_ITEM_TAG");
                ChemicalHelper.SetChemContentUL(dose, ingredient, 4000);
                ChemicalProductHelper.InitChemicalProduct(dose, ingredient);
                if (black)
                    AuditWithPatchRemoved(AccessTools.Method(typeof(ConsumableHelper), "InitSynaprest"), "Postfix", false,
                        () => ConsumableHelper.InitSynaprest(dose));
                else
                {
                    ConsumableHelper.InitImmunivax(dose);
                    dose.ModifyTag("PE_PHARMA_ORIGIN_V2", t => t.Enable().SetString("self"));
                }
                var nativeCan = dose.canActivateSlotItemFunc;
                var nativeMay = dose.mayActivateSlotItemFunc;
                var nativeAction = dose.onActivateSlotItemFunc;
                int externalChecks = 0, earlyNotices = 0, outerNotices = 0;
                bool allow = false;
                dose.canActivateSlotItemFunc += (i,g,s) => { externalChecks++; return allow; };
                var originalCan = dose.canActivateSlotItemFunc;
                dose.onActivateSlotItemFunc += (i,g,s) => earlyNotices++;
                var originalAction = dose.onActivateSlotItemFunc;
                var bind = black ? AuditModMethod("SynaprestPurity", "Bind") : AuditModMethod("Immunivax", "BindCrafted");
                bind.Invoke(null, new object[] { dose });
                var stable = dose.onActivateSlotItemFunc;
                bind.Invoke(null, new object[] { dose });
                AccessTools.Property(typeof(GameItem), "parentInventory").SetValue(dose, inventory, null);
                player.healthData.daysSinceSentinelInjection = 11;
                auditTreatments = 0;
                Check(!dose.canActivateSlotItemFunc(dose, inventory, null) && externalChecks == 1 &&
                    ReferenceEquals(stable, dose.onActivateSlotItemFunc), "AUDIT released " + id + " early veto and idempotent binding");
                dose.ActivateSlotItem();
                Check(dose.unitCount == 4 && auditTreatments == 0 && earlyNotices == 0 &&
                    player.healthData.daysSinceSentinelInjection == 11, "AUDIT released " + id + " direct host activation obeys early veto");
                allow = true;
                dose.ActivateSlotItem();
                Check(dose.unitCount == 3 && earlyNotices == 1 && (black ? auditTreatments == 1 : player.healthData.daysSinceSentinelInjection == 0),
                    "AUDIT released " + id + " native-gated action treats once and keeps early observer");
                bool lateAllows = false;
                var oldMay = dose.mayActivateSlotItemFunc;
                dose.mayActivateSlotItemFunc = (i,g,s) => oldMay(i,g,s) && lateAllows;
                var lateMay = dose.mayActivateSlotItemFunc;
                var oldAction = dose.onActivateSlotItemFunc;
                Action<GameItem,GameInventory,SlotMarker> lateObserver = (i,g,s) => outerNotices++;
                dose.onActivateSlotItemFunc = oldAction + oldAction + lateObserver;
                bind.Invoke(null, new object[] { dose });
                dose.ActivateSlotItem();
                Check(dose.unitCount == 3 && earlyNotices == 1 && outerNotices == 0,
                    "AUDIT released " + id + " later predicate veto prevents observer and consumption");
                lateAllows = true;
                dose.ActivateSlotItem();
                Check(dose.unitCount == 2 && earlyNotices == 2 && outerNotices == 1 && (!black || auditTreatments == 2),
                    "AUDIT released " + id + " late composition with two installed actions consumes and observes once");
                var untouched = dose.canActivateSlotItemFunc;
                dose.canActivateSlotItemFunc = (i,g,s) => untouched(i,g,s);
                var foreignTop = dose.canActivateSlotItemFunc;
                int opaqueCalls = 0;
                Action<GameItem,GameInventory,SlotMarker> dangerous = (i,g,s) => { opaqueCalls++; i.SetUnitCount(i.unitCount - 2); };
                dose.onActivateSlotItemFunc = dangerous;
                bind.Invoke(null, new object[] { dose });
                dose.ActivateSlotItem();
                Check(opaqueCalls == 0 && dose.unitCount == 2 && !dose.canActivateSlotItemFunc(dose, inventory, null),
                    "AUDIT released " + id + " independent late action that would spend two units is never invoked after rebinding");
                AuditModMethod("DoseActivationBindings", "Reset").Invoke(null, null);
                Check(ReferenceEquals(dose.canActivateSlotItemFunc, foreignTop) && ReferenceEquals(dose.mayActivateSlotItemFunc, lateMay) &&
                    ReferenceEquals(dose.onActivateSlotItemFunc, dangerous) && dose.canActivateSlotItemFunc(dose, inventory, null),
                    "AUDIT released " + id + " reset keeps foreign outer delegates and retires captured MOD wrappers");
                bind.Invoke(null, new object[] { dose });
                dose.ActivateSlotItem();
                Check(opaqueCalls == 0 && dose.unitCount == 2, "AUDIT released " + id + " re-enable with same opaque outer action safely declines use");
                AuditModMethod("DoseActivationBindings", "Reset").Invoke(null, null);
                dose.canActivateSlotItemFunc = originalCan;
                dose.mayActivateSlotItemFunc = nativeMay;
                dose.onActivateSlotItemFunc = originalAction;
                bind.Invoke(null, new object[] { dose });
                AuditModMethod("DoseActivationBindings", "Reset").Invoke(null, null);
                Check(ReferenceEquals(dose.canActivateSlotItemFunc, originalCan) && ReferenceEquals(dose.mayActivateSlotItemFunc, nativeMay) &&
                    ReferenceEquals(dose.onActivateSlotItemFunc, originalAction), "AUDIT released " + id + " reset restores original callback identities");
                bind.Invoke(null, new object[] { dose });
                var captured = dose.onActivateSlotItemFunc;
                Action<GameItem,GameInventory,SlotMarker> opaqueForward = (i,g,s) => captured(i,g,s);
                dose.onActivateSlotItemFunc = opaqueForward;
                RestartAuditEntry(dose, () => Check(ReferenceEquals(dose.onActivateSlotItemFunc, opaqueForward),
                    "AUDIT released " + id + " OnDisable preserves an opaque foreign wrapper"));
                dose.ActivateSlotItem();
                Check(dose.unitCount == 2 && !dose.canActivateSlotItemFunc(dose, inventory, null),
                    "AUDIT released " + id + " re-enable on opaque forwarder keeps both units and disables only this dose");
                AuditModMethod("DoseActivationBindings", "Reset").Invoke(null, null);
                dose.onActivateSlotItemFunc = originalAction;
                bind.Invoke(null, new object[] { dose });
                dose.onActivateSlotItemFunc += lateObserver;
                RestartAuditEntry(dose, () => Check(dose.onActivateSlotItemFunc.GetInvocationList().SequenceEqual((originalAction + lateObserver).GetInvocationList()),
                    "AUDIT released " + id + " OnDisable restores native action inside late multicast and preserves external order"));
                dose.ActivateSlotItem();
                Check(dose.unitCount == 1 && outerNotices == 2 && earlyNotices == 3 && (!black || auditTreatments == 3),
                    "AUDIT released " + id + " same visible composition across stop/re-enable proceeds and treats once");
                AuditModMethod("DoseActivationBindings", "Reset").Invoke(null, null);
                dose.canActivateSlotItemFunc = nativeCan;
                int unknown = 0;
                dose.onActivateSlotItemFunc = (i,g,s) => unknown++;
                bind.Invoke(null, new object[] { dose });
                dose.ActivateSlotItem();
                Check(dose.unitCount == 1 && unknown == 0 && !dose.canActivateSlotItemFunc(dose, inventory, null),
                    "AUDIT released " + id + " unknown initial treatment cannot spend the stack");
                AuditModMethod("DoseActivationBindings", "Reset").Invoke(null, null);
                dose.onActivateSlotItemFunc(dose, inventory, null);
                Check(unknown == 1, "AUDIT released " + id + " unknown action restored intact");
            }
        }
        finally { audio.SetValue(null, oldAudio); }
    }

    private static void AuditItemsStackAndSplit(Dictionary<string,Func<GameItem>> factories)
    {
        var left = NewItem("salve");
        var right = NewItem("salve");
        left.unitValue = 43;
        right.unitValue = 44;
        int leftCalls = 0, rightCalls = 0;
        left.mayStackItemFunc = (a,b) => { leftCalls++; return true; };
        right.mayStackItemFunc = (a,b) => { rightCalls++; return true; };
        Check(!left.MayStack(right) && !right.MayStack(left) && leftCalls == 2 && rightCalls == 2,
            "AUDIT batch veto runs both native delegates once in either direction");
        AuditWithPatchRemoved(AccessTools.Method(typeof(GameItem), "MayStack"), "Postfix", false, () => {
            left.mayStackItemFunc += (a,b) => false;
            right.mayStackItemFunc += (a,b) => false;
            Check(left.MayStack(right) && right.MayStack(left), "AUDIT local += false cannot veto a native true on either side");
            left.mayStackItemFunc = (a,b) => false;
            Check(!left.MayStack(right), "AUDIT a wrapped owner veto alone holds");
            left.mayStackItemFunc += (a,b) => true;
            Check(left.MayStack(right), "AUDIT late third-party true bypasses a wrapped owner veto");
        });
        var orig = factories["salve"];
        try
        {
            factories["salve"] = () => {
                var child = NewItem("salve");
                child.onChangeAmountItemFunc += ObserveSplitChild;
                return child;
            };
            void Split(bool expectTransfer)
            {
                var source = NewItem("salve");
                source.unitCount = 3;
                source.EnableTag("CHEM_ITEM_TAG");
                ChemicalHelper.SetChemContentUL(source, "starch", 543);
                splitObservedChild = null;
                splitObservedAmount = -1;
                var part = source.GetSplitItem(1);
                var finalAmount = part.GetTagReadonly("CURRENT_PART_STARCH").GetInt();
                Check(ReferenceEquals(part, splitObservedChild) && splitObservedAmount != 543 && source.unitCount == 2 &&
                    part.unitCount == 1 && (finalAmount == 543) == expectTransfer,
                    "AUDIT split source/part=2/1; child callback starch=" + splitObservedAmount + ", return=" + finalAmount);
            }
            Split(true);
            AuditWithPatchRemoved(AccessTools.Method(typeof(GameItem), "GetSplitItem"), "Postfix", false, () => Split(false));
        }
        finally { factories["salve"] = orig; }
    }

    private static void AuditItemsTrade(Harmony scene, FieldInfo shopSlot)
    {
        var actual = NewItem("salve");
        actual.unitCount = 1;
        actual.uniqueId = 413;
        GeneralHelper.SetItemOwned(actual);
        var buyer = new StoreClient();
        buyer.clientBuyingIdList.Add("salve");
        int calls = 0;
        bool preference = false;
        buyer.willAcceptItem = offered => { calls++; Check(ReferenceEquals(actual, offered), "AUDIT buyer sees offered reference"); return preference; };
        Check(!buyer.IsClientBuyingThisItem(actual, false) && calls == 1, "AUDIT listed preference veto applies exactly once");
        buyer.clientBlackIdList.Add(actual.identifier);
        calls = 0;
        preference = true;
        Check(buyer.IsClientRefusingItem(actual, false) && !buyer.IsClientBuyingThisItem(actual, false) && calls == 0,
            "AUDIT native blacklist veto precedes listed order and skips third-party preference");
        buyer.clientBlackIdList.Clear();
        preference = false;
        var buy = AccessTools.Method(typeof(StoreClient), "IsClientBuyingThisItem", new[] { typeof(GameItem), typeof(bool) });
        AuditWithPatchRemoved(buy, "Prefix", true, () => {
            calls = 0;
            Check(buyer.IsClientBuyingThisItem(actual, false) && calls == 0, "AUDIT original listed ID early return bypasses preference");
            buyer.clientBuyingIdList.Clear();
            preference = true;
            Check(buyer.IsClientBuyingThisItem(actual, false) && calls == 1, "AUDIT original fallback consults preference once");
            // This is exactly what a naive positive-result Postfix would do.
            bool duplicate = buyer.willAcceptItem(actual);
            Check(duplicate && calls == 2, "AUDIT second evaluation of a positive fallback duplicates a third-party callback");
        });

        preference = true;
        foreach (bool beforeMod in new[] { true, false })
        {
            var veto = new Harmony("test.audit.buyer.veto");
            var method = new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditForeignVeto));
            if (beforeMod) method.before = new[] { Owner };
            else method.after = new[] { Owner };
            try
            {
                veto.Patch(buy, prefix: method);
                auditForeignVetoes = 0;
                bool accepted = buyer.IsClientBuyingThisItem(actual, false);
                Check(accepted != beforeMod && auditForeignVetoes == (beforeMod ? 1 : 0),
                    "AUDIT third-party veto " + (beforeMod ? "before" : "after") + " MOD Prefix: veto calls=" + auditForeignVetoes + " bought=" + accepted);
            }
            finally { veto.UnpatchAll(veto.Id); }
        }
        buyer.clientBuyingIdList.Add("foreign_order");
        calls = 0;
        Check(!buyer.IsClientBuyingThisItem(actual, false) && calls == 0,
            "AUDIT production buyer refuses out-of-order item without invoking foreign preference");
        buyer.clientBuyingIdList.Clear();
        AuditWithPatchRemoved(buy, "Prefix", true, () => AuditBuyerPostfix(buy, actual));
        AuditWithPatchRemoved(buy, "Prefix", true, () => AuditBuyerBranchesLive(buy, actual));
        var bag = StandIn<GameGridInventory>();
        var saleShelf = new List<GameItem>();
        AccessTools.Field(typeof(GameGridInventory), "items").SetValue(bag, saleShelf);
        var shop = StandIn<EmporiumEntry>();
        AccessTools.Field(typeof(EmporiumEntry), "<soldElement>k__BackingField").SetValue(shop, bag);
        shopSlot.SetValue(null, shop);
        var player = PlayerStore.Instance;
        var holder = StandIn<StoreClientInstance>();
        AccessTools.Field(typeof(StoreClientInstance), "storeClient").SetValue(holder, buyer);
        player.currentClientInstance = holder;
        player.secData = new SecData();
        var skip = new HarmonyMethod(typeof(WaterQualityChecks), nameof(SkipRendering));
        scene.Patch(AccessTools.Method(typeof(StoreReputation), "OnItemTraded"), prefix: skip);
        scene.Patch(AccessTools.Method(typeof(RunStats), "OnItemSold"), prefix: skip);
        scene.Patch(AccessTools.Method(typeof(PixelElement), "SetRenderingParent"), prefix: skip);
        scene.Patch(AccessTools.Method(typeof(GameGridInventory), "Validate"), prefix: skip);
        scene.Patch(AccessTools.Method(typeof(GameItem), "GetNegociatedValue"),
            postfix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditForeignPrice)));
        actual.unitValue = 100;
        buyer.useClientBudget = true;
        buyer.OverrideBudget(103);
        int received = -1, onBought = 0;
        buyer.onItemBought = (offered, price) => { if (ReferenceEquals(actual, offered)) { received = price; onBought++; } };
        long quote = actual.GetNegociatedValue();
        player.playerCash = 1000;
        player.SellItem(actual);
        var receipt = player.soldItemsTracker.Single();
        Check(quote == 117 && received == 103 && onBought == 1 && buyer.GetBudget() == 0 && player.playerCash == 1103 &&
            !GeneralHelper.IsItemOwned(actual) && receipt.soldPrice == 103 && saleShelf.Count == 1 && ReferenceEquals(actual, saleShelf[0]),
            "AUDIT native SellItem: foreign quote 117, budget/receipt 103, cash 1000 -> 1103, one buyer callback and one sold dose");
        scene.Patch(AccessTools.Method(typeof(SoldItem), "GetGameItem"), prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(ObserveAuditReceipt)));
        auditReceiptCalls = auditDirectoryCalls = 0;
        Check(ReferenceEquals(actual, receipt.GetGameItem()) && ReferenceEquals(actual, receipt.GetGameItem()) &&
            auditDirectoryCalls == 0 && auditReceiptCalls == 2, "AUDIT two sold-item lookups return the same reference with zero directory calls");
        AuditWithPatchRemoved(buy, "Prefix", true, () => {
            var branch = new Harmony("test.audit.items.buyer.settlement");
            try
            {
                branch.Patch(buy, transpiler: new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditBuyerBranches)));
                var second = NewItem("salve");
                second.uniqueId = 414;
                GeneralHelper.SetItemOwned(second);
                second.unitValue = 100;
                buyer.clientBuyingIdList.Add(second.identifier);
                buyer.willAcceptItem = offered => ReferenceEquals(offered, second);
                buyer.OverrideBudget(103);
                received = onBought = 0;
                buyer.onItemBought = (dose,price) => { if (ReferenceEquals(dose,second)) {received = price; onBought++;} };
                Check(buyer.IsClientBuyingThisItem(second, false) && buyer.willAcceptItem(second) && second.GetNegociatedValue() == 117,
                    "AUDIT branch candidate enabled inside real dialogue/quote/settlement");
                player.SellItem(second);
                var settled = player.soldItemsTracker.Single(r => r.itemUniqueId == 414);
                Check(settled.soldPrice == 103 && player.playerCash == 1206 && buyer.GetBudget() == 0 &&
                    received == 103 && onBought == 1 && ReferenceEquals(settled.GetGameItem(), second),
                    "AUDIT branch candidate 117 quote/103 cash and receipt/one transfer during native settlement");
            }
            finally { branch.UnpatchAll(branch.Id); }
        });
    }

    private static void AuditBuyerBranchesLive(MethodInfo buy, GameItem item)
    {
        var branch = new Harmony("test.audit.items.buyer.branches");
        try
        {
            branch.Patch(buy, transpiler: new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditBuyerBranches)));
            var buyer = new StoreClient();
            item.SetGameItemType("MEDICAL");
            bool allow = true;
            int calls = 0;
            buyer.willAcceptItem = offered => { calls++; return ReferenceEquals(item, offered) && allow; };
            foreach (var order in new[] { "id", "MEDICAL", "ALL_TYPE", "ALL_TYPE_EXCEPT_CONTRABAND", "none", "other" })
            {
                buyer.clientBuyingIdList.Clear();
                buyer.clientBuyingTagList.Clear();
                if (order == "id" || order == "other") buyer.clientBuyingIdList.Add(order == "id" ? item.identifier : "unrelated");
                else if (order != "none") buyer.clientBuyingTagList.Add(order);
                foreach (var accepted in new[] { false, true })
                {
                    allow = accepted;
                    calls = auditListedPaths = auditFallbackPaths = 0;
                    bool result = buyer.IsClientBuyingThisItem(item, false);
                    int expected = order == "other" ? 0 : 1;
                    bool listed = order != "none" && order != "other";
                    Check(result == (accepted && order != "other") && calls == expected &&
                        auditListedPaths == (listed ? 1 : 0) && auditFallbackPaths == (listed ? 0 : 1),
                        "AUDIT branch candidate " + order + " accepted=" + result + " preference calls=" + calls);
                    calls = 0;
                    Check(buyer.willAcceptItem(item) == result && calls == expected, "AUDIT branch candidate dialogue agrees for " + order);
                }
            }
            buyer.clientBuyingIdList.Clear();
            buyer.willAcceptItem = offered => { calls++; buyer.clientBuyingIdList.Add(offered.identifier); return true; };
            calls = 0;
            Check(buyer.IsClientBuyingThisItem(item, false) && calls == 1, "AUDIT branch candidate native fallback updates order and runs once");
            buyer.clientBlackIdList.Add(item.identifier);
            calls = 0;
            Check(!buyer.IsClientBuyingThisItem(item, false) && calls == 0, "AUDIT branch candidate preserves native blacklist");
            buyer.clientBlackIdList.Clear();
            foreach (bool first in new[] { true, false })
            {
                foreach (bool prefix in new[] { true, false })
                {
                    var veto = new Harmony("test.audit.buyer.veto");
                    var deny = new HarmonyMethod(typeof(WaterQualityChecks), prefix ? nameof(AuditForeignVeto) : nameof(AuditForeignPostfixVeto));
                    if (first) deny.before = new[] { branch.Id };
                    else deny.after = new[] { branch.Id };
                    try
                    {
                        veto.Patch(buy, prefix: prefix ? deny : null, postfix: prefix ? null : deny);
                        auditForeignVetoes = calls = 0;
                        Check(!buyer.IsClientBuyingThisItem(item, false) && auditForeignVetoes == 1 && calls == (prefix ? 0 : 1),
                            "AUDIT branch candidate preserves foreign veto " + (prefix ? "Prefix" : "Postfix") + " first=" + first);
                    }
                    finally { veto.UnpatchAll(veto.Id); }
                }
            }
            var original = PatchProcessor.GetOriginalInstructions(buy);
            original.Insert(0, new CodeInstruction(OpCodes.Ldc_I4_1));
            original.Insert(1, new CodeInstruction(OpCodes.Pop));
            bool refusedShape = false;
            try { AuditBuyerBranches(original).ToList(); }
            catch (InvalidOperationException) { refusedShape = true; }
            Check(refusedShape, "AUDIT branch candidate rejects a foreign inert ldc.i4.1/pop before native acceptance");
            AuditNativeDrugCustomers(branch, true);
        }
        finally { branch.UnpatchAll(branch.Id); }
        AuditCompetingBuyerBranches(buy, item);
    }

    private static void AuditCompetingBuyerBranches(MethodInfo buy, GameItem item)
    {
        var client = new StoreClient();
        client.clientBuyingTagList.Add("ALL_TYPE");
        client.willAcceptItem = _ => true;
        var other = new Harmony("test.audit.buyer.foreign.rule");
        var branch = new Harmony("test.audit.items.buyer.branches");
        try
        {
            other.Patch(buy, transpiler: new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditForeignOrderRule)));
            item.EnableTag("FOREIGN_REFUSE");
            Check(!client.IsClientBuyingThisItem(item, false), "AUDIT foreign ALL_TYPE refusal works standalone on an owned salve");
            item.DisableTag("FOREIGN_REFUSE");
            Check(client.IsClientBuyingThisItem(item, false), "AUDIT foreign ALL_TYPE allows eligible owned salve");
            foreach (bool first in new[] { true, false })
            {
                var method = new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditBuyerBranches));
                if (first) method.before = new[] { other.Id };
                else method.after = new[] { other.Id };
                bool incompatible = false;
                try { branch.Patch(buy, transpiler: method); }
                catch (Exception error)
                {
                    while (error.InnerException != null) error = error.InnerException;
                    incompatible = error is InvalidOperationException && error.Message.Contains(first ? "Competing order patch" : "Changed buyer acceptance");
                }
                finally { branch.UnpatchAll(branch.Id); }
                Check(incompatible, "AUDIT two live buyer transpilers cannot install together; candidate first=" + first);
            }
        }
        finally { other.UnpatchAll(other.Id); }
        AuditCompetingTail(buy, item);
    }

    private static void AuditCompetingTail(MethodInfo buy, GameItem item)
    {
        var client = new StoreClient();
        client.clientBuyingTagList.Add("ALL_TYPE");
        int calls = 0;
        client.willAcceptItem = dose => { calls++; return ReferenceEquals(item, dose); };
        var other = new Harmony("test.audit.buyer.foreign.rule");
        var branch = new Harmony("test.audit.items.buyer.tail");
        try
        {
            other.Patch(buy, transpiler: new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditForeignOrderRule)));
            foreach (bool first in new[] { false, true })
            {
                var method = new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditBuyerTail));
                if (first) method.before = new[] { other.Id };
                else method.after = new[] { other.Id };
                try
                {
                    bool conflict = false;
                    try { branch.Patch(buy, transpiler: method); }
                    catch (Exception error)
                    {
                        while (error.InnerException != null) error = error.InnerException;
                        conflict = error is InvalidOperationException && error.Message.Contains("Competing order patch");
                    }
                    if (first) Check(conflict, "AUDIT local-tail candidate first prevents competing ALL_TYPE/true/ret target installation");
                    else
                    {
                        Check(!conflict, "AUDIT local-tail candidate installs after foreign ALL_TYPE restriction");
                        item.EnableTag("FOREIGN_REFUSE");
                        calls = 0;
                        Check(!client.IsClientBuyingThisItem(item, false) && calls == 0, "AUDIT local-tail after foreign owner preserves refusal without evaluating the preference");
                        item.DisableTag("FOREIGN_REFUSE");
                        Check(client.IsClientBuyingThisItem(item, false) && calls == 1, "AUDIT local-tail after foreign owner consults preference once on acceptance");
                        client.clientBuyingTagList.Clear();
                        client.willAcceptItem = dose => { calls++; client.clientBuyingIdList.Add(dose.identifier); return true; };
                        calls = 0;
                        Check(client.IsClientBuyingThisItem(item, false) && calls == 1, "AUDIT local-tail remembers actual fallback despite mutated order");
                    }
                }
                finally { branch.UnpatchAll(branch.Id); }
            }
        }
        finally { other.UnpatchAll(other.Id); }
    }

    private static void AuditNativeDrugCustomers(Harmony owner, bool branch)
    {
        GameItem MakeDose(string id, string ingredient, bool substance, int active)
        {
            var dose = NewItem(id);
            GeneralHelper.SetItemOwned(dose);
            if (substance) dose.SetGameItemType("SUBSTANCE");
            dose.EnableTag("CHEM_ITEM_TAG");
            ChemicalHelper.SetChemContentUL(dose, ingredient, active);
            ChemicalHelper.SetChemContentUL(dose, "starch", 1000 - active);
            ChemicalProductHelper.InitChemicalProduct(dose, ingredient);
            return dose;
        }
        var pink = MakeDose("pink_injector", "pe_oxymo", true, 500);
        var medical = MakeDose("large_purple_injector", "pe_immunivax", false, 950);
        var native = typeof(StoreClientListTierSubstance).GetNestedType("<>c", BindingFlags.NonPublic);
        foreach (var spec in new[] { ("desperateAddict","<CreateDesperateAddict>b__3_1",true),
            ("wornOutSpacer","<CreateWornOutSpacer>b__7_1",false), ("upperLevelHedonist","<CreateUpperLevelHedonist>b__11_1",false) })
        {
            var visitor = new StoreClient { identifier = spec.Item1 };
            var method = AccessTools.Method(native, spec.Item2);
            owner.Patch(method, prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditCountNativePreference)));
            visitor.willAcceptItem = (Func<GameItem,bool>)Delegate.CreateDelegate(typeof(Func<GameItem,bool>), AccessTools.Field(native, "<>9").GetValue(null), method);
            auditNativePreferences = 0;
            Check(visitor.IsClientBuyingThisItem(pink, false) == spec.Item3 && auditNativePreferences == 1,
                "AUDIT buyer " + (branch ? "branches " : "Postfix ") + spec.Item1 + " calls native preference once for a 50% substance");
            auditNativePreferences = 0;
            Check(!visitor.IsClientBuyingThisItem(medical, false) && auditNativePreferences == (branch ? 0 : 1),
                "AUDIT buyer " + (branch ? "branches " : "Postfix ") + spec.Item1 + " rejects 95% medical; calls=" + auditNativePreferences);
        }
    }

    private static void AuditBuyerPostfix(MethodInfo buy, GameItem item)
    {
        var candidate = new Harmony("test.audit.items.buyer.postfix");
        try
        {
            candidate.Patch(buy, postfix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditBuyerCandidate)));
            var client = new StoreClient();
            int calls = 0;
            bool decision = false;
            client.willAcceptItem = dose => { calls++; return ReferenceEquals(dose, item) && decision; };
            item.SetGameItemType("MEDICAL");
            foreach (string order in new[] { "id", "MEDICAL", "ALL_TYPE", "ALL_TYPE_EXCEPT_CONTRABAND", "none" })
            {
                client.clientBuyingIdList.Clear();
                client.clientBuyingTagList.Clear();
                if (order == "id") client.clientBuyingIdList.Add(item.identifier);
                else if (order != "none") client.clientBuyingTagList.Add(order);
                foreach (bool value in new[] { false, true })
                {
                    calls = 0;
                    decision = value;
                    Check(client.IsClientBuyingThisItem(item, false) == value && calls == 1,
                        "AUDIT buyer Postfix candidate order=" + order + " preference=" + value + " calls=1");
                }
            }
            client.clientBuyingIdList.Add(item.identifier);
            client.clientBlackIdList.Add(item.identifier);
            calls = 0;
            Check(!client.IsClientBuyingThisItem(item, false) && calls == 0, "AUDIT buyer Postfix preserves native blacklist and zero calls");
            client.clientBlackIdList.Clear();
            foreach (bool first in new[] { true, false })
            {
                var veto = new Harmony("test.audit.buyer.veto");
                var method = new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditForeignVeto));
                if (first) method.before = new[] { candidate.Id };
                else method.after = new[] { candidate.Id };
                try
                {
                    veto.Patch(buy, prefix: method);
                    auditForeignVetoes = calls = 0;
                    Check(!client.IsClientBuyingThisItem(item, false) && calls == 0 && auditForeignVetoes == 1,
                        "AUDIT buyer Postfix preserves foreign Prefix veto " + (first ? "before" : "after") + " owner");
                }
                finally { veto.UnpatchAll(veto.Id); }
                var post = new Harmony("test.audit.buyer.postfix.veto");
                var deny = new HarmonyMethod(typeof(WaterQualityChecks), nameof(AuditForeignPostfixVeto));
                if (first) deny.before = new[] { candidate.Id };
                else deny.after = new[] { candidate.Id };
                try
                {
                    post.Patch(buy, postfix: deny);
                    auditForeignVetoes = calls = 0;
                    Check(!client.IsClientBuyingThisItem(item, false) && auditForeignVetoes == 1 && calls == (first ? 0 : 1),
                        "AUDIT buyer Postfix preserves foreign Postfix veto " + (first ? "before" : "after") + " candidate; preference calls=" + calls);
                }
                finally { post.UnpatchAll(post.Id); }
            }

            AuditNativeDrugCustomers(candidate, false);
            client.clientBuyingIdList.Clear();
            client.clientBuyingIdList.Add("foreign_order");
            calls = 0;
            Check(!client.IsClientBuyingThisItem(item, false) && calls == 1,
                "AUDIT buyer Postfix mismatch ultimately refuses; unlike production Prefix, native fallback already called foreign preference");
            client.clientBuyingIdList.Clear();
            client.willAcceptItem = dose => { calls++; client.clientBuyingIdList.Add(dose.identifier); return true; };
            calls = 0;
            Check(client.IsClientBuyingThisItem(item, false) && calls == 2,
                "AUDIT buyer Postfix counterexample: native fallback mutates order; Postfix mistakes it for early acceptance and calls twice");
        }
        finally { candidate.UnpatchAll(candidate.Id); }
    }
}
