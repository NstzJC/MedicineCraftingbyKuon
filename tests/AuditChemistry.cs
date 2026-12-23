using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

public static partial class WaterQualityChecks
{
    private static readonly string[] chemicalStages = {
        "HandleMicrobeHeat", "HandleDreamCapExtractDegradation", "HandleNightmareCapExtractDegradation",
        "HandleProteinPrecipitation", "HandleMethylolHeatReaction"
    };

    private static readonly List<string> stepTrace = new List<string>();
    private static void TraceChemistry(MethodBase __originalMethod) => stepTrace.Add(__originalMethod.Name);

    private static int LiquidAmount(GameItem bottle, string ingredient) =>
        bottle.GetTagReadonly(Liquid.GetCurrentPartFromId(ingredient)).GetInt();

    private static int nextAuditBottleId = 8000;
    private static GameItem AuditBottle(double temperature, params (string id, int amount)[] contents)
    {
        var bottle = NewItem("test_audit_bottle");
        bottle.uniqueId = nextAuditBottleId++;
        bottle.EnableTag("LIQUID_CONTAINER_TAG");
        bottle.ModifyTag("LIQUID_CONTAINER_CAPACITY", t => t.Enable().SetInt(20000));
        bottle.ModifyTag("CONTAINER_TEMP_TAG", t => t.Enable().SetDouble(temperature));
        foreach (var ingredient in contents) ChemicalHelper.SetChemContentUL(bottle, ingredient.id, ingredient.amount);
        return bottle;
    }

    // Remove precisely this release's patches; keep the foreign owner and restore original ordering metadata.
    private static void AblateChemicalTarget(MethodBase target, Action measure)
    {
        var owner = new Harmony(Owner);
        var patches = Harmony.GetPatchInfo(target);
        var before = patches.Prefixes.Where(p => p.owner == Owner).ToArray();
        var after = patches.Postfixes.Where(p => p.owner == Owner).ToArray();
        if (before.Length + after.Length == 0) throw new InvalidOperationException("Missing ablation target " + target);
        HarmonyMethod Restore(Patch p) => new HarmonyMethod(p.PatchMethod, p.priority, p.before, p.after);
        foreach (var p in before.Concat(after)) owner.Unpatch(target, p.PatchMethod);
        try { measure(); }
        finally
        {
            foreach (var p in before) owner.Patch(target, prefix: Restore(p));
            foreach (var p in after) owner.Patch(target, postfix: Restore(p));
        }
    }

    private static void AuditChemistry()
    {
        var probe = new Harmony("audit.medicine.chemical.observer");
        var oldDrag = ItemMouseDragHandler.current;
        try
        {
            ItemMouseDragHandler.current = StandIn<ItemMouseDragHandler>();
            probe.Patch(AccessTools.Method(typeof(SpriteHelper), "UpdateWaterContainerSprite"),
                prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(SkipRendering)));
            var trace = new HarmonyMethod(typeof(WaterQualityChecks), nameof(TraceChemistry));
            foreach (var stage in chemicalStages.Concat(new[] { "HandleAmbientTempDrop", "HandleTemperatureReaction" }))
                probe.Patch(AccessTools.Method(typeof(ChemicalHelper), stage), prefix: trace);
            foreach (var stage in new[] { "OnLiquidChanged", "OnLiquidContainerPourOutOf" })
                probe.Patch(AccessTools.Method(typeof(WaterFeatureHelper), stage), prefix: trace);
            AuditChemicalSteps();
            AuditGelAndNaloxgone(probe);
            AuditStagedReactionCandidate();
            WithChemistryDirectory(AuditTimedBatches);
            WithChemistryDirectory(AuditReactionYields);
            WithChemistryDirectory(AuditLiquidBoundaries);
            WithChemistryDirectory(AuditChemistryConflicts);
            WithChemistryDirectory(AuditDerivedLiquids);
            AuditNightlyChemistry(probe);
            WithChemistryDirectory(AuditFinisherBoundaries);
        }
        finally
        {
            probe.UnpatchAll(probe.Id);
            ItemMouseDragHandler.current = oldDrag;
            stepTrace.Clear();
        }
    }

    private static bool AllocateChemistryItem(string __0, ref GameItem __result)
    {
        __result = NewItem(__0);
        return false;
    }

    private static bool SetChemistrySprite(GameItem __instance, string __0, string __1, ref GameItem __result)
    {
        __result = __instance.SetSprite(__0, __1);
        return false;
    }

    public static string AuditProfileRoot;

    private static void AuditReactionYields()
    {
        const string key = "reaction_yield";
        var config = ModConfig.Find(ModId);
        void Set<T>(string name, T value) => AccessTools.Method(typeof(ConfigEntry<T>), "ApplyValue")
            .Invoke(config.Get(name), new object[] { value });
        void Tick(GameItem bottle) => TemperatureReaction.Invoke(null, new object[] { bottle });
        void First(int temp, string product, int normal, int rate, params (string id, int amount)[] ingredients)
        {
            var bottle = AuditBottle(temp, ingredients);
            Tick(bottle);
            Check(LiquidAmount(bottle, product) == normal * rate / 100,
                "Yield " + rate + "% " + product + " first tick " + LiquidAmount(bottle, product));
        }
        try
        {
            foreach (int rate in new[] { 10, 100, 150, 300 })
            {
                Set(key, rate);
                First(40, "pe_antibiotic", 200, rate, ("nightmare_extract", 2000), ("microbe", 2000));
                First(55, "pe_oxymo", 200, rate, ("dream_cap_extract", 1000), ("acid", 1000));
                First(55, "pe_naloxgone", 200, rate, ("dream_cap_extract", 1000), ("plant_matter", 1000), ("base", 2000));
                First(110, "pe_salve", 100, rate, ("pe_antibiotic", 1000), ("plant_matter", 2000));
                First(150, "pe_immunivax", 200, rate, ("caffeine", 2000), ("methylol", 1000), ("pe_antibiotic", 1000));
                First(25, "synaprest", 200, rate, ("microbe", 1000), ("fanta", 1000), ("nightmare_extract", 1000), ("pe_immunivax", 1000));
                First(80, "pe_biogel", 100, rate, ("pe_active_gel", 1000), ("pe_antibiotic", 1000));
                First(150, "pe_active_gel", 100, rate, ("pe_active_gel_mash", 4000), ("stabilizing_agent", 8000));
            }
            var full = AuditBottle(55, ("dream_cap_extract", 1000), ("plant_matter", 1000), ("base", 2000), ("pe_naloxgone", 400));
            full.ModifyTag("LIQUID_CONTAINER_CAPACITY", t => t.Enable().SetInt(4450));
            Tick(full);
            Check(LiquidAmount(full, "pe_naloxgone") == 650 && LiquidAmount(full, "dream_cap_extract") == 900 &&
                WaterHelper.GetTotalVolume(full) == 4450, "300% uses 50 free plus 200 released and discards the excess");
            for (int tick = 1; tick < 10; tick++) Tick(full);
            Check(LiquidAmount(full, "pe_naloxgone") == 2450 && LiquidAmount(full, "base") == 2000 &&
                LiquidAmount(full, "plant_matter") == 0 && LiquidAmount(full, "dream_cap_extract") == 0,
                "A full bottle still completes in ten ticks without displacing catalyst or old product");
            var gel = AuditBottle(150, ("pe_active_gel_mash", 4000), ("stabilizing_agent", 8000));
            gel.ModifyTag("LIQUID_CONTAINER_CAPACITY", t => t.Enable().SetInt(12060));
            Tick(gel);
            Check(LiquidAmount(gel, "pe_active_gel") == 160 && LiquidAmount(gel, "physical_contaminant") == 100 &&
                LiquidAmount(gel, "stabilizing_agent") == 8000 && LiquidAmount(gel, "pe_active_gel_mash") == 3800,
                "Gel reserves the unscaled impurity volume before losing excess yield");
            Set(key + "_pe_active_gel_follow", false);
            Set(key + "_pe_active_gel", 120);
            Set(key, 150);
            First(150, "pe_active_gel", 100, 120, ("pe_active_gel_mash", 4000), ("stabilizing_agent", 8000));
            First(80, "pe_biogel", 100, 150, ("pe_active_gel", 1000), ("pe_antibiotic", 1000));
            Set(key + "_pe_active_gel_follow", true);
            First(150, "pe_active_gel", 100, 150, ("pe_active_gel_mash", 4000), ("stabilizing_agent", 8000));
            Set(key, 37);
            var tiny = AuditBottle(80, ("pe_active_gel", 101), ("pe_antibiotic", 101));
            for (int i = 0; i < 20; i++)
            {
                Tick(tiny);
                if (i != 9) continue;
                var nodes = SaveManager.EncodeNodes(tiny);
                foreach (var node in nodes) { node.OnBeforeSerialize(); node.OnAfterDeserialize(); }
                tiny = SaveManager.DecodeNodes(nodes);
            }
            Check(LiquidAmount(tiny, "pe_biogel") == 74 && LiquidAmount(tiny, "pe_antibiotic") == 0 &&
                LiquidAmount(tiny, "pe_active_gel") == 0, "37% of 202 uL rounds down only once across 20 ticks and reload");
        }
        finally
        {
            Set(key, 100);
            Set(key + "_pe_active_gel_follow", true);
            Set(key + "_pe_active_gel", 100);
        }
    }

    private static void AuditTimedBatches()
    {
        void Heat(GameItem bottle) => TemperatureReaction.Invoke(null, new object[] { bottle });
        void Batch(GameItem bottle, int ticks, string tag, string product, int total, string input, int consumed, int surplus)
        {
            double temp = bottle.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble();
            for (int i = 1; i <= ticks; i++)
            {
                Heat(bottle);
                int expected = total * i / ticks;
                Check(LiquidAmount(bottle, product) == expected && LiquidAmount(bottle, input) == surplus + consumed - consumed * i / ticks &&
                    bottle.IsTag(tag) == (i < ticks), product + " tick " + i + " expected " + expected + " got " + LiquidAmount(bottle, product) +
                    ", reagent " + LiquidAmount(bottle, input));
                if (i != ticks / 2) continue;
                var nodes = SaveManager.EncodeNodes(bottle);
                foreach (var node in nodes) { node.OnBeforeSerialize(); node.OnAfterDeserialize(); }
                bottle = SaveManager.DecodeNodes(nodes);
                if (temp > 25)
                {
                    bottle.ModifyTag("CONTAINER_TEMP_TAG", t => t.Enable().SetDouble(25));
                    Heat(bottle);
                    Check(LiquidAmount(bottle, product) == expected, product + " pauses below range after reload");
                    bottle.ModifyTag("CONTAINER_TEMP_TAG", t => t.Enable().SetDouble(temp));
                }
            }
            Heat(bottle);
            Check(LiquidAmount(bottle, product) == total, product + " no duplicate yield");
        }
        Batch(AuditBottle(55, ("dream_cap_extract", 1000), ("plant_matter", 1200), ("base", 2000)),
            10, "PE_NALOXGONE_BATCH_V1", "pe_naloxgone", 2000, "plant_matter", 1000, 200);
        Batch(AuditBottle(25, ("microbe", 1000), ("fanta", 1000), ("pe_immunivax", 1000), ("nightmare_extract", 1000)),
            10, "PE_SYNAPREST_BATCH_V1", "synaprest", 2000, "fanta", 1000, 0);
        Batch(AuditBottle(150, ("pe_active_gel_mash", 50000), ("stabilizing_agent", 100000)),
            20, "PE_GEL_MASH_BATCH_V1", "pe_active_gel", 25000, "pe_active_gel_mash", 50000, 0);
        Batch(AuditBottle(80, ("pe_active_gel", 6000), ("pe_antibiotic", 5000)),
            20, "PE_BLUEBLOOD_BATCH_V1", "pe_biogel", 10000, "pe_active_gel", 5000, 1000);
    }

    private static void AuditGelAndNaloxgone(Harmony probe)
    {
        void Heat(GameItem bottle) => TemperatureReaction.Invoke(null, new object[] { bottle });
        foreach (var temp in new[] { 139, 140, 160, 161 })
        {
            var bottle = AuditBottle(temp, ("pe_active_gel_mash", 50000), ("stabilizing_agent", 100000));
            Heat(bottle);
            int half = temp == 140 || temp == 160 ? 1250 : 0;
            Check(LiquidAmount(bottle, "pe_active_gel") == half && LiquidAmount(bottle, "physical_contaminant") == half &&
                LiquidAmount(bottle, "pe_active_gel_mash") == 50000 - 2 * half && LiquidAmount(bottle, "stabilizing_agent") == 100000,
                "Gel mash splits equally and leaves the stabilizer at " + temp);
        }
        var shortMix = AuditBottle(150, ("pe_active_gel_mash", 3), ("stabilizing_agent", 5));
        Heat(shortMix);
        Check(LiquidAmount(shortMix, "pe_active_gel_mash") == 3, "One microlitre below the two-volume stabilizer threshold preserves the mash");
        ChemicalHelper.SetChemContentUL(shortMix, "stabilizing_agent", 6);
        for (int i = 0; i < 20; i++) Heat(shortMix);
        Check(LiquidAmount(shortMix, "pe_active_gel_mash") == 1 && LiquidAmount(shortMix, "pe_active_gel") == 1 &&
            LiquidAmount(shortMix, "physical_contaminant") == 1, "An odd microlitre stays available for another batch");
        foreach (int temp in new[] { 69, 70, 90, 91 })
        {
            var bottle = AuditBottle(temp, ("pe_active_gel", 6000), ("pe_antibiotic", 5000));
            Heat(bottle);
            int pairs = temp == 70 || temp == 90 ? 250 : 0;
            Check(LiquidAmount(bottle, "pe_biogel") == pairs * 2 && LiquidAmount(bottle, "pe_active_gel") == 6000 - pairs &&
                LiquidAmount(bottle, "pe_antibiotic") == 5000 - pairs, "Equal parts form Biogel at " + temp);
        }
        foreach (int temp in new[] { 49, 50, 60, 61 })
        foreach (int alkali in new[] { 1999, 2000 })
        {
            var bottle = AuditBottle(temp, ("dream_cap_extract", 1000), ("plant_matter", 1200), ("base", alkali));
            Heat(bottle);
            int pairs = alkali == 2000 && (temp == 50 || temp == 60) ? 100 : 0;
            Check(LiquidAmount(bottle, "pe_naloxgone") == 2 * pairs && LiquidAmount(bottle, "base") == alkali &&
                LiquidAmount(bottle, "plant_matter") == 1200 - pairs, "Naloxgone base and temperature boundary " + alkali + "/" + temp);
        }

        WithChemistryDirectory(() => AuditBlender(probe));
    }

    private static void AuditBlender(Harmony probe)
    {
        var factory = PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(MachineBlender), "Blender"));
        var setCallback = AccessTools.Method(typeof(MachineryButton), "SetCallback");
        var button = factory.Select((i, n) => new { i, n }).Where(x => x.i.Calls(setCallback))
            .Select(x => (MethodInfo)factory.Take(x.n).Last(i => i.opcode == OpCodes.Ldftn).operand).Single();
        var shared = AccessTools.DeclaredMethod(typeof(MachineBlender), "BlendContents");
        Check(Harmony.GetPatchInfo(shared ?? button)?.Transpilers.Count(p => p.owner == Owner) == 1,
            "The live blender production loop has exactly one release patch");
        var actionType = button.DeclaringType;
        var action = Activator.CreateInstance(actionType, true);
        var slot = StandIn<GameSlotInventory>();
        var grid = StandIn<GameGridInventory>();
        var inputs = new List<GameItem>();
        AccessTools.Field(typeof(GameGridInventory), "items").SetValue(grid, inputs);
        var machine = NewItem("blender");
        GivePourTestHandler((GameItemElement)machine);
        bool Process() => (bool)shared.Invoke(null, new object[] { machine, grid, slot, null });
        AccessTools.Field(actionType, "machine").SetValue(action, machine);
        AccessTools.Field(actionType, "inputGrid").SetValue(action, grid);
        AccessTools.Field(actionType, "containerSlot").SetValue(action, slot);
        var run = (Action)Delegate.CreateDelegate(typeof(Action), action, button);
        var audio = AccessTools.Field(typeof(AudioManager), "mInstance");
        var oldAudio = audio.GetValue(null);
        var overlay = OverlayHandler.current;
        try
        {
            // Keep the native insertion queue, then drive its IEnumerator without a Unity scheduler.
            OverlayHandler.current = null;
            audio.SetValue(null, StandIn<AudioManager>());
            probe.Patch(AccessTools.Method(typeof(AudioManager), "Play2", new[] { typeof(string) }), prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(SkipRendering)));
            foreach (int loss in new[] { 35, 20, 10, 5, 0 })
            {
                blenderLoss = loss;
                if (loss == 20) probe.Patch(AccessTools.Method(typeof(MachineBlender), "GetLoss"),
                    prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(ReadBlenderLoss)));
                foreach (var sample in new[] { ("graft_tilapia_roe", false, 50000), ("graft_tilapia_roe", true, 50000), ("tilapia_skin_graft", false, 20000) })
                {
                    var raw = NewItem(sample.Item1);
                    raw.unitCount = 3;
                    if (sample.Item2) raw.EnableTag("FISH_FERTILIZED_TAG");
                    int yield = sample.Item3 * (100 - loss) / 100;
                    var bottle = AuditBottle(26);
                    bottle.ModifyTag("LIQUID_CONTAINER_CAPACITY", t => t.Enable().SetInt(2 * yield + 1));
                    AccessTools.Field(typeof(GameSlotInventory), "currentItem").SetValue(slot, bottle);
                    inputs.Clear();
                    inputs.Add(raw);
                    run(); run();
                    Check(raw.unitCount == 1 && LiquidAmount(bottle, "pe_active_gel_mash") == 2 * yield &&
                        raw.IsTag("FISH_FERTILIZED_TAG") == sample.Item2, "Native blender keeps the unfitting unit: " + sample + " at loss " + loss);
                    if (shared == null) continue;
                    Check(!Process() && raw.unitCount == 1, "An unfitting fish does not signal automatic success");
                    machine.ModifyTag("BLENDER_AUTO_BLEND_BOOL", t => t.Enable().SetBool(true));
                    foreach (bool flush in new[] { false, true })
                    {
                        raw.unitCount = 3;
                        var empty = AuditBottle(26);
                        empty.ModifyTag("LIQUID_CONTAINER_CAPACITY", t => t.Enable().SetInt(2 * yield + 1));
                        AccessTools.Field(typeof(GameSlotInventory), "currentItem").SetValue(slot, empty);
                        AccessTools.Method(typeof(MachineBlender), "OnItemInserted").Invoke(null, new object[] { machine, grid, slot, raw });
                        Check(raw.unitCount == 3 && WaterHelper.GetTotalVolume(empty) == 0, "Auto-blend defers the newly inserted stack");
                        if (flush) Check((bool)AccessTools.Method(typeof(MachineBlender), "FlushPendingAutoBlend").Invoke(null, new object[] { grid }) &&
                            raw.unitCount == 1, "Early flush processes the queued input");
                        var pending = (System.Collections.IEnumerator)AccessTools.Method(typeof(MachineBlender), "RunPendingAutoBlends").Invoke(null, null);
                        while (pending.MoveNext()) { }
                        Check(raw.unitCount == 1 && LiquidAmount(empty, "pe_active_gel_mash") == 2 * yield,
                            $"Automatic blender {sample} loss={loss} flush={flush} consumes exactly two units");
                    }
                }
            }
            OverlayHandler.current = overlay;
            var current = AccessTools.Field(typeof(GameSlotInventory), "currentItem");
            var roe = NewItem("graft_tilapia_roe");
            roe.unitCount = 2;
            inputs.Clear();
            inputs.Add(roe);
            current.SetValue(slot, null);
            run();
            var full = AuditBottle(26, ("water", 20000));
            current.SetValue(slot, full);
            run();
            Check(roe.unitCount == 2 && WaterHelper.GetTotalVolume(full) == 20000, "Missing and full bottles preserve the input");
            var mixed = AuditBottle(26);
            current.SetValue(slot, mixed);
            var pill = DirectoryMaster.Item("unlicensed_phagimycin_pill", true);
            GivePourTestHandler((GameItemElement)pill);
            int pillVolume = ChemicalHelper.GetTotalVolume(pill);
            inputs.Insert(0, pill);
            if (shared != null) Check(Process(), "Later unfitting roe preserves the earlier native success");
            else run();
            Check(pillVolume > 0 && ((GameItemElement)pill).IsDestroyed() && WaterHelper.GetTotalVolume(mixed) == pillVolume &&
                LiquidAmount(mixed, "pe_active_gel_mash") == 0 && roe.unitCount == 2,
                "Native blendable medicine is processed normally alongside unfitting fish");
        }
        finally { audio.SetValue(null, oldAudio); OverlayHandler.current = overlay; }
    }

    private static void WithChemistryDirectory(Action run)
    {
        var scene = new Harmony("audit.medicine.chemistry.directory");
        var directories = (Dictionary<Type,List<object>>)AccessTools.Property(typeof(DirectoryMaster), "directories").GetValue(null, null);
        bool existed = directories.TryGetValue(typeof(GameItem), out var old);
        var oldOverlay = OverlayHandler.current;
        var player = AccessTools.Field(typeof(PlayerStore), "instance");
        var oldPlayer = player.GetValue(null);
        try
        {
            var active = StandIn<PlayerStore>();
            active.networkUpgrade = new Dictionary<string, NetworkUpgrade>();
            active.savedItemFeatureList = new List<ItemFeature>();
            active.ActivePermits = new List<(string,int)>();
            active.soldItemsTracker = new List<SoldItem>();
            player.SetValue(null, active);
            OverlayHandler.current = StandIn<OverlayHandler>();
            void Before(MethodInfo m, string h) => scene.Patch(m, prefix: new HarmonyMethod(typeof(WaterQualityChecks), h));
            Before(typeof(ItemDirectory).GetMethods(AccessTools.all).Single(m => m.Name == "CreateEmptyItem" && !m.IsGenericMethod), nameof(AllocateChemistryItem));
            Before(AccessTools.Method(typeof(GameItem), "SetSpriteAndShape"), nameof(SetChemistrySprite));
            Before(AccessTools.Method(typeof(OverlayHandler), "UpdateInventoryStateUI"), nameof(SkipRendering));
            var native = StandIn<MedsItemDirectory>();
            var factories = new Dictionary<string,Func<GameItem>>();
            AccessTools.Property(typeof(MedsItemDirectory), "factoryDictionary").SetValue(native, factories, null);
            AccessTools.Method(typeof(MedsItemDirectory), "InitDirectory").Invoke(native, null);
            factories["test_audit_bottle"] = () => AuditBottle(20);
            directories[typeof(GameItem)] = new List<object> { native };
            run();
        }
        finally
        {
            if (existed) directories[typeof(GameItem)] = old;
            else directories.Remove(typeof(GameItem));
            player.SetValue(null, oldPlayer);
            OverlayHandler.current = oldOverlay;
            scene.UnpatchAll(scene.Id);
        }
    }

    private static void AuditChemistryEarly()
    {
        string initial = Locale;
        string targetLocale = WantedLocale == initial ? "zh" : WantedLocale;
        Check(!Ready && earlyGradeLookups == 0, "Early-install control begins without a grade lookup");
        var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == ModId);
        var hooks = new Harmony("audit.medicine.early-water");
        var postfix = new HarmonyMethod(AccessTools.Method(mod.GetType(ModId + ".ReactionBatchContentsChanged"), "Postfix"));
        try
        {
            foreach (string name in new[] { "OnLiquidContainerPourOutOf", "OnLiquidChanged" })
                hooks.Patch(AccessTools.Method(typeof(WaterFeatureHelper), name), postfix: postfix);
            int observedDuringPatching = earlyGradeLookups;
            Ready = true;
            Locale = targetLocale;
            SelectedLocale.Identifier = new UnityEngine.Localization.LocaleIdentifier(targetLocale);
            var cached = (string)AccessTools.Field(typeof(WaterFeatureHelper), "PURE_WATER_DISPLAY").GetValue(null);
            Check(observedDuringPatching > 0 && cached == initial + ":mech_condition_pure_water" &&
                cached != Translate("mech_condition_pure_water"), "Patching numeric water callbacks too early freezes the startup language's native cache");
            Console.WriteLine("EARLY water patch lookups=" + observedDuringPatching + " cached=" + cached + " current=" + Translate("mech_condition_pure_water"));
        }
        finally { hooks.UnpatchAll(hooks.Id); }
    }

    private static MethodInfo TemperatureReaction => AccessTools.Method(typeof(ChemicalHelper), "HandleTemperatureReaction");

    private static void AuditChemicalSteps()
    {
        var samples = new[] {
            ("synaprest", 105, new[] { ("microbe",1000), ("fanta",1000), ("pe_immunivax",1000), ("nightmare_extract",1000) }),
            ("pe_oxymo", 55, new[] { ("dream_cap_extract",1000), ("acid",1000) }),
            ("pe_antibiotic", 45, new[] { ("microbe",2000), ("nightmare_extract",2000) }),
            ("pe_salve", 110, new[] { ("pe_antibiotic",1000), ("plant_matter",2000) }),
            ("pe_immunivax", 145, new[] { ("pe_antibiotic",1000), ("caffeine",2000), ("methylol",1000) })
        };
        for (int i = 0; i < samples.Length; i++)
        {
            var (product, temp, contents) = samples[i];
            (int amount, int notifications) Run()
            {
                var bottle = AuditBottle(temp, contents);
                stepTrace.Clear();
                TemperatureReaction.Invoke(null, new object[] { bottle });
                Check(stepTrace.Where(s => chemicalStages.Contains(s)).SequenceEqual(chemicalStages),
                    "Nonempty " + product + " calls all five native stages once in order");
                return (LiquidAmount(bottle, product), stepTrace.Count(s => s == "OnLiquidChanged"));
            }
            var baseline = Run();
            var target = AccessTools.Method(typeof(ChemicalHelper), chemicalStages[i]);
            Check(baseline.amount > 0 && baseline.notifications == 1, product + " original route produced " + baseline.amount + " uL and notified once");
            AblateChemicalTarget(target, () => {
                var without = Run();
                Check(without.amount == 0, "Removing only " + target.Name + " loses " + product + " production");
                Console.WriteLine("CHEM " + product + " baseline=" + baseline + " ablated=" + without);
                if (product == "synaprest")
                {
                    var candidateBottle = AuditBottle(temp, contents);
                    TemperatureReaction.Invoke(null, new object[] { candidateBottle });
                    bool produced = TickAuditDrug(candidateBottle, "Synaprest");
                    Check(!produced && LiquidAmount(candidateBottle, product) == 0 && LiquidAmount(candidateBottle, "microbe") == 0,
                        "Post-dispatch Synaprest cannot recover microbes consumed by vanilla at 105 C");
                }
            });
            Check(Run() == baseline, "Restoring " + target.Name + " restores yield and notifications");
        }
        bool charsPlants = AccessTools.DeclaredMethod(typeof(ChemicalHelper), "HandleCharringReaction") != null;
        foreach (var (temp, expectedSalve) in new[] { (99, 0), (100, 100), (120, 100), (121, 0), (155, 0) })
        {
            var bottle = AuditBottle(temp, ("pe_antibiotic", 1000), ("plant_matter", 2000));
            TemperatureReaction.Invoke(null, new object[] { bottle });
            Check(LiquidAmount(bottle, "pe_salve") == expectedSalve &&
                LiquidAmount(bottle, "pe_antibiotic") == 1000 - expectedSalve / 2 &&
                LiquidAmount(bottle, "plant_matter") == (charsPlants && temp == 155 ? 1600 : 2000) - expectedSalve,
                "Salve consumes the expected reagents and produces " + expectedSalve + " uL at " + temp + " C");
        }
        var empty = AuditBottle(55);
        ChemicalHelper.InitContainerTempFunction(empty);
        stepTrace.Clear();
        empty.onOneSecondItemFunc(empty, null, null);
        Check(SkipsEmptyBottles ? stepTrace.Count == 0 : stepTrace.SequenceEqual(new[] { "HandleAmbientTempDrop", "HandleTemperatureReaction" }),
            "Empty bottles follow the native tick policy and never react");
        var water = AuditBottle(55, ("water", 1000));
        ChemicalHelper.InitContainerTempFunction(water);
        stepTrace.Clear();
        water.onOneSecondItemFunc(water, null, null);
        Check(stepTrace[0] == "HandleAmbientTempDrop" && stepTrace[1] == "HandleTemperatureReaction" &&
            water.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble() < 55 && LiquidAmount(water, "water") == 1000,
            "Full one-second callback cools first and keeps ordinary water intact");
    }

    private static bool TickAuditDrug(GameItem bottle, string name)
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == ModId);
        var drug = Enum.Parse(mod.GetType(ModId + ".Drug"), name);
        return (bool)AccessTools.Method(mod.GetType(ModId + ".BottleReaction"), "Tick").Invoke(null, new object[] { bottle, drug });
    }

    private static readonly List<int> coldNotificationProduct = new List<int>();
    private static void RecordColdNotification(GameItem __0) =>
        coldNotificationProduct.Add(__0.GetTagReadonly("CURRENT_PART_PE_OXYMO").GetInt());
    private static void ColdLateOxymo(GameItem __0) { TickAuditDrug(__0, "Oxymo"); }

    private static int AuditColdComparison(Harmony release)
    {
        string mode = Environment.GetEnvironmentVariable("MEDICINE_AUDIT_CHEMISTRY_MODE");
        if (!new[] { "Vanilla", "Release", "Ablated", "Candidate" }.Contains(mode))
            throw new ArgumentException("Unknown cold comparison mode: " + mode);
        Ready = true;
        Locale = WantedLocale;
        SelectedLocale.Identifier = new UnityEngine.Localization.LocaleIdentifier(Locale);
        var observer = new Harmony("audit.medicine.cold.observer");
        var candidate = new Harmony("audit.medicine.cold.candidate");
        var oldDrag = ItemMouseDragHandler.current;
        try
        {
            ItemMouseDragHandler.current = StandIn<ItemMouseDragHandler>();
            observer.Patch(AccessTools.Method(typeof(SpriteHelper), "UpdateWaterContainerSprite"),
                prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(SkipRendering)));
            observer.Patch(AccessTools.Method(typeof(WaterFeatureHelper), "OnLiquidChanged"),
                prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(RecordColdNotification)));
            var stage = AccessTools.Method(typeof(ChemicalHelper), "HandleDreamCapExtractDegradation");
            void Measure()
            {
                int ownerCount = release.GetPatchedMethods().Count();
                bool ownerStage = Harmony.GetPatchInfo(stage)?.Owners.Contains(Owner) == true;
                bool late = Harmony.GetPatchInfo(TemperatureReaction)?.Owners.Contains(candidate.Id) == true;
                Check((mode == "Vanilla") == (ownerCount == 0) && ownerStage == (mode == "Release") &&
                    late == (mode == "Candidate"), "Separate process has exactly the requested release/candidate hook state");
                int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
                foreach (int baseAmount in new[] { 1000, 0 })
                {
                    coldNotificationProduct.Clear();
                    var bottle = AuditBottle(55, ("dream_cap_extract", 1000), ("acid", 1000), ("base", baseAmount));
                    TemperatureReaction.Invoke(null, new object[] { bottle });
                    int product = bottle.GetTagReadonly("CURRENT_PART_PE_OXYMO").GetInt();
                    int expected = mode == "Release" || mode == "Candidate" && baseAmount == 0 ? 200 : 0;
                    int notified = mode == "Release" ? 200 : 0;
                    int dream = LiquidAmount(bottle, "dream_cap_extract"), acid = LiquidAmount(bottle, "acid");
                    int remainingBase = LiquidAmount(bottle, "base");
                    Console.WriteLine("COLD pid=" + pid + " mode=" + mode + " ownerTargets=" + ownerCount +
                        " stage=" + ownerStage + " candidate=" + late + " input=dream:1000,acid:1000,base:" + baseAmount +
                        ",temperature:55 product=" + product + " dream=" + dream + " acid=" + acid + " base=" + remainingBase +
                        " notifications=" + coldNotificationProduct.Count + " productAtNotification=" + string.Join(",", coldNotificationProduct));
                    Check(product == expected && dream == 1000 - expected / 2 &&
                        acid == (baseAmount == 0 ? 1000 - expected / 2 : 0) &&
                        remainingBase == (baseAmount == 0 ? 0 : expected / 2) &&
                        coldNotificationProduct.SequenceEqual(new[] { notified }),
                        "Independent process agrees on composition, one notification and its visible product for " + mode + " with base=" + baseAmount);
                }
            }
            if (mode == "Vanilla" || mode == "Release") Measure();
            else AblateChemicalTarget(stage, () => {
                if (mode == "Candidate")
                    candidate.Patch(TemperatureReaction, postfix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(ColdLateOxymo)));
                Measure();
            });
            return 0;
        }
        finally
        {
            candidate.UnpatchAll(candidate.Id);
            observer.UnpatchAll(observer.Id);
            ItemMouseDragHandler.current = oldDrag;
            coldNotificationProduct.Clear();
        }
    }

    private static void AuditStagedReactionCandidate()
    {
        GameItem Mixture() => AuditBottle(55, ("dream_cap_extract", 1000), ("acid", 1000), ("base", 1000));
        var original = Mixture();
        TemperatureReaction.Invoke(null, new object[] { original });
        Check(LiquidAmount(original, "pe_oxymo") == 200 && LiquidAmount(original, "base") == 100,
            "Current Oxymo position consumes 100 uL acid before native neutralization");
        // Moving four recipes after the host with Synaprest alone before it changes this input.
        // The other three late recipes have none of their required reagents in either run.
        AblateChemicalTarget(AccessTools.Method(typeof(ChemicalHelper), "HandleDreamCapExtractDegradation"), () => {
            var candidate = Mixture();
            Check(!TickAuditDrug(candidate, "Synaprest"), "No Synaprest ingredients in competing acid reaction");
            TemperatureReaction.Invoke(null, new object[] { candidate });
            Check(!TickAuditDrug(candidate, "Oxymo") && LiquidAmount(candidate, "base") == 0 &&
                LiquidAmount(candidate, "pe_oxymo") == 0, "A split pre-Synaprest/post-Oxymo candidate loses 200 uL product to native neutralization");
        });
    }

    private static void AuditLiquidBoundaries()
    {
        const string batch = "PE_PHAGIMYCIN_REMAINING_UL_V1";
        var pour = AccessTools.Method(typeof(WaterFeatureHelper), "OnLiquidContainerPourOutOf");
        var change = AccessTools.Method(typeof(WaterFeatureHelper), "OnLiquidChanged");
        int MeasurePour()
        {
            var source = AuditBottle(45, ("nightmare_extract", 2000), ("microbe", 2000));
            var dest = AuditBottle(45);
            dest.ModifyTag("LIQUID_CONTAINER_CAPACITY", t => t.Enable().SetInt(2000));
            TemperatureReaction.Invoke(null, new object[] { source });
            stepTrace.Clear();
            WaterHelper.TransferLiquid(source, dest);
            Check(stepTrace.SequenceEqual(new[] { "OnLiquidContainerPourOutOf" }) && !dest.IsTag(batch),
                "Native transfer invokes only the pour-out observer and leaves receiving bottle without source batch");
            return source.GetTagReadonly(batch).GetInt();
        }
        bool MeasureChange()
        {
            var source = AuditBottle(45, ("nightmare_extract", 2000), ("microbe", 2000));
            TemperatureReaction.Invoke(null, new object[] { source });
            ChemicalHelper.SetChemContentUL(source, "microbe", 0);
            stepTrace.Clear();
            WaterFeatureHelper.OnLiquidChanged(source, true);
            Check(stepTrace.SequenceEqual(new[] { "OnLiquidChanged" }), "Native liquid-change event does not fire pour-out");
            return source.IsTag(batch);
        }
        Check(MeasurePour() == 900 && !MeasureChange(), "Current hooks clamp the poured remainder and clear a lost catalyst");
        AblateChemicalTarget(pour, () => Check(MeasurePour() == 1800 && !MeasureChange(), "Removing pour observer leaves a stale 1800 uL batch after half transfer"));
        AblateChemicalTarget(change, () => Check(MeasurePour() == 900 && MeasureChange(), "Removing change observer leaves a stale batch after catalyst removal"));
        const string salve = "PE_SALVE_BATCH_V1";
        var target = AccessTools.Method(typeof(WaterFeatureHelper), "OnLiquidContainerPourInto");
        void CheckReceiving(bool patched)
        {
            var receiving = AuditBottle(110, ("pe_antibiotic", 1000), ("plant_matter", 2000));
            TemperatureReaction.Invoke(null, new object[] { receiving });
            Check(receiving.GetTagReadonly(salve).GetLong() == 950, "Receiver begins with 950 uL remaining");
            WaterHelper.TransferLiquid(AuditBottle(110, ("pe_antibiotic", 1000), ("plant_matter", 2000)), receiving);
            Check(LiquidAmount(receiving, "pe_antibiotic") == 1950 && (patched ? !receiving.IsTag(salve) :
                receiving.GetTagReadonly(salve).GetLong() == 950), "Receiver batch right after native transfer, reconciled=" + patched);
            receiving.ModifyTag("CONTAINER_TEMP_TAG", t => t.Enable().SetDouble(20));
            receiving.ModifyTag("FOREIGN_BOTTLE_FIELD", t => t.Enable().SetString("keep"));
            var nodes = SaveManager.EncodeNodes(receiving);
            foreach (var node in nodes) { node.OnBeforeSerialize(); node.OnAfterDeserialize(); }
            var restored = SaveManager.DecodeNodes(nodes);
            Check(restored.uniqueId == receiving.uniqueId && LiquidAmount(restored, "pe_antibiotic") == 1950 &&
                LiquidAmount(restored, "plant_matter") == 3900 && LiquidAmount(restored, "pe_salve") == 100 &&
                restored.GetTagReadonly("FOREIGN_BOTTLE_FIELD").GetString() == "keep" &&
                (patched ? !restored.IsTag(salve) : restored.GetTagReadonly(salve).GetLong() == 950),
                "Immediate native encode/decode retains quantities, foreign field and expected checkpoint, reconciled=" + patched);
            TemperatureReaction.Invoke(null, new object[] { restored });
            Check(LiquidAmount(restored, "pe_salve") == 100, "Off-temperature restored bottle makes no extra product");
            restored.ModifyTag("CONTAINER_TEMP_TAG", t => t.Enable().SetDouble(110));
            TemperatureReaction.Invoke(null, new object[] { restored });
            Check(restored.GetTagReadonly(salve).GetInt() == 1950, "First in-range reaction after reload uses 1950 uL");
        }
        void ForeignChangesAndRepeats()
        {
            var foreign = new Harmony("audit.medicine.foreign-pour");
            try
            {
                foreign.Patch(target, prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(MarkForeignPour)));
                var receiver = AuditBottle(110, ("pe_antibiotic", 1000), ("plant_matter", 2000));
                TemperatureReaction.Invoke(null, new object[] { receiver });
                var water = AuditBottle(110, ("water", 10));
                WaterHelper.TransferLiquid(water, receiver);
                WaterFeatureHelper.OnLiquidContainerPourInto(receiver, water, false);
                Check(receiver.GetTagReadonly(salve).GetLong() == 950 && receiver.GetTagReadonly(salve).GetDouble() == 5 &&
                    receiver.GetTagReadonly("FOREIGN_POUR_COUNT").GetInt() == 2 && LiquidAmount(receiver, "water") == 10,
                    "Repeated receive notifications preserve an unchanged active batch, added water and both independent callback writes");
                var add = AuditBottle(110, ("pe_antibiotic", 1000), ("plant_matter", 2000));
                WaterHelper.TransferLiquid(add, receiver);
                WaterFeatureHelper.OnLiquidContainerPourInto(receiver, add, false);
                Check(!receiver.IsTag(salve) && LiquidAmount(receiver, "pe_antibiotic") == 1950 &&
                    receiver.GetTagReadonly("FOREIGN_POUR_COUNT").GetInt() == 4, "Repeated receive reconciles once and preserves foreign callback state");
                var after = new HarmonyMethod(typeof(WaterQualityChecks), nameof(LateForeignReagents)) {
                    priority = Priority.Last, after = new[] { Owner, "audit.medicine.receiving-bottle" } };
                foreign.Patch(target, postfix: after);
                receiver = AuditBottle(110, ("pe_antibiotic",1000), ("plant_matter",2000));
                TemperatureReaction.Invoke(null, new object[] { receiver });
                WaterHelper.TransferLiquid(AuditBottle(110, ("water",10)), receiver);
                Check(LiquidAmount(receiver, "pe_antibiotic") == 1950 && receiver.GetTagReadonly(salve).GetLong() == 950,
                    "Later foreign receive postfix adds actual reagents after the candidate, leaving a 950 uL checkpoint against 1950 uL at return");
                TemperatureReaction.Invoke(null, new object[] { receiver });
                Check(receiver.GetTagReadonly(salve).GetInt() == 1950, "Next in-range reaction reconciles later foreign reagent writes");
            }
            finally { foreign.UnpatchAll(foreign.Id); }
        }
        if (Harmony.GetPatchInfo(target)?.Owners.Contains(Owner) == true)
        {
            CheckReceiving(true);
            ForeignChangesAndRepeats();
            AblateChemicalTarget(target, () => CheckReceiving(false));
        }
        else
        {
            CheckReceiving(false);
            var candidate = new Harmony("audit.medicine.receiving-bottle");
            try
            {
                var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == ModId);
                candidate.Patch(target, postfix: new HarmonyMethod(AccessTools.Method(mod.GetType(ModId + ".ReactionBatchContentsChanged"), "Postfix")));
                CheckReceiving(true);
                ForeignChangesAndRepeats();
            }
            finally { candidate.UnpatchAll(candidate.Id); }
        }
    }

    private static void MarkForeignPour(GameItem __0)
    {
        var prior = __0.GetTagReadonly("FOREIGN_POUR_COUNT").GetInt();
        __0.ModifyTag("FOREIGN_POUR_COUNT", tag => tag.Enable().SetInt(prior + 1));
    }

    private static void LateForeignReagents(GameItem __0)
    {
        ChemicalHelper.AddChemContentUL(__0, "pe_antibiotic", 1000);
        ChemicalHelper.AddChemContentUL(__0, "plant_matter", 2000);
    }

    private static bool SkipsEmptyBottles => AccessTools.DeclaredMethod(typeof(ChemicalHelper), "IsReactionSkipAllowed") != null;
    private static int blenderLoss;
    private static bool ReadBlenderLoss(ref int __result) { __result = blenderLoss; return false; }
    private static bool ReadZeroLoss(ref int __result) { __result = 0; return false; }

    private static void AuditChemistryConflicts()
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == ModId);
        var registry = mod.GetType(ModId + ".ChemistryRegistry");
        var sync = AccessTools.Method(registry, "EnsureChemistrySynced");
        var readDose = AccessTools.Method(registry, "CanUseDose");
        var canSelect = AccessTools.Method(mod.GetType(ModId + ".ProductionGuards"), "CanSelect");
        bool Allowed(string id) => (bool)canSelect.Invoke(null, new object[] { id });
        bool Read(GameItem dose) => (bool)readDose.Invoke(null, new object[] { dose });
        var rows = ChemFinisherRecipe.chemFinisherRecipes;
        var salveRow = ChemFinisherRecipe.GetRecipeById("salve");
        var salveDose = DirectoryMaster.Item("salve", true);
        var dose = DirectoryMaster.Item("unlicensed_phagimycin_pill", true);
        var nodes = SaveManager.EncodeNodes(dose);
        foreach (var node in nodes) { node.OnBeforeSerialize(); node.OnAfterDeserialize(); }
        int originalAmount = LiquidAmount(dose, "pe_antibiotic");
        Check(originalAmount > 0 && Read(dose), "Real native-directory pill has a measurable stock dose before chemical conflict");
        var otherRecipe = new ChemFinisherRecipe { identifier = salveRow.identifier, activeIngredientId = "foreign_reagent",
            requiredVolume = 17, isRequireDry = false, displayName = "foreign recipe" };
        try
        {
            var validInput = AuditBottle(20, ("pe_salve",salveRow.requiredVolume));
            Check(!otherRecipe.CanOutput(validInput), "Direct foreign recipe object cannot borrow permission from a valid registered same-ID row");
            rows.Add(otherRecipe);
            sync.Invoke(null, null);
            Check(!Allowed("salve") && Allowed("pink_injector") && Read(salveDose) && rows.Contains(otherRecipe) &&
                otherRecipe.requiredVolume == 17 && otherRecipe.displayName == "foreign recipe",
                "Ambiguous recipe blocks the affected production without rewriting foreign row or disabling existing medicine");
        }
        finally { rows.Remove(otherRecipe); sync.Invoke(null, null); }
        const string id = "pe_antibiotic";
        var old = Liquid.LiquidDict[id];
        int index = Liquid.Liquids.IndexOf(old);
        var otherLiquid = new Liquid { identifier = id, part = "FOREIGN_PART", currentPart = "FOREIGN_CURRENT", displayName = "foreign", color = "f0f0f0" };
        var dictionaryOnly = new Liquid { identifier = id, part = old.part, currentPart = old.currentPart, displayName = "later" };
        try
        {
            Liquid.Liquids[index] = otherLiquid;
            Liquid.LiquidDict[id] = dictionaryOnly;
            sync.Invoke(null, null);
            Check(ReferenceEquals(Liquid.Liquids[index], otherLiquid) && ReferenceEquals(Liquid.LiquidDict[id], dictionaryOnly) &&
                otherLiquid.displayName == "foreign" && dictionaryOnly.displayName == "later", "Split liquid registries keep both foreign references and names");
            Check(!Allowed("unlicensed_phagimycin_pill") && Allowed("pink_injector") && !Read(dose) && Read(salveDose),
                "Only production and dose projection relying on the ambiguous liquid close");
            var mixture = AuditBottle(110, (id,1000), ("plant_matter",2000));
            TemperatureReaction.Invoke(null, new object[] { mixture });
            Check(LiquidAmount(mixture, "pe_salve") == 0 && LiquidAmount(mixture, id) == 1000 &&
                LiquidAmount(mixture, "plant_matter") == 2000 && !mixture.IsTag("PE_SALVE_BATCH_V1"),
                "Conflicting reagent holds liquid, product and batch checkpoint unchanged");
            var restored = SaveManager.DecodeNodes(nodes);
            Check(restored.uniqueId == dose.uniqueId && LiquidAmount(restored, id) == originalAmount && !Read(restored),
                "Save decode retains the original amount and identity while its registry entry conflicts");
            var foreignOnly = DirectoryMaster.Item("unlicensed_phagimycin_pill", true);
            Check(LiquidAmount(foreignOnly, id) == 0, "Fresh native-directory dose is not synthesized through ambiguous definitions");
        }
        finally
        {
            Liquid.Liquids[index] = old;
            Liquid.LiquidDict[id] = old;
            sync.Invoke(null, null);
        }
        Check(Allowed("unlicensed_phagimycin_pill") && Read(dose) && LiquidAmount(dose, id) == originalAmount,
            "Restored liquid registry reopens only the affected operations with stored volume intact");
    }

    private const string orphanPart = "CURRENT_PART_FOREIGN_UNREGISTERED";
    private static void SetDerivedPart(GameItem item, string key, int? amount)
    {
        // A native TagSystem.Clone shares TagState objects. Detach the one field being changed.
        var view = item.modifiedState.Clone();
        if (view.dict.TryGetValue(key, out var old)) view.dict[key] = old.Clone();
        if (amount.HasValue) view.GetTag(key).Enable().SetInt(amount.Value);
        else view.dict.Remove(key);
        item.modifiedState = view;
    }
    private static void ForeignFactoryVolume(GameItem __result)
    {
        if (__result?.identifier == "salve") SetDerivedPart(__result, orphanPart, 763);
    }
    private static void AuditDerivedLiquids()
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == ModId);
        var registry = mod.GetType(ModId + ".ChemistryRegistry");
        var read = AccessTools.Method(registry, "CanReadContents");
        var restore = AccessTools.Method(mod.GetType(ModId + ".SessionItems"), "ReprojectItem");
        bool Read(GameItem item) => (bool)read.Invoke(null, new object[] { item });
        var blank = NewItem("salve");
        Check(Read(blank), "A genuinely empty factory dose remains eligible for initialization");
        var ordinary = DirectoryMaster.Item("salve", true);
        Check(LiquidAmount(ordinary, "pe_salve") > 0, "Native directory still initializes a normal empty salve");
        var foreign = new Harmony("audit.medicine.derived-factory");
        try
        {
            foreign.Patch(AccessTools.Method(typeof(DirectoryMaster), "Item", new[] { typeof(string), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(ForeignFactoryVolume)) { before = new[] { Owner } });
            var unrecognized = DirectoryMaster.Item("salve", true);
            Console.WriteLine("DERIVED foreign factory base stock=" + unrecognized.state.GetTag("CURRENT_PART_PE_SALVE").GetInt() +
                " effective orphan=" + unrecognized.GetTagReadonly(orphanPart).GetInt());
            Check(!Read(unrecognized) && unrecognized.GetTagReadonly(orphanPart).GetInt() == 763 &&
                unrecognized.state.GetTag("CURRENT_PART_PE_SALVE").GetInt() == 0,
                "Positive unregistered effective-only factory contents survive without a canonical refill");
            restore.Invoke(null, new object[] { unrecognized });
            Check(unrecognized.GetTagReadonly(orphanPart).GetInt() == 763 && unrecognized.state.GetTag("CURRENT_PART_PE_SALVE").GetInt() == 0,
                "Session projection leaves a derived-only unknown part and saved empty composition intact");
        }
        finally { foreign.UnpatchAll(foreign.Id); }
        ChemicalHelper.RemoveAllLiquid(ordinary);
        ChemicalHelper.SetChemContentUL(ordinary, "pe_salve", 763);
        var nodes = SaveManager.EncodeNodes(ordinary);
        foreach (var node in nodes) { node.OnBeforeSerialize(); node.OnAfterDeserialize(); }
        var restored = SaveManager.DecodeNodes(nodes);
        int saved = restored.state.GetTag("CURRENT_PART_PE_SALVE").GetInt();
        foreach (int? amount in new int?[] { null, 0 })
        {
            SetDerivedPart(restored, "CURRENT_PART_PE_SALVE", amount);
            Check(saved > 0 && ChemicalHelper.GetTotalVolume(restored) == 0 && !Read(restored),
                "Saved material hidden by an absent or zero effective key is ineligible for stock refill");
            restore.Invoke(null, new object[] { restored });
            Check(restored.state.GetTag("CURRENT_PART_PE_SALVE").GetInt() == saved && ChemicalHelper.GetTotalVolume(restored) == 0,
                "Session recovery preserves positive saved stock and the legitimate zero-volume effective view");
        }
        SetDerivedPart(restored, "CURRENT_PART_PE_SALVE", saved - 1);
        Check(Read(restored) && ChemicalHelper.GetTotalVolume(restored) == saved - 1,
            "Recognized positive derived quantities may differ from saved quantities");
        var validEffective = AuditBottle(20);
        SetDerivedPart(validEffective, "CURRENT_PART_STARCH", 763);
        Check(Read(validEffective) && WaterHelper.GetTotalVolume(validEffective) == 763 &&
            validEffective.state.GetTag("CURRENT_PART_STARCH").GetInt() == 0, "A registered effective-only liquid is readable without changing its empty saved view");
        var bottle = AuditBottle(20, ("pe_salve", 5000));
        SetDerivedPart(bottle, orphanPart, 763);
        Check(!ChemFinisherRecipe.GetRecipeById("salve").CanOutput(bottle) && WaterHelper.GetTotalVolume(bottle) == 5000 &&
            bottle.GetTagReadonly(orphanPart).GetInt() == 763, "A full managed recipe cannot spend a bottle with an unregistered effective-only component");
    }

    private static List<GameItem> auditNightItems;
    private static bool ReadNightItems(ref List<GameItem> __result) { __result = auditNightItems; return false; }

    private static void AuditNightlyChemistry(Harmony probe)
    {
        var field = AccessTools.Field(typeof(EmporiumEntry), "<Instance>k__BackingField");
        var old = field.GetValue(null);
        var items = AccessTools.Method(typeof(EmporiumEntry), "GetAllItems");
        var readItems = AccessTools.Method(typeof(WaterQualityChecks), nameof(ReadNightItems));
        try
        {
            field.SetValue(null, StandIn<EmporiumEntry>());
            probe.Patch(items, prefix: new HarmonyMethod(readItems));
            var empty = AuditBottle(26);
            var wrappedEmpty = AuditBottle(26);
            var mixture = AuditBottle(55, ("dream_cap_extract", 1000), ("acid",1000));
            var day = AuditBottle(55, ("dream_cap_extract", 1000), ("acid",1000));
            auditNightItems = new List<GameItem> { mixture, empty, wrappedEmpty };
            foreach (var bottle in auditNightItems.Concat(new[] { day }))
            {
                AccessTools.Field(typeof(GameItemElement), "<handler>k__BackingField").SetValue(bottle, StandIn<TreeNodeRender>());
                ChemicalHelper.InitContainerTempFunction(bottle);
            }
            int extraEmptyCallbacks = 0;
            var original = wrappedEmpty.onOneSecondItemFunc;
            wrappedEmpty.onOneSecondItemFunc = (b, inventory, slot) => { extraEmptyCallbacks++; original(b, inventory, slot); };
            stepTrace.Clear();
            ChemicalHelper.RunNightlyChemicalSimulation();
            Check(extraEmptyCallbacks == 360 && stepTrace.Count(x => x == "HandleTemperatureReaction") == (SkipsEmptyBottles ? 360 : 720) &&
                stepTrace.Count(x => x == "HandleMicrobeHeat") == 360,
                "One native night runs 360 nonempty ticks, excludes the ordinary empty bottle, and visits a wrapped empty bottle 360 extra times");
            for (int frame = 0; frame < 360; frame++) day.onOneSecondItemFunc(day, null, null);
            Check(day.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble() == mixture.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble() &&
                LiquidAmount(day, "pe_oxymo") > 0 && LiquidAmount(day, "pe_oxymo") == LiquidAmount(mixture, "pe_oxymo") &&
                LiquidAmount(day, "dream_cap_extract") == LiquidAmount(mixture, "dream_cap_extract") &&
                LiquidAmount(day, "acid") == LiquidAmount(mixture, "acid"),
                "360 real daytime callbacks match one native night for product, reactants and final temperature");
        }
        finally
        {
            probe.Unpatch(items, readItems);
            field.SetValue(null, old);
            auditNightItems = null;
        }
    }

    private static int receivedOriginCount;
    private static bool rejectPlacement;
    private static int lateLiquidReplacements;
    private static void ReplaceSynaprestAfterTransfer()
    {
        lateLiquidReplacements++;
        Liquid.LiquidDict["synaprest"] = new Liquid { identifier = "synaprest", currentPart = "FOREIGN_SYN", displayName = "foreign" };
    }
    private static bool AuditReceiveFinisher(GameItem __1, ref int __result)
    {
        if (__1.GetTagReadonly("PE_PHARMA_ORIGIN_V2").GetString() == "self") receivedOriginCount++;
        if (captureHandoff)
        {
            string Credential(string key) => __1.IsTag(key) ? __1.GetTagReadonly(key).GetString() ?? "" : "";
            handoffSnapshot = string.Join("|", new[] { __1.identifier, Credential("PE_PHARMA_ORIGIN_V2"),
                Credential("PE_PHARMA_BRAND_STAMP"), Credential("PE_PHARMA_ISOTOPE_V2"), Credential("PE_PHARMA_NETWORK_V2"),
                Credential("FOREIGN_AUDIT_FIELD"), LiquidAmount(__1, "synaprest").ToString(),
                LiquidAmount(__1, "physical_contaminant").ToString(), ChemicalHelper.GetTotalVolume(__1).ToString() });
        }
        finishedDose = __1;
        __result = rejectPlacement ? 0 : 1;
        return false;
    }

    private static void GivePourTestHandler(GameItemElement __instance)
    {
        if (__instance.handler == null)
            AccessTools.Field(typeof(GameItemElement), "<handler>k__BackingField").SetValue(__instance, StandIn<TreeNodeRender>());
    }

    private static void AuditImmunivaxReturn(Func<GameItem> makeDose)
    {
        var scene = new Harmony("audit.medicine.immunivax.pour");
        var master = AccessTools.Field(typeof(GameMaster), "<current>k__BackingField");
        var audio = AccessTools.Field(typeof(AudioManager), "mInstance");
        var oldMaster = master.GetValue(null);
        var oldAudio = audio.GetValue(null);
        var destroyed = AccessTools.Field(typeof(GameItemElement), "destroyed");
        var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == ModId);
        var reproject = AccessTools.Method(mod.GetType(ModId + ".SessionItems"), "ReprojectItem");
        try
        {
            master.SetValue(null, StandIn<GameMaster>());
            audio.SetValue(null, StandIn<AudioManager>());
            scene.Patch(AccessTools.Method(typeof(AudioManager), "TryPlayOne", new[] { typeof(string[]) }),
                prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(SkipRendering)));
            // Split children have no renderer in this fixture. Native Destroy still removes the item.
            scene.Patch(AccessTools.Method(typeof(GameItemElement), "Destroy"),
                prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(GivePourTestHandler)));
            void Prepare(GameItem dose)
            {
                GivePourTestHandler((GameItemElement)dose);
                GeneralHelper.SetItemOwned(dose);
            }
            GameItem Bottle()
            {
                var bottle = NewItem("test_audit_bottle");
                WaterHelper.InitLiquidContainerItem(bottle, 20, 5);
                GeneralHelper.SetItemOwned(bottle);
                return bottle;
            }
            GameItem Reload(GameItem source)
            {
                var data = SaveManager.EncodeNodes(source);
                foreach (var n in data) { n.OnBeforeSerialize(); n.OnAfterDeserialize(); }
                var loaded = SaveManager.DecodeNodes(data);
                reproject.Invoke(null, new object[] { loaded });
                reproject.Invoke(null, new object[] { loaded });
                return loaded;
            }
            void VerifyPour(GameItem dose, string scenario)
            {
                Prepare(dose);
                var inventory = StandIn<GameGridInventory>();
                AccessTools.Field(typeof(GameGridInventory), "items").SetValue(inventory, new List<GameItem> { dose });
                dose.parentInventory = inventory;
                var target = Bottle();
                var recipe = Liquid.Liquids.ToDictionary(l => l.identifier, l => LiquidAmount(dose, l.identifier));
                Check(dose.MaySelectSlotItem() && dose.CanSelectSlotItem() && dose.MayTarget(target) && dose.CanTarget(target),
                    scenario + " can select an owned bottle in the inventory");
                dose.parentInventory = null;
                int before = dose.unitCount;
                dose.Target(target);
                Check(recipe.Values.Sum() > 0 && recipe.All(p => LiquidAmount(target, p.Key) == p.Value) &&
                    (before == 1 ? (bool)destroyed.GetValue(dose) :
                        dose.unitCount == before - 1 && recipe.All(p => LiquidAmount(dose, p.Key) == p.Value)),
                    scenario + " transfers precisely one real dose");
            }
            void Reject(GameItem dose, string scenario)
            {
                Prepare(dose);
                var target = Bottle();
                int count = dose.unitCount, amount = ChemicalHelper.GetTotalVolume(dose);
                Check(!dose.MayTarget(target) && !dose.CanTarget(target), scenario + " cannot target the bottle");
                dose.Target(target);
                Check(!(bool)destroyed.GetValue(dose) && dose.unitCount == count &&
                    ChemicalHelper.GetTotalVolume(dose) == amount && WaterHelper.GetTotalVolume(target) == 0,
                    scenario + " preserves needle and bottle even on direct dispatch");
            }
            var retail = PreBuiltItemHelper.CreateRealGenuineInjector();
            var activation = retail.onActivateSlotItemFunc;
            reproject.Invoke(null, new object[] { retail });
            Check(activation != null && activation == retail.onActivateSlotItemFunc && !retail.IsTag("BLENDABLE_TAG"),
                "Retail Immunivax keeps native injection and cannot be ground");
            VerifyPour(retail, "Retail genuine");
            VerifyPour(DirectoryMaster.Item("large_purple_injector"), "Factory stock without inspection");
            VerifyPour(Reload(PreBuiltItemHelper.CreateRealGenuineInjector()), "Reloaded genuine");
            var stamped = makeDose();
            AccessTools.Method(mod.GetType(ModId + ".BrandCertification"), "Stamp")
                .Invoke(null, new object[] { stamped, "carmicheal", true, false });
            VerifyPour(stamped, "Certified crafted");
            var originalStack = PreBuiltItemHelper.CreateRealGenuineInjector();
            Prepare(originalStack);
            originalStack.unitCount = 3;
            var child = originalStack.GetSplitItem(1);
            Check(child.FindItemFeatureByCategory("CATEGORY_GENUINE_INJECTOR")?.realCondition?.identifier == "genuineInjector",
                "Split stock retains the real inspection condition");
            VerifyPour(child, "Split genuine");
            VerifyPour(originalStack, "Genuine stack");
            var nonstandard = makeDose();
            nonstandard.unitCount = 2;
            ChemicalHelper.SetChemContentUL(nonstandard, "pe_immunivax", 2777);
            AblateChemicalTarget(AccessTools.Method(typeof(GameItem), "GetSplitItem"),
                () => VerifyPour(nonstandard, "Nonstandard stack with the split postfix removed"));
            var unknown = PreBuiltItemHelper.CreateRealGenuineInjector();
            unknown.ModifyTag("CURRENT_PART_UNKNOWN_DOSE", t => t.Enable().SetInt(1));
            Reject(unknown, "Unregistered dose component");
            Reject(PreBuiltItemHelper.CreateRealCounterfeitInjector(), "Counterfeit");
            Reject(PreBuiltItemHelper.CreateRealExpiredInjector(), "Expired");
            Reject(PreBuiltItemHelper.CreateRealUnusableInjector(), "Unusable");
            var relabeled = PreBuiltItemHelper.CreateInjector(ItemFeatureList.InjectorConditionType.Genuine, ItemFeatureList.InjectorConditionType.Expired);
            relabeled.DisableTag("ISSUE_INDICATOR");
            relabeled.ModifyTag("INJECTOR_INDICATOR", t => t.Enable().SetInt(0));
            relabeled.unitCount = 2;
            Reject(relabeled.GetSplitItem(1), "Split expired with genuine label and concealed issue");
            Reject(relabeled, "Expired with genuine label and concealed issue");
            var recalled = DirectoryMaster.Item("large_purple_injector");
            recalled.ModifyTag("INJECTOR_SERIAL", t => t.Enable().SetString(InsInjectorHelper.RECALLED_PREFIX[0] + "1234"));
            Reject(recalled, "Recalled serial");
            var unowned = PreBuiltItemHelper.CreateRealGenuineInjector();
            Prepare(unowned);
            var empty = Bottle();
            Check(unowned.CanTarget(empty), "Purchased stock initially qualifies");
            GeneralHelper.SetItemOwned(unowned, false);
            unowned.Target(empty);
            Check(!unowned.CanTarget(empty) && !(bool)destroyed.GetValue(unowned) && WaterHelper.GetTotalVolume(empty) == 0,
                "Ownership must still hold when the pour is committed");
            var fresh = makeDose();
            const string injectorId = ItemFeatureList.CATEGORY_GENUINE_INJECTOR;
            Check(fresh.FindItemFeatureByID(injectorId)?.realCondition?.identifier == "genuineInjector",
                "Finisher output is usable by vanilla before any load or certification");
            Prepare(fresh);
            var parts = Liquid.Liquids.ToDictionary(l => l.identifier, l => LiquidAmount(fresh, l.identifier));
            Check(parts.Values.Sum() == 4000 && parts["pe_immunivax"] == 3520, "Finisher gives a measured 4 mL Immunivax dose");
            Check(fresh.MayTarget(empty) && fresh.CanTarget(empty), "Crafted Immunivax can target an owned empty bottle");
            fresh.Target(empty);
            Check((bool)destroyed.GetValue(fresh) && parts.All(p => LiquidAmount(empty, p.Key) == p.Value),
                "Native targeting transfers every component and consumes the single injector");

            var saved = makeDose();
            Prepare(saved);
            saved.RemoveFeatureByCategory(injectorId);
            saved.DisableTag("SOLUBLE_TAG"); // Old self-made needles were saved without this tag.
            var nodes = SaveManager.EncodeNodes(saved);
            foreach (var node in nodes) { node.OnBeforeSerialize(); node.OnAfterDeserialize(); }
            var restored = SaveManager.DecodeNodes(nodes);
            int foreignCalls = 0;
            restored.onThisTargetItemFunc += (source, target) => foreignCalls++;
            reproject.Invoke(null, new object[] { restored });
            reproject.Invoke(null, new object[] { restored });
            Check(restored.itemFeatures.Single(f => f.identifier == injectorId).realCondition.identifier == "genuineInjector",
                "Repeated projection repairs an old crafted dose exactly once");
            Prepare(restored);
            var nearlyFull = AuditBottle(20, ("water", 19000));
            GeneralHelper.SetItemOwned(nearlyFull);
            Check(restored.MayTarget(nearlyFull) && restored.CanTarget(nearlyFull), "Loaded dose can target a bottle with 1 mL free");
            restored.Target(nearlyFull);
            Check(foreignCalls == 1 && (bool)destroyed.GetValue(restored) && WaterHelper.GetTotalVolume(nearlyFull) == 20000 &&
                parts.All(p => LiquidAmount(nearlyFull, p.Key) == p.Value + (p.Key == "water" ? 16000 : 0)),
                "Native overflow displaces 3 mL of water and transfers the dose once after repeated projection");

            var stack = makeDose();
            Prepare(stack);
            stack.unitCount = 3;
            var split = stack.GetSplitItem(1);
            var splitCondition = split.FindItemFeatureByID(injectorId).realCondition;
            Check(splitCondition.identifier == "genuineInjector" &&
                !ReferenceEquals(splitCondition, stack.FindItemFeatureByID(injectorId).realCondition),
                "Split crafted doses carry independent native treatment conditions");
            // PlayerStore.LoadGame joins the separate feature list after DecodeNodes.
            var features = PlayerStore.Instance.savedItemFeatureList;
            int firstFeature = features.Count;
            var splitNodes = SaveManager.EncodeNodes(split);
            foreach (var node in splitNodes) { node.OnBeforeSerialize(); node.OnAfterDeserialize(); }
            var received = SaveManager.DecodeNodes(splitNodes);
            received.RemoveAllFeature();
            received.itemFeatures.AddRange(features.Skip(firstFeature).Where(f => f.parentItemUniqueId == received.uniqueId));
            var ui = AccessTools.Field(typeof(StoreUIManager), "<Instance>k__BackingField");
            var previousUI = ui.GetValue(null);
            try
            {
                scene.Patch(AccessTools.Method(typeof(StoreUIManager), "Notify", new[] { typeof(string), typeof(string) }),
                    prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(SkipRendering)));
                ui.SetValue(null, StandIn<StoreUIManager>());
                var patient = StandIn<HealthData>();
                patient.daysSinceSentinelInjection = 11;
                patient.ConsumeImmunivax(received);
                Check(patient.daysSinceSentinelInjection == 0, "Vanilla treatment works with saved features before MOD restoration");

                // Regrade the same dose on either side of the 60% threshold.
                foreach (int active in new[] { 2399, 2400 })
                {
                    foreach (var part in parts.Where(p => p.Value > 0))
                        ChemicalHelper.SetChemContentUL(received, part.Key, 0);
                    ChemicalHelper.SetChemContentUL(received, "pe_immunivax", active);
                    ChemicalHelper.SetChemContentUL(received, "starch", 4000 - active);
                    reproject.Invoke(null, new object[] { received });
                    patient.daysSinceSentinelInjection = 11;
                    patient.ConsumeImmunivax(received);
                    Check(ChemicalHelper.GetTotalVolume(received) == 4000 &&
                        patient.daysSinceSentinelInjection == (active == 2400 ? 0 : 11),
                        "Vanilla treatment respects " + active + " uL in a 4 mL dose");
                }
            }
            finally { ui.SetValue(null, previousUI); }
            Prepare(split);
            Check(split.MayTarget(empty) && split.CanTarget(empty), "A split crafted needle retains bottle targeting");
            reproject.Invoke(null, new object[] { stack });
            var receiver = AuditBottle(20);
            GeneralHelper.SetItemOwned(receiver, false);
            Check(!stack.CanTarget(receiver), "A merchant bottle cannot receive an owned dose");
            GeneralHelper.SetItemOwned(receiver);
            stack.Target(receiver);
            Check(stack.unitCount == 1 && !(bool)destroyed.GetValue(stack) &&
                parts.All(p => LiquidAmount(receiver, p.Key) == p.Value && LiquidAmount(stack, p.Key) == p.Value),
                "Returning one dose from an existing stack preserves the remaining injector and its composition");
        }
        finally
        {
            scene.UnpatchAll(scene.Id);
            master.SetValue(null, oldMaster);
            audio.SetValue(null, oldAudio);
        }
    }

    private static void AuditFinisherBoundaries()
    {
        var scene = new Harmony("audit.medicine.finisher.scene");
        var origin = AccessTools.Method(typeof(MachineChemFinisher), "IntroduceImpurity");
        var playerField = AccessTools.Field(typeof(PlayerStore), "instance");
        var tracker = AccessTools.Field(typeof(AchievementTracker), "<Instance>k__BackingField");
        var previousPlayer = playerField.GetValue(null);
        var previousTracker = tracker.GetValue(null);
        var factory = AccessTools.Method(typeof(MachineChemFinisher), "ChemFinisher");
        var setCallback = AccessTools.Method(typeof(MachineryButton), "SetCallback");
        var factoryIl = PatchProcessor.GetOriginalInstructions(factory);
        // Follow the Actions actually passed to buttons. Identify production using the native item factory.
        var buttons = factoryIl.Select((i, n) => new { i, n }).Where(x => x.i.Calls(setCallback))
            .Select(x => (MethodInfo)factoryIl.Take(x.n).Last(i => i.opcode == OpCodes.Ldftn).operand);
        var create = AccessTools.Method(typeof(DirectoryMaster), "Item", new[] { typeof(string), typeof(bool) });
        var produce = buttons.Single(m => PatchProcessor.GetOriginalInstructions(m).Any(i => i.Calls(create)));
        var recipe = ChemFinisherRecipe.GetRecipeById("black_injector");
        void Before(MethodInfo target, string name) => scene.Patch(target, prefix: new HarmonyMethod(typeof(WaterQualityChecks), name));
        try
        {
            Before(AccessTools.Method(typeof(GraphUtils), "TryAcceptAll"), nameof(AuditReceiveFinisher));
            Before(AccessTools.Method(typeof(AchievementTracker), "CheckLabPure"), nameof(RecordAchievementDose));
            tracker.SetValue(null, StandIn<AchievementTracker>());
            var action = Activator.CreateInstance(produce.DeclaringType, true);
            var machine = NewItem("chem_finisher");
            var slot = StandIn<GameSlotInventory>();
            AccessTools.Field(produce.DeclaringType, "machine").SetValue(action, machine);
            AccessTools.Field(produce.DeclaringType, "containerSlot").SetValue(action, slot);
            AccessTools.Field(produce.DeclaringType, "outputGrid").SetValue(action, StandIn<GameGridInventory>());
            var button = StandIn<MachineryButton>();
            button.SetCallback((Action)Delegate.CreateDelegate(typeof(Action), action, produce));
            var run = (Action)AccessTools.Field(typeof(MachineryButton), "callback").GetValue(button);
            GameItem Pack(int units, string id = null, GameItem input = null)
            {
                var bottle = input ?? AuditBottle(20, (recipe.activeIngredientId, units));
                AccessTools.Field(typeof(GameSlotInventory), "currentItem").SetValue(slot, bottle);
                machine.ModifyTag("SELECTED_CHEM_ID_TAG", t => t.Enable().SetString(id ?? recipe.identifier));
                finishedDose = gradedForAchievement = null;
                receivedOriginCount = 0;
                run();
                return bottle;
            }
            AuditImmunivaxReturn(() => {
                Pack(4000, "large_purple_injector", AuditBottle(20, ("pe_immunivax", 4000)));
                return finishedDose;
            });
            var shortBottle = Pack(recipe.requiredVolume - 1);
            Check(finishedDose == null && gradedForAchievement == null && WaterHelper.GetTotalVolume(shortBottle) == recipe.requiredVolume - 1,
                "Insufficient material leaves the native machine button's input intact");
            foreach (var spec in new[] { ("blue_blood_bag", "pe_biogel", 200000, 3), ("pure_white_injector", "pe_naloxgone", 2000, 1) })
            {
                var row = ChemFinisherRecipe.GetRecipeById(spec.Item1);
                Check(row.requiredVolume == spec.Item3 && row.activeIngredientId == spec.Item2, "Actual finisher entry for " + spec.Item1);
                var input = AuditBottle(26, (spec.Item2, spec.Item3 - 1));
                input.ModifyTag("LIQUID_CONTAINER_CAPACITY", t => t.Enable().SetInt(spec.Item3));
                Pack(spec.Item3 - 1, spec.Item1, input);
                Check(finishedDose == null && LiquidAmount(input, spec.Item2) == spec.Item3 - 1, "Short input prevents " + spec.Item1 + " output");
                ChemicalHelper.SetChemContentUL(input, spec.Item2, spec.Item3);
                Pack(spec.Item3, spec.Item1, input);
                Check(finishedDose?.identifier == spec.Item1 && receivedOriginCount == 1 && WaterHelper.GetTotalVolume(input) == 0 &&
                    finishedDose.GetTagReadonly("ACTIVATE_INGREDIENT_TAG").GetString() == spec.Item2 &&
                    finishedDose.GetTagReadonly("CONTRABAND_LEVEL").GetInt() == spec.Item4 &&
                    ChemicalHelper.GetTotalVolume(finishedDose) == spec.Item3, "Real button consumes one dose and produces graded self-made " + spec.Item1);
                var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == ModId);
                var project = AccessTools.Method(mod.GetType(ModId + ".SessionItems"), "ReprojectItem");
                foreach (var original in new[] { finishedDose, DirectoryMaster.Item(spec.Item1, true) })
                {
                    var item = original;
                    var uid = item.uniqueId;
                    bool homemade = ReferenceEquals(original, finishedDose);
                    int active = LiquidAmount(item, spec.Item2);
                    for (int pass = 0; pass < 2; pass++)
                    {
                        var nodes = SaveManager.EncodeNodes(item);
                        foreach (var node in nodes) { node.OnBeforeSerialize(); node.OnAfterDeserialize(); }
                        item = SaveManager.DecodeNodes(nodes);
                        project.Invoke(null, new object[] { item });
                        Check(item.uniqueId == uid && item.identifier == spec.Item1 && LiquidAmount(item, spec.Item2) == active &&
                            item.GetTagReadonly("PE_PHARMA_ORIGIN_V2").GetString() == (homemade ? "self" : "original") &&
                            ContrabandHelper.IsContraband(item) == homemade &&
                            (spec.Item1 != "blue_blood_bag" || !item.IsTag("PE_PHARMA_ISOTOPE_V2")),
                            "Native save round trip retains composition, origin and legality for " + spec.Item1 + " self=" + homemade + " pass=" + pass);
                    }
                }
            }
            var opaqueBottle = AuditBottle(20, (recipe.activeIngredientId,recipe.requiredVolume));
            SetDerivedPart(opaqueBottle, orphanPart, 763);
            Pack(recipe.requiredVolume, input: opaqueBottle);
            Check(finishedDose == null && gradedForAchievement == null && WaterHelper.GetTotalVolume(opaqueBottle) == recipe.requiredVolume &&
                opaqueBottle.GetTagReadonly(orphanPart).GetInt() == 763,
                "Native production button retains the entire bottle when a foreign positive component exists only in the effective view");
            var full = Pack(recipe.requiredVolume);
            Console.WriteLine("REAL FINISH id=" + finishedDose?.identifier + " origin=" + receivedOriginCount + " purity=" +
                (finishedDose == null ? -1 : ChemicalProductHelper.GetPurity(finishedDose)) + " left=" + WaterHelper.GetTotalVolume(full) +
                " output-volume=" + (finishedDose == null ? -1 : ChemicalHelper.GetTotalVolume(finishedDose)));
            Check(receivedOriginCount == 1 && ReferenceEquals(finishedDose, gradedForAchievement) &&
                WaterHelper.GetTotalVolume(full) == 0 && Math.Abs(ChemicalProductHelper.GetPurity(finishedDose) - 88) < 0.001,
                "Button's native production callback marks before placement and the same 88% dose reaches achievement");
            var switcher = new Harmony("audit.medicine.finisher.late-registry");
            var nativeSynaprest = Liquid.LiquidDict["synaprest"];
            try
            {
                lateLiquidReplacements = 0;
                var waitingBottle = AuditBottle(20, (recipe.activeIngredientId, recipe.requiredVolume));
                switcher.Patch(AccessTools.Method(typeof(ChemicalHelper), "TransferLiquidToChem"),
                    postfix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(ReplaceSynaprestAfterTransfer)));
                var spent = Pack(recipe.requiredVolume);
                Check(lateLiquidReplacements == 1 && receivedOriginCount == 1 && WaterHelper.GetTotalVolume(spent) == 0 &&
                    !finishedDose.IsTag("PE_PHARMA_BRAND_STAMP") && !finishedDose.IsTag("PE_PHARMA_NETWORK_V2") &&
                    !finishedDose.IsTag("PE_PHARMA_ISOTOPE_V2"), "Mid-operation registry conflict after material transfer retains self origin and clears all factory credentials at placement");
                var held = Pack(recipe.requiredVolume, input: waitingBottle);
                Check(lateLiquidReplacements == 1 && finishedDose == null && WaterHelper.GetTotalVolume(held) == recipe.requiredVolume,
                    "Next production with conflicting definitions stops before transferring any actual material");
            }
            finally { switcher.UnpatchAll(switcher.Id); Liquid.LiquidDict["synaprest"] = nativeSynaprest; }
            Before(AccessTools.Method(typeof(MachineChemFinisher), "GetLoss"), nameof(ReadZeroLoss));
            Pack(recipe.requiredVolume);
            Check(receivedOriginCount == 1 && Math.Abs(ChemicalProductHelper.GetPurity(finishedDose) - 100) < 0.001,
                "Foreign zero-loss override still produces a marked, 100% pure dose at placement");
            rejectPlacement = true;
            var unaccepted = Pack(recipe.requiredVolume);
            Check(WaterHelper.GetTotalVolume(unaccepted) == 0 && receivedOriginCount == 1 && ReferenceEquals(finishedDose, gradedForAchievement),
                "Forced zero accepted by native placement still consumes the bottle and calls the achievement observer");
            rejectPlacement = false;
            AblateChemicalTarget(origin, () => {
                Pack(recipe.requiredVolume);
                Check(finishedDose != null && receivedOriginCount == 0, "Silent marking loss leaves a dose without self origin at actual placement");
            });
            Pack(recipe.requiredVolume);
            const string stamp = "PE_PHARMA_BRAND_STAMP";
            finishedDose.ModifyTag(stamp, t => t.Enable().SetString("foreign-stamp"));
            origin.Invoke(null, new object[] { finishedDose, 0 });
            Check(!finishedDose.IsTag(stamp), "A second impurity invocation removes an existing stamp from the already produced dose");
            const string locked = "phagimycin_pill";
            var foreignRow = new ChemFinisherRecipe { identifier = locked, activeIngredientId = recipe.activeIngredientId,
                requiredVolume = recipe.requiredVolume, isRequireDry = true };
            ChemFinisherRecipe.chemFinisherRecipes.Add(foreignRow);
            try
            {
                var guarded = Pack(recipe.requiredVolume, locked);
                Check(finishedDose == null && WaterHelper.GetTotalVolume(guarded) == recipe.requiredVolume,
                    "A restored machine selection and foreign locked recipe cannot consume material even when no UI was opened");
                AblateChemicalTarget(AccessTools.Method(typeof(ChemFinisherRecipe), "CanOutput"), () => {
                    var spent = Pack(recipe.requiredVolume, locked);
                    Check(finishedDose?.identifier == locked && WaterHelper.GetTotalVolume(spent) == 0,
                        "Removing only the recipe guard produces the forbidden dose from the saved selection");
                });
            }
            finally { ChemFinisherRecipe.chemFinisherRecipes.Remove(foreignRow); }
            machine.ModifyTag("SELECTED_CHEM_ID_TAG", t => t.Enable().SetString(recipe.identifier));
            AuditRecipeSelection(machine);
            scene.Unpatch(AccessTools.Method(typeof(MachineChemFinisher), "GetLoss"),
                AccessTools.Method(typeof(WaterQualityChecks), nameof(ReadZeroLoss)));
            AuditScopedFinisher(produce, amount => Pack(amount), recipe.requiredVolume);
        }
        finally
        {
            scene.UnpatchAll(scene.Id);
            rejectPlacement = false;
            playerField.SetValue(null, previousPlayer);
            tracker.SetValue(null, previousTracker);
            finishedDose = gradedForAchievement = null;
        }
    }

    private static bool captureHandoff, scopedContractValid;
    private static string handoffSnapshot, simulatedProductionEdit;
    private static int markedAtHandoff, reentered;
    private static GameItem scopedItem, foreignDose;
    private static Action<GameItem> markScopedItem;
    private static PropertyInfo markingFailed;
    private static void MarkScopedItem(GameItem item)
    {
        markedAtHandoff++;
        scopedItem = item;
        markScopedItem(item);
    }

    private static MethodInfo OutputPlacement => AccessTools.Method(typeof(GraphUtils), nameof(GraphUtils.TryAcceptAll));

    private static IEnumerable<CodeInstruction> ScopedHandoff(IEnumerable<CodeInstruction> instructions)
    {
        var il = instructions.ToList();
        int UniqueCall(MethodInfo target)
        {
            var sites = Enumerable.Range(0, il.Count).Where(i => il[i].Calls(target)).ToList();
            return sites.Count == 1 ? sites[0] : -1;
        }
        int create = UniqueCall(AccessTools.Method(typeof(DirectoryMaster), "Item", new[] { typeof(string), typeof(bool) }));
        int transfer = UniqueCall(AccessTools.Method(typeof(ChemicalHelper), "TransferLiquidToChem"));
        int place = UniqueCall(OutputPlacement);
        int grade = UniqueCall(AccessTools.Method(typeof(ChemicalProductHelper), "GradeProduct"));
        scopedContractValid = create >= 0 && transfer > create + 3 && place > transfer + 2 && grade > place &&
            il.All(i => i.blocks.Count == 0) && il[create + 1].IsStloc() && il[transfer - 3].IsLdloc() &&
            il[place - 2].IsLdloc() && il[place - 1].opcode == OpCodes.Ldc_I4_M1 && il[grade - 1].IsLdloc() &&
            new[] { transfer - 3, place - 2, grade - 1 }.All(i => il[i].LocalIndex() == il[create + 1].LocalIndex()) &&
            il.Skip(create + 1).Take(il.Count - create - 2).All(i => i.labels.Count == 0 &&
                i.opcode.FlowControl != FlowControl.Branch && i.opcode.FlowControl != FlowControl.Cond_Branch &&
                i.opcode.FlowControl != FlowControl.Return && i.opcode.FlowControl != FlowControl.Throw);
        // Drive this isolated run's existing recipe gate even after another owner regenerates the action.
        markingFailed.SetValue(null, !scopedContractValid, null);
        if (scopedContractValid)
        {
            // The native stack already holds [output grid, actual product]. Preserve every original instruction.
            il.InsertRange(place - 1, new[] { new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(WaterQualityChecks), nameof(MarkScopedItem))) });
        }
        return il;
    }

    private static void SetForeignDoseField(GameItem __result) =>
        __result.ModifyTag("FOREIGN_AUDIT_FIELD", t => t.Enable().SetString("other"));

    private static void ReenterImpurity(GameItem __0)
    {
        if (foreignDose == null || ReferenceEquals(__0, foreignDose)) return;
        reentered++;
        MachineChemFinisher.IntroduceImpurity(foreignDose, 0);
    }
    private static void ForeignImpurity(GameItem chem, int loss) { }
    private static int ForeignPlace(GraphNodeStorage grid, GameItem dose, int cap) => GraphUtils.TryAcceptAll(grid, dose, cap);

    private static int ForeignPlaceTwice(GraphNodeStorage grid, GameItem dose, int cap) =>
        GraphUtils.TryAcceptAll(grid, dose, cap) + GraphUtils.TryAcceptAll(grid, dose, cap);

    private static IEnumerable<CodeInstruction> LateForeignProductionEdit(IEnumerable<CodeInstruction> instructions)
    {
        var list = instructions.ToList();
        list.Single(i => i.Calls(OutputPlacement)).operand = AccessTools.Method(typeof(WaterQualityChecks), nameof(ForeignPlaceTwice));
        return list;
    }

    private static IEnumerable<CodeInstruction> SimulateProductionEdit(IEnumerable<CodeInstruction> instructions)
    {
        var il = instructions.ToList();
        int point = il.FindIndex(i => i.Calls(OutputPlacement));
        if (simulatedProductionEdit == "missing")
            il[point].operand = AccessTools.Method(typeof(WaterQualityChecks), nameof(ForeignPlace));
        else if (simulatedProductionEdit == "duplicate")
            il.InsertRange(point + 2, il.Skip(point - 4).Take(6).Select(i => new CodeInstruction(i.opcode, i.operand)).ToArray());
        else if (simulatedProductionEdit == "bypass")
        {
            var impurity = AccessTools.Method(typeof(MachineChemFinisher), "IntroduceImpurity");
            il.Single(i => i.Calls(impurity)).operand = AccessTools.Method(typeof(WaterQualityChecks), nameof(ForeignImpurity));
        }
        return il;
    }

    private static void AuditScopedFinisher(MethodInfo produce, Func<int, GameItem> pack, int units)
    {
        var foreign = new Harmony("audit.medicine.foreign.production");
        var local = new Harmony("audit.medicine.scoped.production");
        var afterLocal = new Harmony("audit.medicine.production.after-local");
        var origin = AccessTools.Method(typeof(MachineChemFinisher), "IntroduceImpurity");
        var loss = AccessTools.Method(typeof(MachineChemFinisher), "GetLoss");
        var factory = AccessTools.Method(typeof(DirectoryMaster), "Item", new[] { typeof(string), typeof(bool) });
        var zero = AccessTools.Method(typeof(WaterQualityChecks), nameof(ReadZeroLoss));
        var edit = AccessTools.Method(typeof(WaterQualityChecks), nameof(SimulateProductionEdit));
        var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == ModId);
        markScopedItem = (Action<GameItem>)Delegate.CreateDelegate(typeof(Action<GameItem>),
            AccessTools.Method(mod.GetType(ModId + ".FinisherOutputMarking"), "Postfix"));
        markingFailed = AccessTools.Property(mod.GetType(ModId + ".StorePatches"), "MarkingFailed");
        bool savedGate = (bool)markingFailed.GetValue(null, null);
        const string stamp = "PE_PHARMA_BRAND_STAMP";
        void ApplyEdit(string name)
        {
            foreign.Unpatch(produce, edit);
            simulatedProductionEdit = name;
            if (name != null) foreign.Patch(produce, transpiler: new HarmonyMethod(edit) { priority = Priority.First });
        }
        string Run()
        {
            markedAtHandoff = 0;
            scopedItem = null;
            handoffSnapshot = null;
            var bottle = pack(units);
            Check(WaterHelper.GetTotalVolume(bottle) == 0 && finishedDose != null && ReferenceEquals(finishedDose, gradedForAchievement),
                "Scoped comparison executes the native production button through placement and grading");
            return handoffSnapshot;
        }
        try
        {
            captureHandoff = true;
            foreign.Patch(factory, postfix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(SetForeignDoseField)));
            string regular = Run();
            foreign.Patch(loss, prefix: new HarmonyMethod(zero));
            string noLoss = Run();
            foreign.Unpatch(loss, zero);
            Console.WriteLine("HANDOFF reference normal=" + regular + " zero=" + noLoss + " units=" + units);
            Check(regular == "black_injector|self||||other|" + (units - units * 12 / 100) + "|" + units * 12 / 100 + "|" + units &&
                noLoss == "black_injector|self||||other|" + units + "|0|" + units, "Reference release placement records origin, three credentials, foreign field and exact actual composition");
            ApplyEdit("bypass");
            Run();
            Check(receivedOriginCount == 0, "Foreign bypass of the impurity call silently loses the release origin mark");
            ApplyEdit(null);
            foreignDose = BlankAuditedForeignDose();
            foreign.Patch(origin, postfix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(ReenterImpurity)));
            reentered = 0;
            Run();
            Check(reentered == 1 && !foreignDose.IsTag(stamp), "Foreign nested impurity call clears another dose's stamp under the release hook");
            AblateChemicalTarget(origin, () => {
                local.Patch(produce, transpiler: new HarmonyMethod(typeof(WaterQualityChecks), nameof(ScopedHandoff)) {
                    priority = Priority.Last, after = new[] { foreign.Id } });
                Check(scopedContractValid, "The current registered production action has one verified product-to-placement path");
                foreignDose = BlankAuditedForeignDose();
                reentered = 0;
                Check(Run() == regular && markedAtHandoff == 1 && ReferenceEquals(scopedItem, finishedDose) &&
                    reentered == 1 && foreignDose.GetTagReadonly(stamp).GetString() == "preserve",
                    "Scoped mark matches normal release handoff, marks exactly the product and preserves the independent stamped dose during reentry");
                foreign.Patch(loss, prefix: new HarmonyMethod(zero));
                Check(Run() == noLoss && markedAtHandoff == 1, "Scoped handoff equals zero-loss release including credentials and foreign field");
                foreign.Unpatch(loss, zero);
                ApplyEdit("bypass");
                Check(scopedContractValid && Run() == noLoss && markedAtHandoff == 1,
                    "Foreign bypass of impurity still produces a single scoped self mark before the original placement");
                foreach (string invalid in new[] { "missing", "duplicate" })
                {
                    ApplyEdit(invalid);
                    var bottle = pack(units);
                    Check(!scopedContractValid && finishedDose == null && gradedForAchievement == null &&
                        WaterHelper.GetTotalVolume(bottle) == units, "Scoped candidate detects " + invalid + " placement and blocks patent output before material consumption");
                }
                ApplyEdit(null);
                Check(scopedContractValid && Run() == regular, "Removing the incompatible foreign rewrite revalidates and restores the normal result");
                Console.WriteLine("HANDOFF release-normal=" + regular + " release-zero=" + noLoss + " candidate-normal=" + handoffSnapshot);
                afterLocal.Patch(produce, transpiler: new HarmonyMethod(typeof(WaterQualityChecks), nameof(LateForeignProductionEdit)) {
                    priority = Priority.Last, after = new[] { local.Id } });
                Check(scopedContractValid && Run() == regular && markedAtHandoff == 1 && receivedOriginCount == 2,
                    "A later transpiler can hide or duplicate placement after the candidate's own matcher and cause two placement attempts");
                var composed = PatchProcessor.GetCurrentInstructions(produce);
                Check(composed.Count(i => i.Calls(OutputPlacement)) == 0, "Final composed instruction check sees the downstream replacement");
                markingFailed.SetValue(null, true, null);
                var preserved = pack(units);
                Check(WaterHelper.GetTotalVolume(preserved) == units && finishedDose == null && gradedForAchievement == null,
                    "Closing the recipe gate after the final composed check prevents a subsequent malformed operation before it spends material");
                afterLocal.UnpatchAll(afterLocal.Id);
            });
        }
        finally
        {
            afterLocal.UnpatchAll(afterLocal.Id);
            local.UnpatchAll(local.Id);
            foreign.UnpatchAll(foreign.Id);
            markingFailed.SetValue(null, savedGate, null);
            foreignDose = scopedItem = null;
            captureHandoff = false;
            markScopedItem = null;
            markingFailed = null;
        }
    }

    private static GameItem BlankAuditedForeignDose()
    {
        var dose = NewItem("black_injector");
        dose.EnableTag("CHEM_ITEM_TAG");
        dose.uniqueId = nextAuditBottleId++;
        ChemicalHelper.SetChemContentUL(dose, "synaprest", 4000);
        dose.ModifyTag("PE_PHARMA_ORIGIN_V2", t => t.Enable().SetString("original"));
        dose.ModifyTag("PE_PHARMA_BRAND_STAMP", t => t.Enable().SetString("preserve"));
        return dose;
    }

    private static void AuditRecipeSelection(GameItem machine)
    {
        var uiField = AccessTools.Field(typeof(ChemFinisherUIManager), "<Instance>k__BackingField");
        var audioField = AccessTools.Field(typeof(EmporiumAudioPlayer), "<Instance>k__BackingField");
        var oldUi = uiField.GetValue(null);
        var oldAudio = audioField.GetValue(null);
        var ui = StandIn<ChemFinisherUIManager>();
        var row = StandIn<ChemFinishElement>();
        var audio = StandIn<EmporiumAudioPlayer>();
        var click = AccessTools.Method(typeof(ChemFinishElement), "OnButtonClick");
        var select = AccessTools.Method(typeof(ChemFinisherUIManager), "OnChemRecipeSelected");
        string Selected() => machine.GetTagReadonly("SELECTED_CHEM_ID_TAG").GetString();
        try
        {
            uiField.SetValue(null, ui);
            audioField.SetValue(null, audio);
            // Existing audio splitter counts a chosen source; use it to observe the native click.
            audio.audioButton2 = audio.ratchet = StandIn<UnityEngine.AudioSource>();
            AccessTools.Field(typeof(ChemFinisherUIManager), "currentItem").SetValue(ui, machine);
            row.identifier = "phagimycin_pill";
            string initial = Selected();
            int played = ratchetPlays;
            click.Invoke(row, null);
            select.Invoke(ui, new object[] { row.identifier });
            Check(Selected() == initial && ratchetPlays == played, "Locked row and direct selection reject the write and row suppresses click sound");
            AblateChemicalTarget(click, () => {
                click.Invoke(row, null);
                Check(Selected() == initial && ratchetPlays == played + 1, "Ablating row guard preserves rejection but restores one native click sound");
                AblateChemicalTarget(select, () => {
                    click.Invoke(row, null);
                    Check(Selected() == row.identifier && ratchetPlays == played + 2, "Ablating both selection guards writes the locked recipe");
                });
            });
            machine.ModifyTag("SELECTED_CHEM_ID_TAG", t => t.Enable().SetString(initial));
            AblateChemicalTarget(select, () => {
                select.Invoke(ui, new object[] { row.identifier });
                Check(Selected() == row.identifier, "Direct selection bypasses the row guard when its own guard is removed");
            });
        }
        finally
        {
            uiField.SetValue(null, oldUi);
            audioField.SetValue(null, oldAudio);
        }
    }
}
