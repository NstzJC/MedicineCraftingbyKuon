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
    private static readonly List<string> supplyOffers = new List<string>();
    private static int supplyFirstIndex, supplyDraws;

    private static bool ChooseSupplyIndex(int __0, int __1, ref int __result)
    {
        if (__0 != 0) throw new InvalidOperationException("Unexpected supplier draw bounds");
        __result = supplyDraws++ == 0 ? Math.Min(supplyFirstIndex, __1) : __1;
        return false;
    }

    private static bool CaptureSupplyOffer(string __0)
    {
        supplyOffers.Add(__0);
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
            AuditSmuggler(mod, owner, scene);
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

    private static void AuditSmuggler(Assembly mod, Harmony owner, Harmony scene)
    {
        var type = mod.GetType(ModId + ".SmugglerChipStock", true);
        var action = (MethodInfo)AccessTools.Method(type, "TargetMethod").Invoke(null, null);
        var originalPool = (string[])AccessTools.Field(typeof(StoreClientListSupplier), "HYPERTECH_SMUGGLER_STOCK").GetValue(null);
        var snapshot = originalPool.ToArray();
        var onlyOnce = (HashSet<string>)AccessTools.Field(typeof(StoreClientListSupplier), "HYPERTECH_SMUGGLER_ONE_PER_VISIT").GetValue(null);
        var compilerObject = AccessTools.Field(action.DeclaringType, "<>9").GetValue(null);
        scene.Patch(AccessTools.Method(typeof(RNG), "GetRandomInt", new[] { typeof(int), typeof(int) }),
            prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(ChooseSupplyIndex)));
        var add = AccessTools.Method(typeof(PlayerStore), "AddDirectSellingItemToTable",
            new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(int) });
        scene.Patch(add, prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(CaptureSupplyOffer)));
        string[] Run(int initial)
        {
            supplyFirstIndex = initial;
            supplyDraws = 0;
            supplyOffers.Clear();
            action.Invoke(compilerObject, null);
            if (supplyDraws != 5 || supplyOffers.Count != 5 || supplyOffers.Where(onlyOnce.Contains).GroupBy(x => x).Any(g => g.Count() > 1))
                throw new Exception("Supplier draw count, hand-off count or one-per-visit contract changed");
            return supplyOffers.ToArray();
        }
        Check(!snapshot.Contains(SupplyChipId), "Supply baseline pool excludes the MOD chip");
        var on = Enumerable.Range(0, snapshot.Length + 1).Select(i => Run(i)[0]).ToArray();
        Check(on.SequenceEqual(snapshot.Concat(new[] { SupplyChipId })) && Run(snapshot.Length).All(id => id == SupplyChipId),
            "Patched supplier enumerates every original pool slot plus one chip slot; the chip may repeat on all five draws");
        owner.Unpatch(action, HarmonyPatchType.Transpiler, Owner);
        try
        {
            var off = Enumerable.Range(0, snapshot.Length).Select(i => Run(i)[0]).ToArray();
            Check(off.SequenceEqual(snapshot) && !Run(snapshot.Length).Contains(SupplyChipId) && originalPool.SequenceEqual(snapshot),
                "Ablating the stock transpiler removes the chip and retains the vanilla pool, five draws and one-per-visit limits");
            Console.WriteLine("AUDIT SUPPLY first-draw chip slots: baseline 0/" + snapshot.Length + ", patched 1/" + on.Length);
        }
        finally { owner.Patch(action, transpiler: new HarmonyMethod(type, "Transpiler")); }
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
        bool historical;
        using (var sha = System.Security.Cryptography.SHA256.Create())
        using (var dll = System.IO.File.OpenRead(mod.Location))
            historical = BitConverter.ToString(sha.ComputeHash(dll)).Replace("-", "") ==
                "FA4377CABD49F9F0E4DC1E1ED91CC5BDD21D686767A0330B5FB8C5EFDAF977A6";
        if (!historical)
        {
            var installedSubtitle = native.subtitleProvider;
            apply.Invoke(null, new object[] { native });
            Check(ReferenceEquals(native.subtitleProvider, installedSubtitle) && ReferenceEquals(native.titleProvider, nextTitle) &&
                native.iconKey == "later icon", "Repeated refresh leaves the same delegate instance and later external writes intact");
        }
        restore.Invoke(null, null);
        Console.WriteLine("AUDIT SUPPLY tier I restore | prior group=" + native.subtitle + " | later title retained=" +
            (native.titleProvider == nextTitle) + " | later icon retained=" + (native.iconKey == "later icon") +
            " | recommended restored=" + native.recommended);
        if (historical)
            Check(native.subtitle == "Referral" && native.titleProvider == null && native.iconKey == null && !native.recommended,
                "Historical release overwrites later display fields during the shared upgrade rollback");
        else
        {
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
        }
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
        List<string> ModuleRows(string id)
        {
            var machine = NewItem(id);
            machine.ModifyTag(ModuleHelper.IS_RECEIVING_BONUS_FROM_MODULE_BOOL, t => t.Enable().SetBool(true), false);
            machine.ModifyTag(key, t => t.Enable().SetInt(25), false);
            var builder = new RichTextBuilder(200);
            bonus.Invoke(null, new object[] { builder, machine, null, null, null });
            return SupplyTooltipText(builder);
        }
        var effect = (string)AccessTools.Method(mod.GetType(ModId + ".Centrifuge"), "ModuleEffect").Invoke(null, new object[] { key, 25 });
        var with = ModuleRows("PE_centrifuge");
        var sentinel = ModuleRows("foreign_machine");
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
            Check(values.Length == 8 && supplyVisibleOptions.Distinct().Count() == 4,
                "Four current choices and four legacy aliases map to four localized options without rewriting the stored value");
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
