using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using HarmonyLib;
using UnityEngine.Localization.Settings;

// The outer executable starts the game's Mono in a fresh process for each locale.
// Only the inner entry point references game types.
internal static class WaterQualityProbe
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibrary(string path);

    [DllImport("mono-2.0-bdwgc.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mono_set_dirs([MarshalAs(UnmanagedType.LPUTF8Str)] string assemblies,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string config);
    [DllImport("mono-2.0-bdwgc.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mono_set_assemblies_path([MarshalAs(UnmanagedType.LPUTF8Str)] string paths);
    [DllImport("mono-2.0-bdwgc.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mono_config_parse(IntPtr file);
    [DllImport("mono-2.0-bdwgc.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mono_jit_init_version(string name, string version);
    [DllImport("mono-2.0-bdwgc.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mono_domain_assembly_open(IntPtr domain, string file);
    [DllImport("mono-2.0-bdwgc.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mono_jit_exec(IntPtr domain, IntPtr assembly, int argc, string[] argv);

    public static int Main(string[] args)
    {
        try
        {
            if (args[0] == "run") return WaterQualityChecks.Run(args[1], args[2], args[3]);
            var root = args[0];
            var managed = Path.Combine(root, "Probably Stolen_Data", "Managed");
            var mono = Path.Combine(root, "MonoBleedingEdge");
            var exe = Assembly.GetExecutingAssembly().Location;
            if (LoadLibrary(Path.Combine(mono, "EmbedRuntime", "mono-2.0-bdwgc.dll")) == IntPtr.Zero)
                throw new System.ComponentModel.Win32Exception();
            mono_set_dirs(managed, Path.Combine(mono, "etc"));
            mono_set_assemblies_path(Path.GetDirectoryName(exe) + ";" + managed);
            mono_config_parse(IntPtr.Zero);
            var domain = mono_jit_init_version("water-quality", "v4.0.30319");
            string fileName = Path.GetFileName(exe);
            var assembly = mono_domain_assembly_open(domain, fileName);
            if (assembly == IntPtr.Zero) throw new Exception("Mono could not load the regression probe");
            string[] inner = { fileName, "run", args[1], root, args[2] };
            return mono_jit_exec(domain, assembly, inner.Length, inner);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}

public static partial class WaterQualityChecks
{
    public static string Locale = "en";
    private static bool UsesSpacedPercent => Locale is "de" or "es" or "fr";
    private static bool UsesDecimalComma => UsesSpacedPercent || Locale is "ru" or "pl";
    private static string ExpectedPercent(string value) => value + (UsesSpacedPercent ? "\u00a0%" : "%");
    public static UnityEngine.Localization.Locale SelectedLocale;
    public static string WantedLocale;
    public static bool Ready;
    private static Action localeRetry;
    private static int localeDelays;
    private static bool CaptureLocaleDelay(Action __2, ref UnityEngine.Coroutine __result)
    {
        if (__2.Method.DeclaringType.DeclaringType?.Name != "Entry") return true;
        localeRetry = __2;
        localeDelays++;
        __result = StandIn<UnityEngine.Coroutine>();
        GC.SuppressFinalize(__result);
        return false;
    }
    private sealed class StandInLocales : UnityEngine.Localization.Settings.ILocalesProvider
    {
        public List<UnityEngine.Localization.Locale> Locales { get; } = new List<string> { "en", "zh", "ru", "fr", "es", "de", "ja", "pl" }.Select(code => {
            var locale = (UnityEngine.Localization.Locale)FormatterServices.GetUninitializedObject(typeof(UnityEngine.Localization.Locale));
            AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(locale, new IntPtr(3));
            locale.Identifier = new UnityEngine.Localization.LocaleIdentifier(code);
            return locale;
        }).ToList();
        public UnityEngine.Localization.Locale GetLocale(UnityEngine.Localization.LocaleIdentifier id) =>
            Locales.FirstOrDefault(l => l.Identifier == id);
        public void AddLocale(UnityEngine.Localization.Locale locale) => Locales.Add(locale);
        public bool RemoveLocale(UnityEngine.Localization.Locale locale) => Locales.Remove(locale);
    }
    private static UnityEngine.Localization.Settings.ILocalesProvider availableLocales;
    public static UnityEngine.Localization.Settings.ILocalesProvider GetAvailableLocales() =>
        availableLocales ??= new StandInLocales();
    public static UnityEngine.Localization.Settings.LocalizedStringDatabase StringDatabase =
        (UnityEngine.Localization.Settings.LocalizedStringDatabase)FormatterServices.GetUninitializedObject(
            typeof(UnityEngine.Localization.Settings.LocalizedStringDatabase));
    public static string TranslateForLocale(UnityEngine.Localization.Tables.TableEntryReference entry, UnityEngine.Localization.Locale locale) =>
        (locale != null ? locale.Identifier.Code : Locale) + ":" + entry.Key;
    private static int earlyGradeLookups;
    private static int recipeLookups, liquidLookups;
    private static int ratchetPlays;
    public static void RecordAudio(UnityEngine.AudioSource source)
    {
        if (EmporiumAudioPlayer.Instance != null && ReferenceEquals(source, EmporiumAudioPlayer.Instance.ratchet)) ratchetPlays++;
    }
    private const string ModId = "MedicineCraftingbyKuon";
    private const string Owner = "mod." + ModId;

    // The temporary game copy routes localization services here. A prefix marks the
    // locale at lookup time, so no test depends on the wording in a translation file.
    public static string Translate(string key)
    {
#if AUDIT_COLDLOCALE
        if ((!Ready || !LocaleOperations.TablesReady) && (key.StartsWith("item_") || key.StartsWith("liquid_")))
        {
            coldQueries++;
            throw new InvalidOperationException("Test translation unavailable: " + key);
        }
#endif
        if (key == "item_caffeine_pill_name") recipeLookups++;
        if (key == "liquid_water") liquidLookups++;
        if ((!Ready || Locale != WantedLocale) &&
            (key == "mech_condition_pure_water" || key == "mech_condition_lab_pure"))
            earlyGradeLookups++;
        return Locale + ":" + key;
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        Console.WriteLine("OK  " + message);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool HasOxymo() => Liquid.LiquidDict.ContainsKey("pe_oxymo");

    public static string GameDataFolder;
    public static int Run(string language, string gameRoot, string releasePackage)
    {
        Console.WriteLine("Cold start with target locale " + language);
        GameDataFolder = Path.Combine(gameRoot, "Probably Stolen_Data");
        WantedLocale = language;
        // Awake normally inventories the installed game assemblies before any mods load.
        var loader = typeof(ModLoader);
        var installed = AccessTools.Method(loader, "CollectGameAssemblyNames").Invoke(null, null);
        AccessTools.Field(loader, "gameAssemblyNames").SetValue(null, installed);
        var mod = Assembly.LoadFrom(ModId + ".dll");
        var harmony = new Harmony(Owner);
        var mods = (List<LoadedMod>)AccessTools.Field(typeof(ModLoader), "mods").GetValue(null);
        var manifest = (ModManifest)AccessTools.Method(typeof(ModLoader), "ParseManifestForTools")
            .Invoke(null, new object[] { Environment.CurrentDirectory, null });
        Check(manifest.Name == "专利药制作与认证", "Disabled MOD has a single Chinese title");
        var package = new LoadedMod { Manifest = manifest, Assembly = mod, IsEnabled = true, HarmonyInstance = harmony,
            FolderPath = Environment.CurrentDirectory };
        mods.Add(package);
        if (language == "zh")
        {
            Check(mod.GetReferencedAssemblies().All(a => File.Exists(Path.Combine(GameDataFolder, "Managed", a.Name + ".dll"))),
                "Every MOD reference is present in the installed game");
            package.FolderPath = releasePackage;
            string scan = (string)AccessTools.Method(typeof(ModLoader).Assembly.GetType("ModSecurityDebug"), "Scan")
                .Invoke(null, new object[] { ModId });
            Console.WriteLine(scan);
            var gameVersions = System.Xml.Linq.XDocument.Load(Path.Combine(releasePackage, "manifest.xml"))
                .Root.Element("GameVersions").Elements("Version").Select(entry => entry.Value);
            Check(gameVersions.OrderBy(version => version, StringComparer.Ordinal).SequenceEqual(new[] { "0.46D", "1.0.0", "1.0.1", "1.0.2" }),
                "Release manifest covers Rev13, 1.0.0, 1.0.1 and 1.0.2");
            var versions = scan.Split('\n').SingleOrDefault(line => line.TrimStart().StartsWith("game versions:"));
            if (versions != null && versions.Contains("does not cover"))
                Check(versions.Contains("(covers "),
                    "At least one declared version covers the running game");
            var futureRules = scan.Split('\n').Where(line => line.IndexOf("from December 10, 2026", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            if (futureRules.Length > 0)
                Check(futureRules.All(line => line.TrimEnd().EndsWith(": none", StringComparison.OrdinalIgnoreCase)),
                    "The official scanner's December 10 list is empty");
            Check(!scan.Contains("DEPRECATED") && !scan.Contains("ERROR:") &&
                scan.Contains("declared: none") && scan.Contains("detected: none") &&
                !scan.Contains("HARD FLAGS") && !scan.Contains("UNDECLARED") && !scan.Contains("scan error"),
                "Official mod-scan accepts the Release package");
            package.FolderPath = Environment.CurrentDirectory;
        }
#if AUDIT_SCAN
        if (language == "zh") return VerifyScannerHost();
#endif
        AccessTools.Method(typeof(ModLoader), "LoadLocalization").Invoke(FormatterServices.GetUninitializedObject(typeof(ModLoader)),
            new object[] { package });
        SelectedLocale = (UnityEngine.Localization.Locale)FormatterServices.GetUninitializedObject(typeof(UnityEngine.Localization.Locale));
        // Make Unity's managed null check recognize this stand-in as a live Locale.
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(SelectedLocale, new IntPtr(1));
        SelectedLocale.Identifier = new UnityEngine.Localization.LocaleIdentifier(Locale);
        var settings = (LocalizationSettings)FormatterServices.GetUninitializedObject(typeof(LocalizationSettings));
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(settings, new IntPtr(2));
        LocalizationSettings.Instance = settings;
#if AUDIT_CHEMISTRYCOLD
        if (Environment.GetEnvironmentVariable("MEDICINE_AUDIT_CHEMISTRY_MODE") == "Vanilla") return AuditColdComparison(harmony);
#endif
#if AUDIT_CONFIG
        if (!string.IsNullOrEmpty(language)) return AuditConfig(mod, manifest);
#endif
#if AUDIT_CHEMISTRYEARLY
        if (!Ready) { AuditChemistryEarly(); return 0; }
#endif
#if AUDIT_COLDLOCALE
        if (GuardOrder == "before") EnableGuard();
#endif
        harmony.PatchAll(mod);
        var entry = (IMod)Activator.CreateInstance(mod.GetType(ModId + ".Entry", true));
#if AUDIT_LIFECYCLE || AUDIT_ITEMS || AUDIT_COLDLOCALE || AUDIT_CHEMISTRY
        AuditProfileRoot = Environment.CurrentDirectory;
        entry.Init(manifest);
#endif
        // The loader can enable an entry before its ID resolves for package file reads.
        mods.Remove(package);
        entry.OnEnable();
        int RotorPrice() => (int)AccessTools.Property(mod.GetType(ModId + ".Centrifuge"), "Price").GetValue(null);
        Check(RotorPrice() == 400, "Embedded settings are usable before the loader registers the package");
        mods.Add(package);
        Check(earlyGradeLookups == 0, "Quality translations requested during main-menu patching: " + earlyGradeLookups);
        // Stop at unrelated scene and configuration work so the actual loader hooks
        // and localization callbacks can run without a Unity scene.
        var headless = new Harmony("test.water-quality.scene");
        headless.Patch(AccessTools.Method(typeof(ModHelper), "Delay"), prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(CaptureLocaleDelay)));
        headless.Patch(AccessTools.Method(typeof(LocHelper), "HasEntry"), prefix: new HarmonyMethod(typeof(WaterQualityChecks), "HasItemName"));
        var assetsLoaded = (Action<LoadedMod>)AccessTools.Field(typeof(ModHook), "OnModAssetsLoaded").GetValue(null);
        var otherMod = new LoadedMod { Manifest = new ModManifest { ID = "other", Name = "Other MOD" } };
#if AUDIT_COLDLOCALE
        if (GuardOrder == "after") EnableGuard();
        return AuditColdLocale(mod, entry, harmony, package, otherMod, assetsLoaded);
#else
        assetsLoaded(otherMod);
        Action loadAssets = delegate { assetsLoaded(package); };
        if (language == "ru")
            Check(RotorPrice() == 71, "First quote loads the registered package before its own asset event");
        else
        {
            loadAssets();
            var before = File.ReadAllText("Balance.json");
            try
            {
                File.WriteAllText("Balance.json", "{}");
                loadAssets();
                Check(RotorPrice() == 71, "Own assets load the file before the first quote; duplicate asset events keep that snapshot");
            }
            finally { File.WriteAllText("Balance.json", before); }
        }
        var directory = StandIn<ModItemDirectory>();
        var factories = new Dictionary<string, Func<GameItem>>();
        AccessTools.Property(typeof(ModItemDirectory), "factoryDictionary").SetValue(directory, factories, null);
        var register = (Action<ModItemDirectory>)AccessTools.Field(typeof(ModHook), "OnModItemDirectoryInit").GetValue(null);
        register(directory);
        register(directory);
        bool hasSaveReader = mod.GetType(ModId + ".November2026Save") != null;
        string[] retiredBottles = { "PE_raw_pe_antibiotic", "PE_raw_pe_salve", "PE_raw_synaprest", "PE_raw_pe_immunivax",
            "PE_raw_pe_oxymo", "PE_reducing_agent", "PE_caffeine_solution", "PE_stabilizer_solution", "PE_fanta_solution", "PE_fat_solution" };
        Check(!retiredBottles.Any(factories.ContainsKey), "All ten retired reagent bottle IDs stay out of the item directory");
        Check(factories.ContainsKey("PE_centrifuge") && !factories.ContainsKey("large_purple_injector") &&
            factories.ContainsKey("PE_immunivax") == hasSaveReader && factories.ContainsKey("PE_book_2") == hasSaveReader,
            "Transition packages register the historical injector and notes; vanilla owns the canonical injector");
        Check(recipeLookups == 0 && liquidLookups == 0, "Own assets and directory stay cold while localization is pending");
        if (language == "en") { Ready = true; SelectLanguage(language); }
        Check(language == "en" ? HasOxymo() : recipeLookups == 0 && liquidLookups == 0,
            "Chemistry waits for the current locale before registering ingredients");
        Check(harmony.GetPatchedMethods().Select(m => m.DeclaringType).OrderBy(t => t.Name)
            .SequenceEqual(new[] { typeof(ModConfigWindow), typeof(NetworkUpgrade) }), "Only settings and network definitions are installed in the main menu");

#if AUDIT_LIFECYCLE
        return AuditLifecycle(language, harmony, mod, entry, loadAssets);
#elif AUDIT_FAULTS
        return AuditFaults(language, harmony, mod, entry, loadAssets);
#else
        return CheckGame(language, harmony, mod, entry, package, settings, headless, loadAssets, otherMod);
#endif
#endif
    }

    private static string unavailableTarget;
    private static void SimulateChangedTarget(Type __0, string __1)
    {
        if (__1 == unavailableTarget) throw new MissingMethodException(__0.FullName, __1);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int CheckGame(string language, Harmony harmony, Assembly mod, IMod entry, LoadedMod package,
        LocalizationSettings settings, Harmony headless, Action loadAssets, LoadedMod otherMod)
    {
        var manifest = package.Manifest;
        // An unrelated consumer is allowed to initialize the original English recipes first.
        var stockRecipes = ChemFinisherRecipe.InitRecipes().ToArray();
        var foreignRecipe = new ChemFinisherRecipe { identifier = "other_mod_product", displayName = "Custom label" };
        ChemFinisherRecipe.chemFinisherRecipes.Add(foreignRecipe);
        var coffee = ChemFinisherRecipe.GetRecipeById("caffeine_pill");
        Check(coffee.displayName == "en:item_caffeine_pill_name", "Foreign first read cached the English name");
        coffee.requiredVolume = 4321;
        var renamed = ChemFinisherRecipe.GetRecipeById(stockRecipes.First(r => r.identifier != coffee.identifier).identifier);
        renamed.displayName = "Other mod's original recipe";
        var difficulty = AccessTools.Method(typeof(ModHook), "FireOnDifficultyApplied");
        unavailableTarget = language == "zh" ? "MayStack" : language == "en" ? "GetTypeDisplayName" : "GetTooltipBasic";
        var changed = new Harmony("test.changed.target");
        var add = mod.GetType(ModId + ".StorePatches+PatchBatch").GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(m => m.Name == "Add" && m.GetParameters()[0].ParameterType == typeof(Type));
        changed.Patch(add, prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(SimulateChangedTarget)));
        difficulty.Invoke(null, new object[] { "normal" });
        bool Installed(string target) => harmony.GetPatchedMethods().Any(method => method.Name == target);
        Check(Installed("DecodeNodesInternal") && Installed("HandleMicrobeHeat") && Installed("IsClientRefusingItem") && !Installed("GetTooltipBasic"),
            "Difficulty installs chemistry and trade before inventory presentation");
        var balance = AccessTools.Property(mod.GetType(ModId + ".Settings"), "Current").GetValue(null);
        var prices = AccessTools.Field(balance.GetType(), "Prices").GetValue(balance);
        Check((int)AccessTools.Field(prices.GetType(), "CentrifugePrice").GetValue(prices) == 71,
            "Difficulty uses the configured balance even when the package asset event is late");
        Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(MedsItemDirectory), "Injector")).Owners.Contains(Owner) &&
            Installed("CanOutput") == Ready, "Factories precede starting items and recipe installation waits for localization");
        GameItem earlyInjector = null;
        if (language == "ru")
        {
            var native = NewItem("large_purple_injector");
            earlyInjector = native;
            int beforeWater = liquidLookups;
            native.uniqueId = 713;
            AccessTools.Method(mod.GetType(ModId + ".Immunivax"), "Postfix").Invoke(null, new object[] { native });
            Check(native.state.GetTag("CURRENT_PART_PE_IMMUNIVAX").GetInt() == 2400 && liquidLookups == beforeWater,
                "Starting dose persists its numeric composition before liquid initialization: active=" + native.state.GetTag("CURRENT_PART_PE_IMMUNIVAX").GetInt() + ", water=" + beforeWater + "/" + liquidLookups);
        }
        var tickType = mod.GetType(ModId + ".ExpansionTick", true);
        var tick = (Action)Delegate.CreateDelegate(typeof(Action), FormatterServices.GetUninitializedObject(tickType),
            AccessTools.Method(tickType, "Update"));
        var loaded = (Action)AccessTools.Field(typeof(ModHook), "OnGameLoadedLate").GetValue(null);
        var newGame = (Action<string>)AccessTools.Field(typeof(ModHook), "OnNewGameStarted").GetValue(null);
        Action startGame = delegate { newGame("probe"); };
        (language == "zh" ? loaded : startGame)();
        Check((bool)AccessTools.Field(entry.GetType(), "sessionReady").GetValue(entry) && !Installed(unavailableTarget) &&
            Installed("CanIngotTarget") && Installed("CanEditLabel") && Installed("HandleMicrobeHeat") && Installed("IsClientRefusingItem"),
            "An unavailable " + unavailableTarget + " leaves inventory recovery, expansion, labels, trade and reactions active");
        tick();
        Check(earlyGradeLookups == 0, "Loading waits for Unity localization");
        if (language != Locale)
        {
            Ready = true;
            tick();
            Check(earlyGradeLookups == 0, "The temporary English locale does not initialize quality tables");
        }
        Ready = true;
        if (language == "ru")
        {
            Locale = language;
            SelectedLocale.Identifier = new UnityEngine.Localization.LocaleIdentifier(language);
            Check(LocaleOperations.Replace(), "Released initialization handles report done while their replacements are valid");
            LocaleOperations.TablesReady = false;
            localeRetry();
            Check(!Installed("CanOutput"), "Pending string tables defer the finisher hook");
            LocaleOperations.TablesReady = true;
            localeRetry();
            Check(ChemicalHelper.GetTotalVolume(earlyInjector) == 4000 && ChemicalProductHelper.GetPurity(earlyInjector) == 60,
                "Deferred starting stock retains its original dose");
            loadAssets();
        }
        else SelectLanguage(language);
        Check(Installed("OnLiquidChanged") && Installed("CreateCustomerConfrontDialog"), "Localized hooks install independently of failed feature groups");
        changed.UnpatchAll(changed.Id);
        // 1.0.2 refreshes stock names on a locale event. The deferred ru path above only retries the tables.
        bool nativeRefresh = ModHelper.IsGameVersionAtLeast("1.0.2");
        CheckFinisherNames(stockRecipes, nativeRefresh && language != "ru" ? null : renamed);
        var ownedRow = ChemFinisherRecipe.GetRecipeById("large_purple_injector");
        var lostLiquid = Liquid.LiquidDict["pe_salve"];
        var colors = new[] { "pe_antibiotic", "pe_oxymo", "pe_salve", "pe_immunivax" }.Select(id => Liquid.LiquidDict[id].color).ToArray();
        Check(colors.Distinct().Count() == colors.Length, "The four new solid ingredients have distinct fill colors");
        lostLiquid.color = "123456";
        Liquid.LiquidDict.Remove("pe_salve");
        ChemFinisherRecipe.chemFinisherRecipes.Remove(ownedRow);
        loadAssets();
        Check(ReferenceEquals(lostLiquid, Liquid.LiquidDict["pe_salve"]) && lostLiquid.color == "123456" &&
            Liquid.Liquids.Count(x => x.identifier == "pe_salve") == 1 &&
            ChemFinisherRecipe.chemFinisherRecipes.Count(x => x.identifier == "large_purple_injector") == 1 &&
            ChemFinisherRecipe.GetRecipeById("large_purple_injector").displayName == Translate("item_large_purple_injector_name"),
            "A registry reset in the same language restores the missing rows exactly once");
        Check(ChemFinisherRecipe.GetRecipeById("phagimycin_pill") == null, "Licensed medicine has no mod finisher recipe");
        Check(manifest.Name == package.Localization[language]["mod_name"], "Menu title on " + language + " startup");
        loadAssets();
        tick();
        difficulty.Invoke(null, new object[] { "normal" });
        (language == "zh" ? startGame : loaded)();
        tick();
        Check(Installed(unavailableTarget) && harmony.GetPatchedMethods().All(target => {
            var patches = Harmony.GetPatchInfo(target);
            return patches.Prefixes.Concat(patches.Postfixes).Concat(patches.Transpilers).Concat(patches.Finalizers)
                .Where(p => p.owner == Owner).GroupBy(p => p.PatchMethod).All(g => g.Count() == 1);
        }), "Repeated difficulty and inventory events install each hook only once");
        foreach (var target in harmony.GetPatchedMethods())
        {
            var patches = Harmony.GetPatchInfo(target);
            var applied = patches.Prefixes.Concat(patches.Postfixes).Concat(patches.Transpilers).Concat(patches.Finalizers)
                .Where(p => p.owner == Owner).Select(p => p.PatchMethod).ToArray();
            foreach (var type in applied.Select(method => method.DeclaringType).Distinct())
            {
                var expected = type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly)
                    .Where(method => new[] { "Prefix", "Postfix", "Transpiler", "Finalizer" }.Contains(method.Name));
                Check(expected.All(method => applied.Contains(method)), "All declared hook kinds installed for " + type.Name);
            }
        }
#if AUDIT_CHEMISTRY
        AuditChemistry();
        return 0;
#elif AUDIT_ITEMS
        AuditItems();
        return 0;
#elif AUDIT_SUPPLY
        AuditSupply();
        return 0;
#elif AUDIT_COVERAGE
        return AuditCoverage(harmony, mod, package.Localization[language], headless, tick);
#elif AUDIT_CHEMISTRYCOLD
        return AuditColdComparison(harmony);
#else
        var translations = package.Localization[language];
        CheckAfterLoad(mod, translations);
        CheckGuideAndReadout(mod, translations);
        CheckBalanceFiles(mod);
        if (language == "zh")
        {
            CheckTrayExpansion(mod, headless);
            CheckRetiredClaims(harmony);
            CheckProductionAtTierZero();
            CheckStockEvents(mod, tick);
            CheckMotionWakeup(mod, tick);
        }
        string nextLanguage = language == "ru" ? "en" : "ru";
        MachineWindowProbe.Check(mod, package, SelectLanguage, language, nextLanguage);
        CheckFinisherNames(stockRecipes, nativeRefresh ? null : renamed);
        Check(ReferenceEquals(ChemFinisherRecipe.GetRecipeById("caffeine_pill"), coffee) && coffee.requiredVolume == 4321 &&
            ChemFinisherRecipe.GetRecipeById(foreignRecipe.identifier) == foreignRecipe && foreignRecipe.displayName == "Custom label",
            "Refreshing names preserves live recipe settings and another mod's label");
        Check(manifest.Name == package.Localization[nextLanguage]["mod_name"], "Menu title after switching to " + nextLanguage);
        SelectLanguage("fr");
        Check(manifest.Name == package.Localization["fr"]["mod_name"], "Menu title switches to French");
        SelectLanguage("es");
        Check(manifest.Name == package.Localization["es"]["mod_name"], "Menu title switches to Spanish");
        SelectLanguage("de");
        Check(manifest.Name == package.Localization["de"]["mod_name"], "Menu title switches to German");
        SelectLanguage("ja");
        Check(manifest.Name == package.Localization["ja"]["mod_name"], "Menu title switches to Japanese");
        SelectLanguage("pl");
        Check(manifest.Name == package.Localization["pl"]["mod_name"], "Menu title switches to Polish");
        SelectLanguage("qaa"); // Private-use test locale with no translation in the package.
        Check(manifest.Name == package.Localization["en"]["mod_name"], "Untranslated menu title falls back to English");
        entry.OnDisable();
        bool hasSubscribers = (bool)AccessTools.Property(typeof(LocalizationSettings), "HasSelectedLocaleChangedSubscribers")
            .GetValue(settings, null);
        Check(!(bool)AccessTools.Field(entry.GetType(), "watchingLocale").GetValue(entry) && hasSubscribers == nativeRefresh,
            "Disabling stops the MOD's locale watch and preserves native listeners");
        SelectLanguage("ru");
        Check(manifest.Name == "专利药制作与认证" && otherMod.Manifest.Name == "Other MOD",
            "Disabling restores the packaged title and later language changes leave it intact");
        // Mirror the loader removing this Harmony owner after the disable hook.
        harmony.UnpatchAll(Owner);
        harmony.PatchAll(mod);
        string savedBalance = File.ReadAllText("Balance.json");
        try
        {
            File.WriteAllText("Balance.json", "{\"Prices\":{\"CentrifugePrice\":93}}");
            entry.OnEnable();
            Check((int)AccessTools.Property(mod.GetType(ModId + ".Centrifuge"), "Price").GetValue(null) == 93,
                "Re-enabling with the package already registered picks up a new balance file");
        }
        finally { File.WriteAllText("Balance.json", savedBalance); }
        var recheck = new Harmony("test.locale.recheck");
        int beforeRecheck = localeDelays;
        WantedLocale = language == "en" ? "unavailable-locale" : Locale;

        var assets = (Action<LoadedMod>)AccessTools.Field(typeof(ModHook), "OnModAssetsLoaded").GetValue(null);
        assets(package);
        difficulty.Invoke(null, new object[] { "normal" });
        ((Action)AccessTools.Field(typeof(ModHook), "OnGameLoadedLate").GetValue(null))();
        if (language == "en")
        {
            var wait = AccessTools.Property(mod.GetType(ModId + ".StorePatches"), "WaitingForLocale");
            assets(package);
            Check((bool)wait.GetValue(null, null) && localeDelays == beforeRecheck + 1 &&
                (bool)AccessTools.Field(entry.GetType(), "sessionReady").GetValue(entry),
                "Mismatched selected locale schedules one recheck after completing numeric session recovery");
            localeRetry();
            Check(!(bool)wait.GetValue(null, null) && Installed("OnLiquidChanged") && localeDelays == beforeRecheck + 1,
                "A persistent language override finalizes the selected locale once");
            recheck.UnpatchAll(recheck.Id);
        }
        Check(Installed("IsClientRefusingItem") && Installed("GetTooltipBasic") && Liquid.Liquids.Count(l => l.identifier == "pe_immunivax") == 1 &&
            ChemFinisherRecipe.chemFinisherRecipes.Count(r => r.identifier == "large_purple_injector") == 1,
            "A fresh enable restores a single registration after removing this owner's resources and hooks");
        entry.OnDisable();
        if (language != "ru")
        {
            harmony.UnpatchAll(Owner);
            harmony.PatchAll(mod);
            entry.OnEnable();
            WantedLocale = Locale;
            unavailableTarget = language == "zh" ? "IntroduceImpurity" : "HandleDreamCapExtractDegradation";
            changed.Patch(add, prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(SimulateChangedTarget)));
            assets(package);
            difficulty.Invoke(null, new object[] { "normal" });
            ((Action)AccessTools.Field(typeof(ModHook), "OnGameLoadedLate").GetValue(null))();
            if (language == "zh")
                Check(!Installed("IntroduceImpurity") && Installed("CanOutput") && Installed("IsClientRefusingItem") &&
                    ChemFinisherRecipe.GetRecipeById("large_purple_injector") == null && ChemFinisherRecipe.GetRecipeById("salve") != null,
                    "Unavailable origin marking removes only patent recipe rows and retains ordinary production and trade");
            else
                Check(!Installed(unavailableTarget) && Installed("HandleMethylolHeatReaction") && Installed("HandleMicrobeHeat") &&
                    Installed("IntroduceImpurity"), "One changed bottle reaction leaves all other production paths installed");
            changed.UnpatchAll(changed.Id);
            entry.OnDisable();
        }
        if (language == "zh")
        {
            harmony.UnpatchAll(Owner);
            harmony.PatchAll(mod);
            SelectLanguage("zh");
            WantedLocale = "zh";
            coffee.displayName = "en:item_caffeine_pill_name";
            renamed.displayName = "Other mod's original recipe";
            entry.OnEnable();
            assets(package);
            difficulty.Invoke(null, new object[] { "normal" });
            ((Action)AccessTools.Field(typeof(ModHook), "OnGameLoadedLate").GetValue(null))();
            Check(coffee.displayName == "zh:item_caffeine_pill_name" &&
                renamed.displayName == "Other mod's original recipe",
                "Main-menu switch to Chinese still refreshes a previously cached English native recipe");
            entry.OnDisable();
        }
        return 0;
#endif
    }

    // Get is backed by Translate. Allow item-name lookups through the game's GetLocalizedOrDefault as well.
    private static bool HasItemName(string __0, string __1, ref bool __result)
    {
        if (__0 == "ClientName" && __1.StartsWith("corpo_name_")) { __result = false; return false; }
        if (__0 != "Item" || !__1.StartsWith("item_") || !__1.EndsWith("_name")) return true;
        __result = true;
        return false;
    }

    private static void CheckFinisherNames(ChemFinisherRecipe[] stock, ChemFinisherRecipe renamed)
    {
        foreach (var recipe in stock)
            Check(ChemFinisherRecipe.GetRecipeById(recipe.identifier).displayName ==
                (recipe.identifier == renamed?.identifier ? "Other mod's original recipe" : Translate("item_" + recipe.identifier + "_name")),
                Locale + " finisher shows the current item name for " + recipe.identifier);
        Check(ChemFinisherRecipe.GetRecipeById("salve").displayName == Translate("item_salve_name") &&
            ChemFinisherRecipe.GetRecipeById("large_purple_injector").displayName == Translate("item_large_purple_injector_name"),
            Locale + " finisher resolves added recipes from the game and mod tables");
    }

    private static void SelectLanguage(string language)
    {
        Locale = language;
        SelectedLocale.Identifier = new UnityEngine.Localization.LocaleIdentifier(language);
        AccessTools.Method(typeof(LocalizationSettings), "InvokeSelectedLocaleChanged")
            .Invoke(LocalizationSettings.Instance, new object[] { SelectedLocale });
    }

    private static Func<GameItem, bool> WaterPreference(string factory)
    {
        // Call the exact captured buying predicate, independently of random visitor generation.
        var type = typeof(StoreClientListEvent).GetNestedType("<>c", BindingFlags.NonPublic);
        var method = type.GetMethods(AccessTools.all).Single(m => m.Name.StartsWith("<" + factory + ">") &&
            m.ReturnType == typeof(bool) && m.GetParameters().Length == 1 &&
            m.GetParameters()[0].ParameterType == typeof(GameItem));
        return (Func<GameItem, bool>)Delegate.CreateDelegate(typeof(Func<GameItem, bool>),
            Activator.CreateInstance(type, true), method);
    }

    private static void CheckGuideAndReadout(Assembly mod, Dictionary<string, string> text)
    {
        if (UsesDecimalComma)
        {
            var volume = AccessTools.Method(mod.GetType(ModId + ".L"), "Millilitres");
            string expected = Locale switch { "ru" => "3,777 мл", "pl" => "3,777\u00a0ml", _ => "3,777\u00a0mL" };
            Check((string)volume.Invoke(null, new object[] { 3777 }) == expected,
                Locale + " fractional volumes use the game language and the localized unit");
        }
        var book = ModHelper.ParsePaperBook(File.ReadAllText("certification_guide.json"));
        var edition = AccessTools.Method(mod.GetType(ModId + ".PharmaGuide"), "Edition");
        var ui = (PaperUI)FormatterServices.GetUninitializedObject(typeof(PaperUI));
        AccessTools.Field(typeof(PaperUI), "<ModId>k__BackingField").SetValue(ui, ModId);
        string[] titles = { "guide_r_pill_title", "guide_r_oxymo_title", "guide_r_naloxgone_title", "liq_salve", "guide_r_immunivax_title", "guide_r_blueblood_title", "guide_r_synaprest_title" };
        string[] fixedPages = { "chemist_foreword", "chemist_foreword_continued", "分离、成型与认证", "专利药与厂牌", "专利药与厂牌（续）", "帕斯泰尔公司", "同位素与联网登记" };
        foreach (int tier in new[] { 2, 3, 4 })
        {
            book = (PaperBookData)edition.Invoke(null, new object[] { book, tier });
            int count = tier == 2 ? 3 : tier == 3 ? 6 : 7;
            Check(book.pages.Select(p => p.name).Take(fixedPages.Length).SequenceEqual(fixedPages) &&
                book.pages.Skip(fixedPages.Length).Select(p => p.slots["title"]).SequenceEqual(titles.Take(count).Select(k => text[k])),
                Locale + " guide unlocks the translated recipes at tier " + tier);
        }
        string salveRange = string.Format(text["guide_temp_range"], 100, 120);
        Check(book.pages.Single(p => p.name == "salve").slots["reaction"] ==
            string.Format(text["guide_r_salve_react"], salveRange, 20, 2, text["liq_salve"]),
            Locale + " salve recipe shows " + salveRange + ", a 20-second hold and a two-part yield");
        Check(book.pages.Single(p => p.name == "synaprest").slots["reaction"].Contains("2"), Locale + " Synaprest recipe shows its two-part yield");
        var blueBlood = book.pages.Single(p => p.name == "blueblood");
        Check(book.pages.Single(p => p.name == "synaprest").slots["reaction"].Contains("10") &&
            book.pages.Single(p => p.name == "naloxgone").slots["reaction"].Contains("10") &&
            blueBlood.slots["reaction"].Split(new[] { "20" }, StringSplitOptions.None).Length == 3,
            Locale + " guide gives both ten-second recipes and both twenty-second Blue Blood stages");
        var liquid = Liquid.LiquidDict["pe_biogel"];
        Check(liquid.displayName == text["liq_biogel"] && blueBlood.slots["reaction"].Contains(liquid.displayName) &&
            blueBlood.slots["forming"].Contains(liquid.displayName) && blueBlood.slots["materials"] == text["guide_r_blueblood_mat"] &&
            blueBlood.slots["certification"] == text["guide_cert_blueblood"], Locale + " Blue Blood uses its localized liquid name on the existing ingredient ID and recipe page");
        Check(book.pages.Single(p => p.name == "oxymo").slots["materials"] == text["guide_r_oxymo_mat"] &&
            text["guide_r_oxymo_mat"].Contains("\n"), Locale + " Oxymo puts the acid on its own line");
        var isotopePage = book.pages.Single(p => p.name == "同位素与联网登记");
        var equipment = book.pages.Single(p => p.name == "分离、成型与认证");
        Check(equipment.slots["guide_p3_cent_coarse"] == string.Format(text["guide_p3_cent_coarse"], ExpectedPercent("0"), ExpectedPercent("+80"), ExpectedPercent("+130")) &&
            equipment.slots["guide_p3_cent_fine"] == string.Format(text["guide_p3_cent_fine"], ExpectedPercent("+160"), ExpectedPercent("+170"), ExpectedPercent("+175")) &&
            equipment.slots.ContainsKey("guide_p1_trade"), Locale + " equipment page lists the six separation gates and sale terms");
        var paragraphs = isotopePage.elements.Where(e => e.type == "text" && e.style == "body").ToArray();
        Check(paragraphs.Select(e => ui.ResolveText(e, isotopePage)).SequenceEqual(new[] {
                text["guide_p2_print"], text["guide_p2_buyers"], text["guide_p2_iso_use"], string.Format(text["guide_p2_reg_use"], 100) }),
            Locale + " isotope page contains exactly the four authored paragraphs in reading order");
        var chip = isotopePage.elements.Single(e => e.sprite == ModId + ":pe_network_chip");
        var registry = paragraphs.Last();
        Check(chip.x + chip.w < registry.x && chip.y >= registry.y && chip.y + chip.h <= registry.y + registry.h,
            "The illustrated chip is to the left of the registration instructions");
        foreach (var page in book.pages)
        {
            var elements = page.elements.Concat(book.chrome);
            if (!string.IsNullOrEmpty(page.template)) elements = elements.Concat(book.GetTemplate(page.template).elements);
            foreach (var element in elements.Where(e => !string.IsNullOrEmpty(e.loc) || (!e.IsImage && !string.IsNullOrEmpty(e.slot))))
            {
                string line = ui.ResolveText(element, page);
                bool valid = !string.IsNullOrEmpty(element.loc) ? line == text[element.loc] :
                    !string.IsNullOrWhiteSpace(line) && !line.Contains("{") &&
                    (Locale != "ru" || element.slot == "title" || element.slot.EndsWith("_quality") || line.Any(c => c >= '\u0400' && c <= '\u04ff'));
                if (element.loc == "guide_foreword_monopoly" || element.loc == "guide_foreword_cost")
                    valid &= line.Contains("\n") && !line.Contains("\\n");
                if (!valid) throw new Exception(Locale + " guide: " + page.name + "/" + element.id + " = " + line);
            }
        }
        Console.WriteLine("OK  " + Locale + " paper reader resolves all " + book.pages.Count + " pages");
        CheckOpenGuide(mod);
        string readout = (string)AccessTools.Method(mod.GetType(ModId + ".CertificateMachine"), "CapabilityText")
            .Invoke(null, new object[] { 100, 120 });
        Check(new[] { "drug_phagimycin_short", "drug_oxymo_short", "drug_immunivax_short", "drug_synaprest_short", "drug_naloxgone_short", "drug_blueblood_short" }
            .All(k => readout.Contains(text[k])), Locale + " certifier lists all six patent medicines");
        if (Locale == "ja")
        {
            var section = readout.Substring(0, readout.IndexOf("</color>", StringComparison.Ordinal));
            var lines = System.Text.RegularExpressions.Regex.Replace(section, "<[^>]+>", "").Split('\n');
            Check(lines.Length > 1 && lines.All(line => line.Length <= 25 && !line.StartsWith("、")) &&
                blueBlood.slots["reaction"].Contains("2倍"), "Japanese readout wraps between names; the handbook uses the Japanese numeric multiplier");
        }
        if (Locale == "pl")
        {
            var tip = AccessTools.Method(mod.GetType(ModId + ".CertificateMachine"), "CertificationTip");
            var print = Enum.Parse(tip.GetParameters()[0].ParameterType, "Print");
            var batch = Activator.CreateInstance(mod.GetType(ModId + ".CertifierBatch"), true);
            var countField = AccessTools.Field(batch.GetType(), "Count");
            foreach (long count in new long[] { 0, 1, 2, 5, 12, 22 })
            {
                countField.SetValue(batch, count);
                string actual = (string)tip.Invoke(null, new object[] { print, "Ashvin Medical", batch });
                string quantity = count == 0 ? "Partia: leki w podajniku" : "Liczba dawek: " + count;
                Check(actual == "Nanieś logo na leki. Producent: Ashvin Medical\n" + quantity,
                    "Polish certifier renders the quantity for " + count + " doses: " + quantity);
            }
        }
    }

    private static int guideTier;
    private static bool GuideTier(ref int __result) { __result = guideTier; return false; }
    private static bool ShowGuide(PaperUI __instance, ref PaperUI __result) { __result = __instance; return false; }
    private static bool GuideAlive(ref bool __result) { __result = true; return false; }

    private static void CheckOpenGuide(Assembly mod)
    {
        var hooks = new Harmony("test.guide.window");
        string originalLocale = Locale;
        const string id = "certification_guide";
        try
        {
            void Before(MethodBase target, string handler) => hooks.Patch(target, prefix: new HarmonyMethod(typeof(WaterQualityChecks), handler));
            Before(AccessTools.PropertyGetter(mod.GetType(ModId + ".ChemistUpgrades"), "Tier"), nameof(GuideTier));
            Before(AccessTools.Method(typeof(PaperUI), "Show"), nameof(ShowGuide));
            Before(AccessTools.PropertyGetter(typeof(PaperUI), "IsAlive"), nameof(GuideAlive));
            Before(AccessTools.Method(typeof(PaperUI), "Rebuild"), nameof(SkipRendering));
            Before(AccessTools.Method(typeof(PaperUI), "RefreshPage"), nameof(SkipRendering));
            var source = ModHelper.ParsePaperBook(File.ReadAllText("certification_guide.json"));
            source.sounds = false;
            ModHelper.RegisterPaperBook(ModId, source);
            guideTier = 2;
            var ui = ModHelper.OpenPaper(ModId, id);
            void CheckTypeSizes()
            {
                bool cjk = Locale is "zh" or "ja";
                var recipe = ui.Data.pages.Single(p => p.name == "oxymo");
                var body = ui.Data.GetTemplate("medicine_recipe").elements.Single(e => e.id == "materials_body");
                var header = recipe.elements.Single(e => e.id == "product_name");
                var appendix = ui.Data.pages.Single(p => p.name == "专利药与厂牌").elements.Single(e => e.id == "intro");
                Check(body.fontSize == (cjk ? 10f : 8f) && header.fontSize == (cjk ? 14f : 12f) &&
                    appendix.fontSize == (cjk ? 9f : 8f), Locale + " applies the correct recipe, title and appendix type sizes");
            }
            CheckTypeSizes();
            // Native ShowPage requires a live canvas root before it updates CurrentPage.
            var root = FormatterServices.GetUninitializedObject(typeof(UnityEngine.GameObject));
            AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(root, new IntPtr(1));
            AccessTools.PropertySetter(typeof(PaperUI), "Root").Invoke(ui, new object[] { root });
            PaperPageData Reading() => ui.Data.pages[ui.CurrentPage];
            Check(ui.CurrentPage == 0 && Reading().name == "chemist_foreword" && ui.PageCount == 10, "A newly opened tier II guide starts on the chemist's letter");
            ui.FlipTo(1);
            Check(Reading().name == "chemist_foreword_continued" && Reading().elements.Any(e => e.loc == "guide_foreword_closing"),
                "The letter continues on page two through its sign-off");
            ui.FlipTo(2);
            Check(Reading().name == "分离、成型与认证", "The equipment overview immediately follows the letter");
            ui.FlipTo(3);
            Check(Reading().name == "专利药与厂牌", "The master plates follow the equipment overview");
            ui.FlipTo(4);
            Check(Reading().slots.ContainsKey("ashvins_quality"), "Ashvin has the next brand page");
            ui.FlipTo(5);
            Check(Reading().slots.ContainsKey("pastel_quality"), "Pastel has the third brand page");
            guideTier = 4;
            AccessTools.Method(mod.GetType(ModId + ".PharmaGuide"), "RefreshOpen").Invoke(null, null);
            Check(ui.PageCount == 14 && ui.CurrentPage == 5 && Reading().name == "帕斯泰尔公司", "Unlocking recipes keeps the Pastel page open");
            for (int page = 10; page <= ui.PageCount; page++)
            {
                ui.FlipTo(page - 1);
                var counter = ui.Data.chrome.Single(e => e.action == "page_indicator");
                Check(ui.CurrentPage == page - 1 && !counter.wrap, Locale + " reaches page " + page + " with a single-line page indicator");
            }
            ui.FlipTo(7);
            Check(Reading().name == "pill", "Phagimycin is the first unlocked recipe on page eight");
            ui.FlipTo(8);
            string oldTitle = Reading().slots["title"];
            SelectLanguage(originalLocale == "ru" ? "zh" : "ru");
            CheckTypeSizes();
            Check(Reading().name == "oxymo" && Reading().slots["title"] != oldTitle, "Switching languages keeps and translates the open Oxymo recipe");
            ui.FlipTo(1);
            SelectLanguage(originalLocale);
            CheckTypeSizes();
            var title = Reading().elements.Single(e => e.loc == "guide_foreword_continued");
            Check(ui.CurrentPage == 1 && ui.ResolveText(title, Reading()) == ModHelper.GetLocalized(ModId, title.loc),
                "Switching back keeps and translates the second page of the letter");
        }
        finally
        {
            var open = ModHelper.GetOpenPaper(ModId, id);
            if (open != null) AccessTools.PropertySetter(typeof(PaperUI), "Root").Invoke(open, new object[] { null });
            ModHelper.ClosePaper(ModId, id);
            if (Locale != originalLocale) SelectLanguage(originalLocale);
            hooks.UnpatchAll(hooks.Id);
        }
    }

    private static void CheckBalanceFiles(Assembly mod)
    {
        // This is the probe's temporary package. Reload via the same ModHelper path as gameplay.
        const string file = "Balance.json";
        string original = File.ReadAllText(file);
        var settings = mod.GetType(ModId + ".Settings");
        var reset = AccessTools.Method(settings, "Reset");
        var catalog = AccessTools.Method(mod.GetType(ModId + ".RecipeSpec"), "Find");
        int Dose()
        {
            var recipe = catalog.Invoke(null, new object[] { "large_purple_injector" });
            return (int)AccessTools.Property(recipe.GetType(), "Volume").GetValue(recipe, null);
        }
        void Reload(string text) { File.WriteAllText(file, text); reset.Invoke(null, null); }
        try
        {
            File.Delete(file);
            reset.Invoke(null, null);
            Check(Dose() == 4000, "Missing file uses embedded default");
            Reload("{invalid");
            Check(Dose() == 4000, "Malformed JSON falls back");
            Reload("{\"RecipeRevision\":17,\"Recipes\":[{\"Id\":\"PE_immunivax\",\"Volume\":8000}]}");
            Check(Dose() == 4000, "Pre-18 configuration uses current defaults");
            var legacy = File.ReadAllText("Balance.Revision18.json");
            Reload(legacy);
            Check(Dose() == 4000 && File.ReadAllText(file) == legacy,
                "Revision 18 uses current defaults and leaves the user's file intact");
            var extra = "{\"Drugs\":{\"Immunivax\":{\"DoseUL\":4200,\"DsoeUL\":1480},\"Salve\":{\"MinimumPurity\":\"unused\"}}}";
            Reload(extra);
            Check(Dose() == 4200 && File.ReadAllText(file) == extra, "Unknown and inactive paths leave valid sparse settings effective and the file intact");
            Reload("{\"Drugs\":{\"Immunivax\":{\"doseUL\":8800},\"Salve\":{\"Value\":-8}},\"Prices\":{\"centrifugePrice\":999}}");
            var tuning = AccessTools.Property(settings, "Current").GetValue(null);
            var prices = AccessTools.Field(tuning.GetType(), "Prices").GetValue(tuning);
            Check(Dose() == 4000 && (int)AccessTools.Field(prices.GetType(), "CentrifugePrice").GetValue(prices) == 400,
                "Wrong-case dose and price names cannot override canonical values");
            Reload("{\"Certifier\":{\"EfficiencyStep\":0},\"Drugs\":{\"Immunivax\":{\"DoseUL\":7000}}}");
            Check(Dose() == 4000, "Invalid division step rejects entire configuration");
            Reload("{\"Drugs\":{\"Immunivax\":{\"DoseUL\":7000}},\"Certifier\":{\"IrradiationUL\":29,\"ExtractionUL\":31},\"Trade\":{\"AnalyzerPricePercent\":83},\"Reactions\":{\"Oxymo\":{\"FastTemperature\":57,\"FastPercent\":17},\"Phagimycin\":{\"StartUL\":3250}}}");
            Check(Dose() == 7000, "New sparse tuning overrides only selected values");
            File.WriteAllText(file, "{}");
            Check(Dose() == 7000, "Editing the file after a successful read does not change an active session");
            var ratingsType = mod.GetType(ModId + ".CertifierBatchAdapter");
            int Gain() {
                var ratings = AccessTools.Method(ratingsType, "Ratings").Invoke(null, new object[] { 50, 0, 0 });
                return (int)AccessTools.Field(ratings.GetType(), "NightGain").GetValue(ratings);
            }
            Check(Gain() == 100, "Default +50% performance grants an entire registration overnight");
            var moduleEffect = AccessTools.Method(mod.GetType(ModId + ".CertificateMachine"), "ModuleEffect");
            string Effect(string tag, int bonus) => (string)moduleEffect.Invoke(null, new object[] { tag, bonus });
            Check(Effect(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT, 10).Contains(ExpectedPercent(UsesDecimalComma ? "−6,9" : "−6.9")),
                Locale + " module tooltip formats the actual reduction from 29 to 27 isotope units");
            var source = ModHelper.ParsePaperBook(File.ReadAllText("certification_guide.json"));
            var edition = (PaperBookData)AccessTools.Method(mod.GetType(ModId + ".PharmaGuide"), "Edition").Invoke(null, new object[] { source, 4 });
            var slots = edition.pages.SelectMany(p => p.slots).ToList();
            var oxymo = edition.pages.Find(p => p.name == "oxymo").slots["reaction"];
            var pillMaterials = edition.pages.Find(p => p.name == "pill").slots["materials"].Split('\n');
            string minimum = Locale switch
            {
                "ja" => "3.25mL",
                "ru" => "3,25 мл",
                "pl" => "3,25\u00a0ml",
                "de" or "es" or "fr" => "3,25\u00a0mL",
                _ => "3.25 mL"
            };
            Check(oxymo.Contains("57") && !oxymo.Contains("17%") && pillMaterials.Length == 2 &&
                pillMaterials.All(line => line.Contains(minimum)),
                Locale + " renders the configured Oxymo fast temperature and minimum volume for both extract and catalyst");
            Check(edition.pages.Find(p => p.name == "immunivax").slots["forming"].Contains("7") && slots.Single(k => k.Key == "guide_p1_trade").Value.Contains(ExpectedPercent("83")),
                Locale + " renders the configured dose and quote in the handbook");
            Reload("{\"Certifier\":{\"BaseNightGain\":40,\"NightGainPerPerformance\":2}}");
            Check(Gain() == 140, "Changing the base and performance increment independently updates nightly work");
            Check(Effect(ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT, 50).Contains("+100"),
                Locale + " module tooltip reports the configured 100 extra points above the 40-point base");
            var tunedGuide = (PaperBookData)AccessTools.Method(mod.GetType(ModId + ".PharmaGuide"), "Edition").Invoke(null, new object[] { source, 4 });
            var registration = tunedGuide.pages.SelectMany(p => p.slots).Single(k => k.Key == "guide_p2_reg_use");
            Check(registration.Value.Contains("100") && registration.Value == slots.Single(k => k.Key == registration.Key).Value,
                Locale + " changing the nightly rate preserves the guide's points per registration");
        }
        finally { Reload(original); }
    }

    private static GameItemElement NewItem(string identifier)
    {
        var item = (GameItemElement)FormatterServices.GetUninitializedObject(typeof(GameItemElement));
        typeof(GameItem).GetConstructors(AccessTools.all).Single(c => c.GetParameters().Length == 2)
            .Invoke(item, new object[] { identifier, null });
        AccessTools.Field(typeof(GameItemElement), "validateLock").SetValue(item, true);
        return item;
    }

    private static bool SkipRendering() { return false; }

    private static T StandIn<T>() where T : class
    {
        var value = (T)FormatterServices.GetUninitializedObject(typeof(T));
        if (value is UnityEngine.Object)
            AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(value, new IntPtr(1));
        return value;
    }

    private static void CheckMotionWakeup(Assembly mod, Action frame)
    {
        var motion = mod.GetType(ModId + ".MachineMotion");
        var settingField = AccessTools.Field(motion, "setting");
        var oldSetting = settingField.GetValue(null);
        var setting = StandIn<ConfigEntry<string>>();
        settingField.SetValue(null, setting);
        var changeMode = AccessTools.Method(typeof(ConfigEntry<string>), "ApplyValue");
        AccessTools.Method(motion, "WatchConfig").Invoke(null, null);
        var machine = NewItem("PE_centrifuge");
        AccessTools.Field(typeof(GameItemElement), "<handler>k__BackingField").SetValue(machine, StandIn<TreeNodeRender>());
        try
        {
            AccessTools.Method(motion, "Track").Invoke(null, new object[] { machine });
            bool Awake() => (bool)AccessTools.Property(motion, "NeedsUpdate").GetValue(null, null);
            Check(Awake(), "Creating a live machine registers its animation view");
            void Select(string mode) { changeMode.Invoke(setting, new object[] { mode }); frame(); }
            Select("static");
            Check(!Awake(), "A tracked static machine puts the visual driver to sleep");
            Select("always");
            Check(Awake(), "Changing the stored mode wakes a continuously animated machine");
            Select("on_use");
            Check(!Awake(), "On-use mode sleeps between operations");
            AccessTools.Method(motion, "Play").Invoke(null, new object[] { machine });
            Check(Awake(), "An operation wakes animation without validating inventory slots");
            Select("follow_vanilla");
            Check(Awake(), "Follow mode without the companion mod keeps its continuous playback fallback");
        }
        finally
        {
            AccessTools.Method(motion, "Clear").Invoke(null, null);
            settingField.SetValue(null, oldSetting);
        }
    }

    private static GameItem finishedDose, gradedForAchievement;

    private static bool BlankFinisherOutput(string __0, ref GameItem __result)
    {
        __result = NewItem(__0);
        __result.EnableTag("CHEM_ITEM_TAG");
        GeneralHelper.SetItemOwned(__result);
        // Stock factory composition must be replaced by the mix taken from the bottle.
        ChemicalHelper.SetChemContentUL(__result, "starch", 1000);
        return false;
    }

    private static bool ReceiveFinishedDose(GameItem __1, ref int __result)
    {
        finishedDose = __1;
        __result = 1;
        return false;
    }

    private static bool RecordAchievementDose(GameItem __0)
    {
        gradedForAchievement = __0;
        return false;
    }

    private static void CheckProductionAtTierZero(bool fillerOnly = false)
    {
        var scene = new Harmony("test.finisher.scene");
        var playerField = AccessTools.Field(typeof(PlayerStore), "instance");
        var playerBefore = playerField.GetValue(null);
        var tracker = AccessTools.Field(typeof(AchievementTracker), "<Instance>k__BackingField");
        var trackerBefore = tracker.GetValue(null);
        try
        {
            void Before(MethodBase method, string handler) =>
                scene.Patch(method, prefix: new HarmonyMethod(typeof(WaterQualityChecks), handler));
            Before(AccessTools.Method(typeof(DirectoryMaster), nameof(DirectoryMaster.Item), new[] { typeof(string), typeof(bool) }),
                nameof(BlankFinisherOutput));
            Before(AccessTools.Method(typeof(SpriteHelper), nameof(SpriteHelper.UpdateWaterContainerSprite)), nameof(SkipRendering));
            Before(AccessTools.Method(typeof(GraphUtils), nameof(GraphUtils.TryAcceptAll)), nameof(ReceiveFinishedDose));
            Before(AccessTools.Method(typeof(AchievementTracker), nameof(AchievementTracker.CheckLabPure)), nameof(RecordAchievementDose));
            tracker.SetValue(null, StandIn<AchievementTracker>());
            var player = StandIn<PlayerStore>();
            player.networkUpgrade = new Dictionary<string, NetworkUpgrade>();
            playerField.SetValue(null, player);
            var callback = typeof(MachineChemFinisher).GetNestedTypes(AccessTools.all)
                .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.DeclaredOnly | BindingFlags.NonPublic | BindingFlags.Public))
                .Single(m => m.ReturnType == typeof(void) && m.GetParameters().Length == 0 &&
                    PatchProcessor.GetOriginalInstructions(m).Any(i => i.Calls(AccessTools.Method(typeof(MachineChemFinisher), nameof(MachineChemFinisher.IntroduceImpurity)))));
            var action = Activator.CreateInstance(callback.DeclaringType, true);
            var machine = NewItem("chem_finisher");
            var slot = StandIn<GameSlotInventory>();
            AccessTools.Field(callback.DeclaringType, "machine").SetValue(action, machine);
            AccessTools.Field(callback.DeclaringType, "containerSlot").SetValue(action, slot);
            AccessTools.Field(callback.DeclaringType, "outputGrid").SetValue(action, StandIn<GameGridInventory>());
            foreach (string id in new[] { "unlicensed_phagimycin_pill", "pink_injector", "salve", "large_purple_injector", "black_injector" })
            {
                var recipe = ChemFinisherRecipe.GetRecipeById(id);
                var bottle = NewItem("test_dry_bottle");
                bottle.EnableTag("LIQUID_CONTAINER_TAG");
                bottle.ModifyTag("LIQUID_CONTAINER_CAPACITY", tag => tag.Enable().SetInt(50000));
                ChemicalHelper.SetChemContentUL(bottle, fillerOnly ? "starch" : recipe.activeIngredientId, recipe.requiredVolume);
                Check(WaterHelper.GetTotalVolume(bottle) == recipe.requiredVolume, "Finisher input holds the requested dose for " + id);
                AccessTools.Field(typeof(GameSlotInventory), "currentItem").SetValue(slot, bottle);
                machine.ModifyTag("SELECTED_CHEM_ID_TAG", tag => tag.Enable().SetString(id));
                finishedDose = gradedForAchievement = null;
                callback.Invoke(action, null);
                Check(finishedDose?.identifier == id && ReferenceEquals(finishedDose, gradedForAchievement) &&
                    WaterHelper.GetTotalVolume(bottle) == 0 && ChemicalHelper.GetTotalVolume(finishedDose) == recipe.requiredVolume &&
                    Math.Abs(ChemicalProductHelper.GetPurity(finishedDose) - (fillerOnly ? 0 : 88)) < 0.001 &&
                    (!fillerOnly || ChemicalProductHelper.GetChemicalFeature(finishedDose).GetCurrentValueMod() == -96) &&
                    (id == "salve" || finishedDose.GetTagReadonly("PE_PHARMA_ORIGIN_V2").GetString() == "self"),
                    "Tier zero native finisher packs and grades one actual " + (fillerOnly ? "0%" : "88%") + " dose " + id);
            }
        }
        finally
        {
            scene.UnpatchAll(scene.Id);
            playerField.SetValue(null, playerBefore);
            tracker.SetValue(null, trackerBefore);
            finishedDose = gradedForAchievement = null;
        }
    }

    private static void CheckRetiredClaims(Harmony owner)
    {
        var targets = owner.GetPatchedMethods().ToArray();
        Check(!targets.Any(m => m.DeclaringType == typeof(SoldItem) && m.Name == nameof(SoldItem.TrackItem) ||
            m.DeclaringType == typeof(SoldItem) && m.Name == nameof(SoldItem.SelectEligibleChemicalItem) ||
            m.DeclaringType == typeof(ChemicalFeedbackHelper) && (m.Name == nameof(ChemicalFeedbackHelper.GetItemFeedbackLevel) ||
                m.Name == nameof(ChemicalFeedbackHelper.GenerateReaction)) ||
            m.DeclaringType == typeof(StoreClientListSpec) && m.Name == nameof(StoreClientListSpec.CreateChemicalFeedbackClient)),
            "Native feedback, selection, and payments have no certification claim patches");
        var playerField = AccessTools.Field(typeof(PlayerStore), "instance");
        var previous = playerField.GetValue(null);
        try
        {
            var player = StandIn<PlayerStore>();
            player.networkUpgrade = new Dictionary<string, NetworkUpgrade>();
            player.storeClientManager = new StoreClientManager();
            const string key = ModId + ":certificate_refund_v2_707";
            const string receipt = "{\"Sale\":{\"itemUniqueId\":707,\"soldPrice\":100},\"Units\":1,\"Reputation\":-4,\"Lines\":[\"historical\"]}";
            player.modData = new Dictionary<string, string> { [key] = receipt };
            playerField.SetValue(null, player);
            AccessTools.Method(typeof(ModHook), "FireOnDifficultyApplied").Invoke(null, new object[] { "normal" });
            foreach (string hook in new[] { "OnGameLoadedLate", "OnShutterOpenedLate", "OnWakingUpLate" })
                ((Action)AccessTools.Field(typeof(ModHook), hook).GetValue(null))();
            Check(player.modData[key] == receipt && player.storeClientManager.chemicalFeedbackStack.Count == 0 &&
                player.storeClientManager.clientStack.Count == 0, "An outstanding legacy claim stays dormant through loading, opening and waking");
        }
        finally { playerField.SetValue(null, previous); }
    }

    private static int progressReads, scheduled, chipsPlaced;
    private static Action pendingDelivery;
    private static GameGridInventory freeGiftInventory;
    private static int guidesPlaced;
    private static bool paperReady = true, placeholderGuide;
    private static bool GuideBookIds(string __0, ref List<string> __result)
    {
        if (__0 != ModId) return true;
        __result = paperReady ? new List<string> { "certification_guide" } : new List<string>();
        return false;
    }
    private static bool MakeGuide(string __0, ref GameItem __result)
    {
        if (__0 != ModId + "_certification_guide") return true;
        __result = NewItem(__0);
        AccessTools.Field(typeof(GameItemElement), "<handler>k__BackingField").SetValue(__result, StandIn<TreeNodeRender>());
        if (!placeholderGuide)
        {
            __result.EnableTag("GUIDE_PAPER_TAG");
            ModHelper.SetSource(__result, ModId, ModId);
            __result.onActivateSlotItemFunc = (item, inventory, marker) => {};
        }
        return false;
    }
    private static bool GiftSlot(GameGridInventory __instance, GameItem __0, ref SlotMarker __result)
    {
        if (__0.identifier != ModId + "_certification_guide") return true;
        __result = __instance == freeGiftInventory ? new SlotMarker { inventory = __instance, item = __0, numTransfer = 1 } : null;
        return false;
    }
    private static bool AcceptGuide(SlotMarker __instance, ref int __result)
    {
        if (__instance.item?.identifier != ModId + "_certification_guide") return true;
        AccessTools.Property(typeof(GameItem), "parentInventory").SetValue(__instance.item, __instance.inventory, null);
        guidesPlaced++;
        __result = 1;
        return false;
    }
    private static void ReadProgress(string __1) { if (__1 == "supplier_receipts_v1") progressReads++; }
    private static string SupplierReceiptFor(int day = -1, bool delivered = false)
    {
        string placed = day >= 0 ? "true" : "false";
        string doctor = "{\"Day\":" + day + ",\"Offer\":" + placed + ",\"Placed\":" + placed + "}";
        return "{\"CertificationGuideDelivered\":" + (delivered ? "true" : "false") +
            ",\"CentrifugeSale\":" + doctor + ",\"CertifierSale\":" + doctor +
            ",\"ChipOfferedDay\":-1,\"StockDay\":-1,\"StockVisit\":-1,\"StockTier\":0," +
            "\"StockItemIds\":[],\"StockOfferedIds\":[],\"StockDone\":false}";
    }
    private static bool CaptureDelay(float __1, Action __2, ref UnityEngine.Coroutine __result)
    {
        if (__1 != 0.5f) throw new Exception("Unexpected stock retry interval");
        scheduled++;
        pendingDelivery = __2;
        __result = StandIn<UnityEngine.Coroutine>();
        GC.SuppressFinalize(__result);
        return false;
    }
    private static bool MakeChip(ref GameItem __result) { __result = NewItem("PE_network_registration_chip"); return false; }
    private static bool PlaceChip(GameItem __0, ref bool __result)
    {
        if (__0.identifier != "PE_network_registration_chip") throw new Exception("Unexpected doctor stock");
        chipsPlaced++;
        __result = true;
        return false;
    }

    private static readonly List<string> chemistShelf = new List<string>();
    private static void AddCounterItem(string id, int columns)
    {
        var counter = EmporiumEntry.Instance.frontInvinvElement;
        int slot = counter.childItems.Count;
        var item = NewItem(id);
        item.SetShape(new GridShapeBuilder().SetDataFill(3, 3).SetPosition(slot % columns * 3, slot / columns * 3).Build());
        GeneralHelper.SetItemOwned(item, false);
        ((List<GameItem>)AccessTools.Field(typeof(GameGridInventory), "items").GetValue(counter)).Add(item);
        item.parentInventory = counter;
    }
    private static bool PlaceDoctorPlate(string __0, ref bool __result)
    {
        if (!__0.EndsWith("_certificate_master", StringComparison.Ordinal)) return true;
        AddCounterItem(__0, 3);
        __result = true;
        return false;
    }
    private static bool PlaceChemistOffer(string __0, ref bool __1, ref bool __result)
    {
        AddCounterItem(__0, 5);
        chemistShelf.Add(__0);
        // A placement callback can reopen the shop before the first receipt is committed.
        if (chemistShelf.Count == 1)
            ((Action)AccessTools.Field(typeof(ModHook), "OnShutterOpenedLate").GetValue(null))();
        __1 = false;
        __result = true;
        return false;
    }

    private static void CheckStockEvents(Assembly mod, Action frame)
    {
        var hooks = new Harmony("test.stock.scene");
        var shopField = AccessTools.Field(typeof(EmporiumEntry), "<Instance>k__BackingField");
        var dayField = AccessTools.Field(typeof(StoreStation), "instance");
        var playerField = AccessTools.Field(typeof(PlayerStore), "instance");
        var mapField = AccessTools.Field(typeof(MapUIManager), "<Instance>k__BackingField");
        var previousShop = shopField.GetValue(null);
        var previousDay = dayField.GetValue(null);
        var previousPlayer = playerField.GetValue(null);
        var previousMap = mapField.GetValue(null);
        try
        {
            void Before(MethodBase target, string handler) => hooks.Patch(target, prefix: new HarmonyMethod(typeof(WaterQualityChecks), handler));
            Before(AccessTools.Method(typeof(ModHelper), "GetModData"), "ReadProgress");
            Before(AccessTools.Method(typeof(ModHelper), "Delay"), "CaptureDelay");
            Before(AccessTools.Method(typeof(ModHelper), "GetPaperBookIds"), "GuideBookIds");
            Before(typeof(DirectoryMaster).GetMethods().Single(m => m.Name == "Create" && m.GetGenericArguments().Length == 1)
                .MakeGenericMethod(typeof(GameItem)), "MakeGuide");
            Before(AccessTools.Method(typeof(GameGridInventory), "TryFindOneValidInventorySlot", new[] { typeof(GameItem), typeof(bool) }), "GiftSlot");
            Before(AccessTools.Method(typeof(SlotMarker), "TryAcceptOnce"), "AcceptGuide");
            Before(AccessTools.Method(typeof(ModHelper), "StopCoroutine"), "SkipRendering");
            Before(AccessTools.Method(mod.GetType(ModId + ".CertificationSupplies"), "CreateChip"), "MakeChip");
            Before(typeof(PlayerStore).GetMethods().Single(m => m.Name == "TryAddDirectSellingItemToTable" && m.GetParameters()[0].ParameterType == typeof(GameItem)), "PlaceChip");

            var player = StandIn<PlayerStore>();
            player.modData = new Dictionary<string,string>();
            playerField.SetValue(null, player);
            var day = StandIn<StoreStation>();
            day.dayCounter = 1;
            dayField.SetValue(null, day);
            var shop = StandIn<EmporiumEntry>();
            shopField.SetValue(null, shop);
            var grid = StandIn<GameGridInventory>();
            AccessTools.Field(typeof(GameGridInventory), "items").SetValue(grid, new List<GameItem>());
            AccessTools.Field(typeof(EmporiumEntry), "<frontInvinvElement>k__BackingField").SetValue(shop, grid);
            grid.SetShape(1, 1);
            player.playerLocation = PlayerStore.PlayerLocation.IN_STORE;
            int readsBefore = progressReads;
            for (int i = 0; i < 240; i++) frame();
            Check(progressReads == readsBefore && scheduled == 0, "240 idle store frames make zero receipt reads and schedule no retries");

            var opened = (Action)AccessTools.Field(typeof(ModHook), "OnShutterOpenedLate").GetValue(null);
            string key = ModId + ":supplier_receipts_v1";
            player.modData[key] = "{broken";
            opened();
            Check(player.modData.ContainsValue("{broken") && scheduled == 0, "Unreadable receipt is retained without a duplicate delivery");
            player.modData[key] = SupplierReceiptFor(1);
            player.playerLocation = PlayerStore.PlayerLocation.INVENTOR;
            var early = (Action<List<GameItem>>)AccessTools.Field(typeof(ModHook), "OnPlaceInventorInventoryItemEarly").GetValue(null);
            var late = (Action<List<GameItem>>)AccessTools.Field(typeof(ModHook), "OnPlaceInventorInventoryItemLate").GetValue(null);
            var arrive = (Action<string>)AccessTools.Field(typeof(ModHook), "OnAfterhourArriveLate").GetValue(null);
            var leave = (Action<string>)AccessTools.Field(typeof(ModHook), "OnAfterhourLeaveEarly").GetValue(null);
            var map = StandIn<MapUIManager>();
            mapField.SetValue(null, map);
            var current = AccessTools.Property(typeof(MapUIManager), nameof(MapUIManager.Current));
            var doctor = new DrJacksonLocation();
            var otherShop = new DelegateAfterhourLocation { id = "other_mod_shop" };
            readsBefore = progressReads;
            foreach (var location in new AfterhourLocation[] { null, new CommissaryLocation(), otherShop })
            {
                current.SetValue(map, location, null);
                early(new List<GameItem>());
                late(new List<GameItem>());
                Check(progressReads == readsBefore && scheduled == 0,
                    "Inventor stock hooks ignore a non-doctor location: " + (location?.Id ?? "<none>"));
            }
            current.SetValue(map, doctor, null);
            late(new List<GameItem>());
            Check(scheduled == 1 && chipsPlaced == 0, "A full Monday counter arms one delayed delivery");
            var stale = pendingDelivery;
            current.SetValue(map, otherShop, null);
            readsBefore = progressReads;
            stale();
            Check(progressReads == readsBefore && scheduled == 1, "A pending doctor delivery rechecks the current shop");
            current.SetValue(map, doctor, null);
            leave(AfterhourLocation.DR_JACKSON);
            readsBefore = progressReads;
            stale();
            Check(progressReads == readsBefore && chipsPlaced == 0, "A callback delivered after leaving cannot read or stock the old counter");
            arrive(AfterhourLocation.DR_JACKSON);
            Check(scheduled == 2 && chipsPlaced == 0, "Returning to the doctor resumes the unfulfilled Monday receipt");
            grid.SetShape(2, 2);
            pendingDelivery();
            Check(chipsPlaced == 1 && scheduled == 2, "The first fitting slot delivers the Monday chip and stops the retry");
            arrive(AfterhourLocation.DR_JACKSON);
            late(new List<GameItem>());
            readsBefore = progressReads;
            for (int i = 0; i < 240; i++) frame();
            Check(progressReads == readsBefore && chipsPlaced == 1 && scheduled == 2, "Sold stock stays sold and 240 idle doctor frames do no receipt I/O");

            player.playerLocation = PlayerStore.PlayerLocation.IN_STORE;
            player.networkUpgrade = new Dictionary<string, NetworkUpgrade>();
            foreach (string upgradeId in new[] { "RETIRED_CHEMIST", "PE_RETIRED_CHEMIST_II" })
            {
                var upgrade = StandIn<NetworkUpgrade>();
                upgrade.state = 2;
                player.networkUpgrade.Add(upgradeId, upgrade);
            }
            var back = StandIn<GameGridInventory>();
            AccessTools.Field(typeof(GameGridInventory), "items").SetValue(back, new List<GameItem>());
            AccessTools.Field(typeof(EmporiumEntry), "<backInvinvElement>k__BackingField").SetValue(shop, back);
            AccessTools.Field(typeof(EmporiumEntry), "<invElement>k__BackingField").SetValue(shop, grid);
            int beforeGift = scheduled;
            freeGiftInventory = back;
            paperReady = false;
            opened();
            Check(guidesPlaced == 0 && !player.modData[key].Contains("\"CertificationGuideDelivered\":true"),
                "The first guide waits for its paper resource even when a shelf is free");
            paperReady = true;
            placeholderGuide = true;
            opened();
            Check(guidesPlaced == 0 && !player.modData[key].Contains("\"CertificationGuideDelivered\":true"),
                "An identically named shell cannot consume a guide gift receipt");
            placeholderGuide = false;
            freeGiftInventory = null;
            opened();
            Check(scheduled == beforeGift + 1 && guidesPlaced == 0, "Full back counter and inventory keep the free guide pending");
            freeGiftInventory = back;
            pendingDelivery();
            opened();
            Check(guidesPlaced == 1 && scheduled == beforeGift + 1 && player.modData[key].Contains("\"CertificationGuideDelivered\":true"),
                "Freeing a direct gift slot delivers once and persists the guide receipt");
            player.playerLocation = PlayerStore.PlayerLocation.INVENTOR;
            foreach (int slot in new[] { 1, 1, 2 })
            {
                player.saveSlotId = slot;
                player.modData[key] = SupplierReceiptFor();
                grid.SetShape(1, 1);
                late(new List<GameItem>());
                var previousCallback = pendingDelivery;
                AccessTools.Method(typeof(ModHook), "FireOnDifficultyApplied").Invoke(null, new object[] { "normal" });
                readsBefore = progressReads;
                previousCallback();
                Check(progressReads == readsBefore && chipsPlaced == 1, "A fresh load invalidates retries even when the save slot repeats (" + slot + ")");
            }

            player.saveSlotId = 2;
            grid.SetShape(2, 2);
            foreach (int weekday in new[] { 5, 6 })
            {
                day.dayCounter = weekday;
                player.modData[key] = SupplierReceiptFor(weekday);
                int beforeChip = chipsPlaced;
                early(new List<GameItem>());
                int expected = beforeChip + (weekday == 5 ? 1 : 0);
                Check(chipsPlaced == expected, "The weekday chip draw is resolved before ordinary doctor stock on day " + weekday);
                late(new List<GameItem>());
                arrive(AfterhourLocation.DR_JACKSON);
                early(new List<GameItem>());
                Check(chipsPlaced == expected, "Late placement and repeated visits preserve the weekday draw and receipt");
            }

            Before(typeof(PlayerStore).GetMethods().Single(m => m.Name == "TryAddDirectSellingItemToTable" &&
                m.GetParameters()[0].ParameterType == typeof(string)), nameof(PlaceDoctorPlate));
            CheckDoctorPlates(shop, player, early, late, arrive, leave);
            // Leave room for duplicate deliveries so a full grid cannot hide a reentrancy bug.
            grid.SetShape(15, 12);
            chemistShelf.Clear();
            Before(AccessTools.Method(mod.GetType(ModId + ".SupplyCounterAdapter"), "TryOfferItem"), "PlaceChemistOffer");
            player.playerLocation = PlayerStore.PlayerLocation.IN_STORE;
            player.storeState = PlayerStore.StoreState.OPEN;
            player.modData[key] = SupplierReceiptFor(delivered: true);
            foreach (string upgradeId in new[] { "PE_RETIRED_CHEMIST_III", "PE_RETIRED_CHEMIST_IV" })
            {
                var upgrade = StandIn<NetworkUpgrade>();
                upgrade.state = 2;
                player.networkUpgrade[upgradeId] = upgrade;
            }
            var chemist = new StoreClient { identifier = "retired_chemist", mainDialogue = new Dialogue() };
            var holder = StandIn<StoreClientInstance>();
            AccessTools.Field(typeof(StoreClientInstance), "storeClient").SetValue(holder, chemist);
            player.currentClientInstance = holder;
            chemist.mainDialogue.endAction = () => chemistShelf.Add("vanilla");
            AccessTools.Method(mod.GetType(ModId + ".Progress"), "ConfigureClient").Invoke(null, new object[] { chemist });
            chemist.mainDialogue.endAction();
            var receipt = AccessTools.Method(mod.GetType(ModId + ".SupplySave"), "Read").Invoke(null, null);
            var offered = (List<string>)AccessTools.Field(receipt.GetType(), "StockOfferedIds").GetValue(receipt);
            var planned = new[] { "PE_carmicheal_certificate_master", "PE_ashvins_certificate_master",
                "PE_pastel_certificate_master", ModId + "_certification_guide" }.Concat(Enumerable.Repeat("black_injector", 5)).ToArray();
            Check(grid.childItems.Select(item => item.identifier).SequenceEqual(planned) && offered.SequenceEqual(planned) &&
                (bool)AccessTools.Field(receipt.GetType(), "StockDone").GetValue(receipt),
                "Reentrant opening delivers each planned chemist item once and records the exact counter contents");
            Check(chemistShelf.SequenceEqual(planned.Take(3).Append("vanilla").Concat(planned.Skip(3))),
                "All three plates precede vanilla equipment; the completed visit supplies exactly five syringes");
            int delivered = chemistShelf.Count;
            opened();
            Check(chemistShelf.Count == delivered, "A repeated shutter event reuses each chemist stock receipt");
        }
        finally
        {
            hooks.UnpatchAll(hooks.Id);
            mapField.SetValue(null, previousMap);
            shopField.SetValue(null, previousShop);
            dayField.SetValue(null, previousDay);
            playerField.SetValue(null, previousPlayer);
        }
    }

    private static void CheckDoctorPlates(EmporiumEntry shop, PlayerStore player, Action<List<GameItem>> early,
        Action<List<GameItem>> late, Action<string> arrive, Action<string> leave)
    {
        const string carmicheal = "PE_carmicheal_certificate_master", ashvin = "PE_ashvins_certificate_master",
            pastel = "PE_pastel_certificate_master", doctor = AfterhourLocation.DR_JACKSON;
        var counter = shop.frontInvinvElement;
        var gridItems = AccessTools.Field(typeof(GameGridInventory), "items");
        var offers = (List<GameItem>)gridItems.GetValue(counter);
        var awayBack = StandIn<GameGridInventory>();
        var stored = new List<GameItem>();
        gridItems.SetValue(awayBack, stored);
        AccessTools.Field(typeof(EmporiumEntry), "<backInvinvElementCounter>k__BackingField").SetValue(shop, awayBack);
        void Stock() => early(shop.GetAllOwnedItems(false, true));
        void Unlock(string id) { var up = StandIn<NetworkUpgrade>(); up.state = 2; player.networkUpgrade[id] = up; }
        void Shelf(params string[] expected) => Check(offers.Select(i => i.identifier).SequenceEqual(expected),
            "Doctor plate shelf matches [" + string.Join(", ", expected) + "]");
        void ClearShelf() { foreach (var item in offers) item.parentInventory = null; offers.Clear(); }
        leave(doctor);
        counter.SetShape(9, 3);
        player.networkUpgrade.Remove("PE_RETIRED_CHEMIST_II");
        Stock(); Shelf();
        Unlock("PE_RETIRED_CHEMIST_II");
        Stock(); Shelf(carmicheal);
        Unlock("PE_RETIRED_CHEMIST_III");
        Stock(); Shelf(carmicheal, ashvin);
        Unlock("PE_RETIRED_CHEMIST_IV");
        late(shop.GetAllOwnedItems(false, true));
        arrive(doctor);
        Shelf(carmicheal, ashvin, pastel);

        var bought = offers[0];
        GeneralHelper.SetItemOwned(bought);
        ClearShelf();
        stored.Add(bought);
        bought.parentInventory = awayBack;
        counter.SetShape(3, 3);
        int beforeRetry = scheduled;
        Stock(); Shelf(ashvin);
        Check(scheduled == beforeRetry + 1, "A missing third plate waits for room on the doctor's counter");
        // Simulate the purchase of Ashvin and acquisition of a compatible Pastel plate
        // while space is blocked. Retrying must read the live, transferred back counter.
        var second = offers[0];
        GeneralHelper.SetItemOwned(second);
        ClearShelf();
        stored.Add(second);
        second.parentInventory = awayBack;
        var compatible = NewItem("other_mod_pastel_plate");
        compatible.EnableTag("PE_PHARMA_CERTIFICATE_TEMPLATE");
        compatible.EnableManufacturer("pastel");
        GeneralHelper.SetItemOwned(compatible);
        var machine = NewItem("PE_pharma_certifier");
        GeneralHelper.SetItemOwned(machine);
        var plateSlot = StandIn<GameSlotInventory>();
        AccessTools.Field(typeof(GameSlotInventory), "currentItem").SetValue(plateSlot, compatible);
        var window = StandIn<PixelWindow>();
        AccessTools.Field(typeof(PixelWindow), "<childElement>k__BackingField").SetValue(window, plateSlot);
        AccessTools.Field(typeof(PixelWindow), "<parentItems>k__BackingField").SetValue(window, new List<GameItem> { machine });
        AccessTools.Field(typeof(GameItem), "<contentWindow>k__BackingField").SetValue(machine, window);
        plateSlot.AddParent(window);
        compatible.parentInventory = plateSlot;
        shop.hirelingInv = StandIn<GameGridInventory>();
        gridItems.SetValue(shop.hirelingInv, new List<GameItem> { machine });
        machine.parentInventory = shop.hirelingInv;
        pendingDelivery();
        Shelf();
        leave(doctor);
        arrive(doctor);
        Shelf();
        stored.Remove(second);
        second.parentInventory = null;
        arrive(doctor);
        Shelf(ashvin);
        GeneralHelper.SetItemOwned(machine, false);
        arrive(doctor);
        counter.SetShape(6, 3);
        pendingDelivery();
        Shelf(ashvin, pastel);
        ClearShelf();
        stored.Clear();
        shop.hirelingInv = null;
        leave(doctor);
        Console.WriteLine("OK  Doctor fills missing issuers by tier, respects compatible plates and retries against live ownership");
    }

    private static void CheckTrayExpansion(Assembly mod, Harmony headless)
    {
        // Keep native targeting, destruction, grid geometry and the save callbacks. Skip scene rendering.
        var skip = new HarmonyMethod(typeof(WaterQualityChecks), "SkipRendering");
        foreach (var method in new[] {
            AccessTools.Method(typeof(GameGridInventory), "Validate"), AccessTools.Method(typeof(PixelWindow), "Validate"),
            AccessTools.Method(typeof(PixelWindow), "IsVisible"), AccessTools.Method(typeof(OverlayHandler), "UpdateInventoryStateUI"),
            AccessTools.Method(typeof(AudioManager), "TryPlayOne")
        }) headless.Patch(method, prefix: skip);
        AccessTools.Field(typeof(GameMaster), "<current>k__BackingField").SetValue(null, StandIn<GameMaster>());
        AccessTools.Field(typeof(AudioManager), "mInstance").SetValue(null, StandIn<AudioManager>());
        AccessTools.Field(typeof(EmporiumAudioPlayer), "<Instance>k__BackingField").SetValue(null, StandIn<EmporiumAudioPlayer>());
        EmporiumAudioPlayer.Instance.ratchet = StandIn<UnityEngine.AudioSource>();
        OverlayHandler.current = StandIn<OverlayHandler>();

        var type = mod.GetType(ModId + ".CertificateMachine", true);
        var logic = FormatterServices.GetUninitializedObject(type);
        var machine = NewItem("PE_pharma_certifier");
        machine.EnableTag("IS_OWNED_TAG", false);
        var grid = StandIn<GameGridInventory>();
        var tray = new List<GameItem>();
        AccessTools.Field(typeof(GameGridInventory), "items").SetValue(grid, tray);
        grid.SetShape(4, 6);
        var window = StandIn<PixelWindow>();
        AccessTools.Field(typeof(PixelWindow), "<childElement>k__BackingField").SetValue(window, grid);
        AccessTools.Field(typeof(GameItem), "<contentWindow>k__BackingField").SetValue(machine, window);
        AccessTools.Field(type, "drugs").SetValue(logic, grid);
        AccessTools.Field(type, "machine").SetValue(logic, machine);
        machine.onItemTargetThisFunc += (Action<GameItem,GameItem>)Delegate.CreateDelegate(typeof(Action<GameItem,GameItem>), logic, AccessTools.Method(type, "InstallIngot"));
        machine.onLoaded += (Action<GameItem>)Delegate.CreateDelegate(typeof(Action<GameItem>), logic, AccessTools.Method(type, "ResizeTray"));

        var stack = NewItem("metal_ingot");
        stack.EnableTag("IS_OWNED_TAG", false);
        stack.SetUnitCount(9);
        AccessTools.Field(typeof(GameItemElement), "<handler>k__BackingField").SetValue(stack, StandIn<TreeNodeRender>());
        stack.mayThisTargetItemFunc = stack.canThisTargetItemFunc = MaterialDirectory.CanIngotTarget;
        stack.onThisTargetItemFunc = MaterialDirectory.OnIngotTarget;
        var dose = NewItem("pink_injector");
        dose.SetShape(new GridShapeBuilder(1, 1).SetDataFill(1).SetPosition(3, 5).Build());
        var position = dose.shape;
        tray.Add(dose);
        AccessTools.Property(typeof(GameItem), "parentInventory").SetValue(dose, grid, null);
        const string tag = "PE_CERTIFIER_TRAY_INGOTS";
        var other = NewItem(machine.identifier);
        other.EnableTag("IS_OWNED_TAG", false);
        var otherLogic = FormatterServices.GetUninitializedObject(type);
        AccessTools.Field(type, "machine").SetValue(otherLogic, other);
        other.onItemTargetThisFunc += (Action<GameItem,GameItem>)Delegate.CreateDelegate(typeof(Action<GameItem,GameItem>), otherLogic, AccessTools.Method(type, "InstallIngot"));
        stack.Target(other);
        Check(other.GetTagReadonly(tag).GetInt() == 1 && stack.unitCount == 8 && ratchetPlays == 1, "Second machine keeps its own first ingot");
        machine.EnableTag("BROKEN_MACHINE_TAG", false);
        Check(!stack.CanTarget(machine), "Broken certifier rejects the ingot");
        machine.DisableTag("BROKEN_MACHINE_TAG", false);
        for (int n = 1; n <= 8; n++)
        {
            Check(stack.MayTarget(machine) && stack.CanTarget(machine), "Native ingot targeting accepts contribution " + n);
            stack.Target(machine);
            int columns = 4 * (1 + n / 4);
            Check(machine.GetTagReadonly(tag).GetInt() == n && other.GetTagReadonly(tag).GetInt() == 1 &&
                grid.inventoryShape.width == columns && grid.inventoryShape.height == 6 && ReferenceEquals(tray[0].shape, position) &&
                ratchetPlays == n + 1 && (n == 8 ? stack.IsDestroyed() : stack.unitCount == 8 - n),
                "Contribution " + n + " consumes one ingot and plays the native ratchet once; tray width " + columns);
            if (n == 3 || n == 8)
            {
                if (n == 8) dose.SetShape(new GridShapeBuilder(1, 1).SetDataFill(1).SetPosition(11, 5).Build());
                var nodes = SaveManager.EncodeNodes(machine);
                var saved = nodes.Single(node => node.identifier == machine.identifier);
                saved.OnBeforeSerialize();
                saved.OnAfterDeserialize();
                machine.state = saved.itemState;
                dose.SetShape(nodes.Single(node => node.identifier == dose.identifier).itemShape.Build());
                position = dose.shape;
                grid.SetShape(4, 6);
                machine.onLoaded(machine);
                Check(grid.inventoryShape.width == columns && machine.GetTagReadonly(tag).GetInt() == n &&
                    position.minX == columns - 1 && position.minY == 5 && grid.CheckShapePlacement(dose, position, null),
                    "Saved tray width and partial progress restored at " + n + " ingots");
            }
        }
        var lastColumn = new GridShapeBuilder(1, 1).SetDataFill(1).SetPosition(11, 5).Build();
        var extra = NewItem("metal_ingot");
        extra.EnableTag("IS_OWNED_TAG", false);
        extra.SetUnitCount(1);
        AccessTools.Field(typeof(GameItemElement), "<handler>k__BackingField").SetValue(extra, StandIn<TreeNodeRender>());
        bool fits = grid.CheckShapePlacement(dose, lastColumn, null);
        Check(fits && !MaterialDirectory.CanIngotTarget(extra, machine),
            "The twelfth column accepts medicine and the fully upgraded machine rejects further ingots");
        machine.onItemTargetThisFunc(extra, machine);
        Check(!extra.IsDestroyed() && extra.unitCount == 1 && ratchetPlays == 9,
            "A rejected contribution leaves the ingot and plays no upgrade sound");
    }

    private static void CheckAfterLoad(Assembly mod, Dictionary<string, string> text)
    {
        var targets = new[] {
            AccessTools.Method(typeof(LabelerHelper), "CanEditLabel"),
            AccessTools.Method(typeof(ItemFeature), "CreateCustomerConfrontDialog"),
            AccessTools.Method(typeof(WaterFeatureHelper), "OnLiquidContainerPourOutOf"),
            AccessTools.Method(typeof(WaterFeatureHelper), "OnLiquidChanged")
        };
        foreach (var target in targets)
        {
            var info = Harmony.GetPatchInfo(target);
            Check(info != null && info.Prefixes.Concat(info.Postfixes).Count(p => p.owner == Owner) == 1,
                "One MOD patch after repeated loads for " + target.Name);
        }

        var water = ItemConditionList.conditionWaterPurity[0];
        Check(water.display == Translate("mech_condition_pure_water") &&
            ItemConditionList.conditionChemicalPurity[0].display == Translate("mech_condition_lab_pure") &&
            ItemConditionList.conditionWaterPurity.Concat(ItemConditionList.conditionChemicalPurity)
                .All(c => c.display.StartsWith(Locale + ":", StringComparison.Ordinal)),
            "Water and chemical grades use " + Locale);
        var bottle = NewItem("plain_water_bottle");
        bottle.EnableTag("WATER", false);
        bottle.EnableTag("LIQUID_CONTAINER_TAG", false);
        bottle.ModifyTag("CURRENT_PART_WATER", t => t.Enable().SetInt(1000), false);
        Check(WaterHelper.GetTotalVolume(bottle) == 1000 && WaterHelper.GetWaterPurity(bottle) == 10000,
            "The bottle contains 1 mL of 100% pure water");
        var waterLabel = new ItemFeature("CATEGORY_WATER_PURITY") {
            identifier = "CATEGORY_WATER_PURITY", useCondition = true, fakeCondition = water, realCondition = water
        };
        bottle.itemFeatures.Add(waterLabel);
        var corporateBuyer = WaterPreference("CreateCorporateBuyerClient");
        var lowerGradeBuyer = WaterPreference("CreateGenericWaterBuyer");
        foreach (bool exposed in new[] { false, true })
        {
            waterLabel.SetExposed(exposed);
            Check(corporateBuyer(bottle) && !lowerGradeBuyer(bottle),
                "Corporate and lower-grade buyers enforce their own water requirements, exposed=" + exposed);
        }

        Check(LabelerHelper.CanEditLabel(waterLabel) && LabelerHelper.IsEditableLabelFeature(waterLabel),
            "The printer can edit ordinary water labels");
        var chemicalLabel = new ItemFeature("CATEGORY_CHEMICAL_PURITY") { identifier = "chemical_purity" };
        bottle.itemFeatures.Add(chemicalLabel);
        Check(LabelerHelper.CanEditLabel(chemicalLabel) && LabelerHelper.IsEditableLabelFeature(chemicalLabel),
            "The printer can edit ordinary chemical grades");
        foreach (string id in new[] { "PE_PHARMA_CERTIFIED_LABEL", "PE_PHARMA_UNCERTIFIED_PRICE", "PE_PHARMA_PARTIAL_CERT" })
        {
            var cert = new ItemFeature("CATEGORY_CHEMICAL_PURITY") { identifier = id };
            bottle.itemFeatures.Add(cert);
            Check(!LabelerHelper.CanEditLabel(cert) && !LabelerHelper.IsEditableLabelFeature(cert),
                "The printer protects " + id);
        }
        Check(LabelerHelper.GetEditableLabelCount(bottle) == 2, "The printer lists only the two ordinary labels on the mixed item");
        var defects = new Dictionary<string, string> {
            { "PE_PHARMA_PARTIAL_CERT", "confront_flawed" },
            { "PE_PHARMA_WRONG_ISOTOPE", "confront_wrong_iso" },
            { "PE_PHARMA_PRINT_ONLY", "confront_poor" },
            { "PE_PHARMA_BRAND_MISMATCH", "confront_wrong" }
        };
        foreach (var defect in defects)
        {
            var label = new ItemFeature("PE_PHARMA_BRAND_AUTHENTICITY") { identifier = defect.Key };
            var dialog = label.CreateCustomerConfrontDialog();
            Check(dialog != null && dialog.plainText == text[defect.Value], Locale + " buyer uses the packaged text for " + defect.Value);
        }
        var medicine = NewItem("black_injector");
        medicine.uniqueId = 712;
        medicine.ModifyTag("PE_PHARMA_ORIGIN_V2", t => t.Enable().SetString("original"), true);
        foreach (var key in new[] { "PE_PHARMA_BRAND_STAMP", "PE_PHARMA_ISOTOPE_V2", "PE_PHARMA_NETWORK_V2" })
            medicine.ModifyTag(key, t => t.Enable().SetString("pastel"), true);
        AccessTools.Method(mod.GetType(ModId + ".BrandCertification"), "Factory").Invoke(null, new object[] { medicine });
        var savedLabel = new ItemFeature("PE_PHARMA_BRAND_AUTHENTICITY") { identifier = "PE_PHARMA_CERTIFIED_LABEL" };
        savedLabel.SetActualDisplay("old saved label").SetPublicDisplay("old saved label");
        medicine.itemFeatures.Add(savedLabel);
        ChemicalHelper.SetChemContentUL(medicine, "synaprest", 4000);
        AccessTools.Method(mod.GetType(ModId + ".SessionItems"), "ReprojectItem").Invoke(null, new object[] { medicine });
        Check(medicine.FindItemFeatureByID(savedLabel.identifier).GetBaseCurrentDisplay() == text["cert_public_yes"],
            Locale + " item load refreshes a previously saved certification label");

        // Read the actual title rows after the loader has applied the mod and loaded this locale.
        var store = StandIn<PlayerStore>();
        AccessTools.Field(typeof(PlayerStore), "instance").SetValue(null, store);
        if (Locale is "fr" or "es" or "de" or "ja" or "pl")
        {
            var buyer = new StoreClient { clientFaction = "FACTION_MID_LEVEL", CanExposeChem = true };
            store.currentClientInstance = StandIn<StoreClientInstance>();
            AccessTools.Field(typeof(StoreClientInstance), "storeClient").SetValue(store.currentClientInstance, buyer);
            var mismatch = new ItemFeature("PE_PHARMA_BRAND_AUTHENTICITY") { identifier = "PE_PHARMA_BRAND_MISMATCH" };
            var quote = mismatch.CreateCustomerConfrontDialog().plainText;
            string expectedQuote = Locale switch
            {
                "pl" => "Ta firma w ogóle nie produkuje tego leku. Za tę partię dam najwyżej 75% tego, co płacę za leki bez licencji. Ani kredytu więcej.",
                "ja" => "このメーカーは、その薬を作っていない。このロットなら、未認可品の相場の75%までだ。それ以上は出せない。",
                "de" => "Dieser Hersteller produziert das Mittel gar nicht. Für die Charge zahle ich 75\u00a0% vom Preis für Ware ohne Lizenz. Mehr ist nicht drin.",
                "es" => "Este fabricante ni siquiera produce ese medicamento. Te doy el 75\u00a0% de lo que vale un lote sin licencia. Ni un crédito más.",
                _ => "Ce fabricant ne produit pas ce médicament. Je vous en donne 75\u00a0% du prix d’un lot sans licence. Pas plus."
            };
            Check(quote == expectedQuote, Locale + " counter offer joins both sentences and prices the lot against unlicensed stock: " + quote);
            store.currentClientInstance = null;
        }
        OverlayHandler.current = (OverlayHandler)FormatterServices.GetUninitializedObject(typeof(OverlayHandler));
        medicine.name = "Test dose";
        GeneralHelper.SetItemOwned(medicine, true);
        var brand = mod.GetType(ModId + ".BrandCertification");
        AccessTools.Method(brand, "TakeIsotope").Invoke(null, new object[] { medicine, false });
        AccessTools.Method(brand, "RemovePrint").Invoke(null, new object[] { medicine });
        string expected = string.Format(text["cert_tip_status"], string.Format(text["cert_label_missing_stamp"], text["cert_record_network"]));
        var tooltip = AccessTools.Method(typeof(GameItemElement), "GetTooltipBasic").Invoke(medicine, null);
        var slices = (System.Collections.IEnumerable)AccessTools.Field(typeof(RichTextBuilder), "slices").GetValue(tooltip);
        var rows = slices.Cast<object>().Select(s => (string)AccessTools.Field(s.GetType(), "text").GetValue(s))
            .Where(s => !string.IsNullOrEmpty(s)).ToList();
        int title = rows.IndexOf(medicine.name);
        Check(title >= 0 && rows.IndexOf(expected) == title + 1 && rows.LastIndexOf(expected) == title + 1,
            Locale + " shows the localized missing-stamp status once below the medicine name");
    }
}
