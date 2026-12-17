using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine.Localization;

public static partial class WaterQualityChecks
{
    public static string AuditProfileRoot;
    private static int coldQueries;
    private static string GuardOrder => Environment.GetEnvironmentVariable("MEDICINE_GUARD_ORDER");

    private static void EnableGuard()
    {
        var assembly = Assembly.LoadFrom("LiquidLocaleGuard.dll");
        new Harmony("mod.liquid_locale_guard").PatchAll(assembly);
        var guard = (IMod)Activator.CreateInstance(assembly.GetType("LiquidLocaleGuard.LiquidLocaleGuardMod"));
        guard.Init(new ModManifest { ID = "liquid_locale_guard", Name = "Liquid Locale Guard" });
        guard.OnEnable();
    }

    private static int AuditColdLocale(Assembly mod, IMod entry, Harmony owner, LoadedMod package,
        LoadedMod other, Action<LoadedMod> assets)
    {
        Console.WriteLine("LOAD ORDER " + GuardOrder);
        if (GuardOrder == "poisoned")
        {
            try { ReadWater(); throw new Exception("Expected failed native initializer"); }
            catch (TypeInitializationException error) when (error.TypeName == "Liquid") { }
            Ready = true;
            Locale = WantedLocale;
            SelectedLocale.Identifier = new LocaleIdentifier(Locale);
            assets(package);
            var failed = AccessTools.Property(entry.GetType(), "ChemistryFailed");
            Check((bool)failed.GetValue(null) && coldQueries == 1, "A previously poisoned liquid type disables chemistry for this process");
            assets(package);
            entry.OnDisable();
            Check(coldQueries == 1, "Duplicate assets and disable do not retry a poisoned initializer");
            return 0;
        }
        int expected = GuardOrder == "off" ? 0 : 36;
        Check(coldQueries == expected, "Only Guard prewarm can request the 36 native names at startup");
        assets(other);
        assets(package);
        ((Action<string>)AccessTools.Field(typeof(ModHook), "OnDifficultyApplied").GetValue(null))("normal");
        Check(!owner.GetPatchedMethods().Any(m => m.Name == "CanOutput"), "Cold difficulty defers the recipe hook");

        var purity = mod.GetType(ModId + ".MedicinePuritySettings");
        AccessTools.Property(purity, "Baseline").SetValue(null, "pharma_grade");
        var stock = NewItem("large_purple_injector");
        stock.uniqueId = 719;
        var factory = AccessTools.Method(mod.GetType(ModId + ".Immunivax"), "Postfix");
        factory.Invoke(null, new object[] { stock });
        factory.Invoke(null, new object[] { stock });
        var record = new SaveItemNode { itemState = stock.state.Clone() };
        record.OnBeforeSerialize();
        record.OnAfterDeserialize();
        var saved = NewItem(stock.identifier);
        saved.uniqueId = 720;
        saved.state = record.itemState;
        saved.modifiedState = saved.state.Clone();
        var foreign = NewItem("pink_injector");
        foreign.ModifyTag("CURRENT_PART_OTHER_MOD", t => t.Enable().SetInt(1234));
        AccessTools.Method(mod.GetType(ModId + ".Oxymo"), "Postfix").Invoke(null, new object[]{ foreign, foreign.identifier });
        var restore = AccessTools.Method(mod.GetType(ModId + ".SessionItems"), "ReprojectItem");
        restore.Invoke(null, new object[] { saved });
        AccessTools.Method(entry.GetType(), "TryGetCraftingBlockReason").Invoke(null, new object[] { saved.identifier, null });
        var late = (Action)AccessTools.Field(typeof(ModHook), "OnGameLoadedLate").GetValue(null);
        // Drive our subscriber alone until ready. Guard's Late hook is allowed to retry its own lookups.
        foreach (var callback in late.GetInvocationList().Where(d => d.Target == entry)) ((Action)callback)();
        Check(coldQueries == expected, "Assets, difficulty, factories, restore, public API and Late make zero premature queries");
        Check(LocaleOperations.Replace(), "Old handle is invalid/done while replacement is pending");
        localeRetry();
        Ready = true;
        Locale = WantedLocale;
        SelectedLocale.Identifier = new LocaleIdentifier(Locale);
        LocaleOperations.TablesReady = false;
        localeRetry();
        Check(coldQueries == expected && !owner.GetPatchedMethods().Any(m => m.Name == "CanOutput"),
            "A ready Mechanic table cannot open chemistry while the Item table is pending");
        LocaleOperations.TablesReady = true;
        localeRetry();
        assets(package);
        restore.Invoke(null, new object[] { saved });
        restore.Invoke(null, new object[] { saved });
        Check(owner.GetPatchedMethods().Any(m => m.Name == "CanOutput") &&
            saved.GetTagReadonly("CURRENT_PART_PE_IMMUNIVAX").GetInt() == 3600 &&
            ChemicalHelper.GetTotalVolume(saved) == 4000 && ChemicalProductHelper.GetPurity(saved) == 90 &&
            ChemicalProductHelper.GetChemicalFeature(saved)?.realCondition != null &&
            foreign.state.GetTag("CURRENT_PART_OTHER_MOD").GetInt() == 1234 &&
            !foreign.state.dict.ContainsKey("CURRENT_PART_PE_OXYMO"),
            "Immediate save and repeated restore preserve new-stock purity, volume and foreign mixture");
        CheckReadyRegistries(late);
        return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object ReadWater() => Liquid.LiquidDict["water"];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CheckReadyRegistries(Action late)
    {
        var water = Liquid.LiquidDict["water"];
        late();
        ((Action)AccessTools.Field(typeof(ModHook), "OnWakingUpLate").GetValue(null))();
        // 1.0.1 adds five native liquids. The mod still contributes exactly eight.
        int nativeCount = PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(Liquid), "InitLiquid"))
            .Count(i => i.operand is ConstructorInfo ctor && ctor.DeclaringType == typeof(Liquid));
        Check(Liquid.Liquids.Count == nativeCount + 8 && Liquid.Liquids.Select(l => l.identifier).Distinct().Count() == Liquid.Liquids.Count &&
            ReferenceEquals(water, Liquid.LiquidDict["water"]) &&
            water.displayName == Locale + ":liquid_water" && ChemFinisherRecipe.chemFinisherRecipes.Count(r =>
                r.identifier == "large_purple_injector") == 1, "Load and wake preserve translated water and one managed recipe");
    }
}
