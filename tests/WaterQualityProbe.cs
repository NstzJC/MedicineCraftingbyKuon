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

public static class WaterQualityChecks
{
    public static string Locale = "en";
    public static UnityEngine.Localization.Locale SelectedLocale;
    public static string WantedLocale;
    public static bool Ready;
    public static Delegate InitializationCompleted;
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
            Check(System.Xml.Linq.XDocument.Load(Path.Combine(releasePackage, "manifest.xml")).Root.Element("GameVersions")
                .Elements("Version").Single().Value == "1.0.0", "Release manifest covers the 1.0.0 revision family");
            var futureRules = scan.Split('\n').Where(line => line.IndexOf("from December 10, 2026", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            if (futureRules.Length > 0)
                Check(futureRules.All(line => line.TrimEnd().EndsWith(": none", StringComparison.OrdinalIgnoreCase)),
                    "The official scanner's December 10 list is empty");
            else
                Console.WriteLine("INFO  This scanner does not report the December 10 list; check it on 100-Rev14.");
            Check(!scan.Contains("DEPRECATED") && !scan.Contains("ERROR:") &&
                scan.Contains("declared: none") && scan.Contains("detected: none") &&
                !scan.Contains("HARD FLAGS") && !scan.Contains("UNDECLARED") && !scan.Contains("scan error"),
                "Official mod-scan accepts the Release package");
            package.FolderPath = Environment.CurrentDirectory;
        }
        AccessTools.Method(typeof(ModLoader), "LoadLocalization").Invoke(FormatterServices.GetUninitializedObject(typeof(ModLoader)),
            new object[] { package });
        SelectedLocale = (UnityEngine.Localization.Locale)FormatterServices.GetUninitializedObject(typeof(UnityEngine.Localization.Locale));
        // Make Unity's managed null check recognize this stand-in as a live Locale.
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(SelectedLocale, new IntPtr(1));
        SelectedLocale.Identifier = new UnityEngine.Localization.LocaleIdentifier(Locale);
        var settings = (LocalizationSettings)FormatterServices.GetUninitializedObject(typeof(LocalizationSettings));
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(settings, new IntPtr(2));
        LocalizationSettings.Instance = settings;
        harmony.PatchAll(mod);
        var entry = (IMod)Activator.CreateInstance(mod.GetType(ModId + ".Entry", true));
        entry.OnEnable();
        Check(earlyGradeLookups == 0, "Quality translations requested during main-menu patching: " + earlyGradeLookups);
        // Stop at unrelated scene and configuration work so the actual loader hooks
        // and localization callbacks can run without a Unity scene.
        var headless = new Harmony("test.water-quality.scene");
        headless.Patch(AccessTools.Method(typeof(LocHelper), "HasEntry"), prefix: new HarmonyMethod(typeof(WaterQualityChecks), "HasItemName"));
        var assetsLoaded = (Action<LoadedMod>)AccessTools.Field(typeof(ModHook), "OnModAssetsLoaded").GetValue(null);
        var otherMod = new LoadedMod { Manifest = new ModManifest { ID = "other", Name = "Other MOD" } };
        assetsLoaded(otherMod);
        Action loadAssets = delegate { assetsLoaded(package); };
        if (language != "ru") loadAssets();
        var directory = StandIn<ModItemDirectory>();
        var factories = new Dictionary<string, Func<GameItem>>();
        AccessTools.Property(typeof(ModItemDirectory), "factoryDictionary").SetValue(directory, factories, null);
        var register = (Action<ModItemDirectory>)AccessTools.Field(typeof(ModHook), "OnModItemDirectoryInit").GetValue(null);
        register(directory);
        register(directory);
        Check(factories.ContainsKey("PE_immunivax") && !factories.ContainsKey("PE_raw_pe_immunivax") && !factories.ContainsKey("PE_book_2"), "Directory registers drug factories before starting a game");
        if (language == "en") { Ready = true; SelectLanguage(language); }
        Check(language == "ru" ? recipeLookups == 0 && liquidLookups == 0 : HasOxymo(),
            "Directory stays cold before assets; own assets synchronize both registries");
        Check(harmony.GetPatchedMethods().Select(m => m.DeclaringType).OrderBy(t => t.Name)
            .SequenceEqual(new[] { typeof(ModConfigWindow), typeof(NetworkUpgrade) }), "Only settings and network definitions are installed in the main menu");

        return CheckGame(language, harmony, mod, entry, package, settings, headless, loadAssets, otherMod);
    }

    private static IEnumerable<CodeInstruction> ChangeRefundDialogueKey(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.operand as string == "dialog_chem_feedback_goodbye")
                instruction.operand = "test_changed_refund_dialogue";
            yield return instruction;
        }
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
        var difficulty = AccessTools.Method(typeof(ModHook), "FireOnDifficultyApplied");
        if (language == "zh")
        {
            var changed = new Harmony("test.changed.refund.dialogue");
            try
            {
                changed.Patch(AccessTools.Method(typeof(StoreClientListSpec), nameof(StoreClientListSpec.CreateChemicalFeedbackClient)),
                    transpiler: new HarmonyMethod(typeof(WaterQualityChecks), nameof(ChangeRefundDialogueKey)) { priority = Priority.First });
                difficulty.Invoke(null, new object[] { "normal" });
                var installed = harmony.GetPatchedMethods().ToList();
                Check(installed.Any(m => m.Name == "IsClientRefusingItem") && installed.Any(m => m.Name == "HandleMicrobeHeat") &&
                    !installed.Any(m => new[] { "TrackItem", "SelectEligibleChemicalItem", "GetItemFeedbackLevel",
                        "GenerateReaction", "CreateChemicalFeedbackClient" }.Contains(m.Name)),
                    "A changed refund callback rolls back the five after-sale hooks and leaves the counter and chemistry active");
            }
            finally { changed.UnpatchAll(changed.Id); }
        }
        difficulty.Invoke(null, new object[] { "normal" });
        Check(harmony.GetPatchedMethods().Count() == (Ready ? 42 : 39), "Difficulty installs gameplay before initial items or decoding");
        var balance = AccessTools.Field(mod.GetType(ModId + ".Settings"), "Current").GetValue(null);
        var prices = AccessTools.Field(balance.GetType(), "Prices").GetValue(balance);
        Check((int)AccessTools.Field(prices.GetType(), "CentrifugePrice").GetValue(prices) == 71,
            "Difficulty uses the configured balance even when the package asset event is late");
        Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(MedsItemDirectory), "Injector")).Owners.Contains(Owner) &&
            Harmony.GetPatchInfo(AccessTools.Method(typeof(ChemFinisherRecipe), "CanOutput")).Owners.Contains(Owner) &&
            (language == "ru" || Liquid.LiquidDict.ContainsKey("pe_oxymo")), "Factory and saved machine guards precede starting items");
        if (language == "ru")
        {
            var native = NewItem("large_purple_injector");
            native.uniqueId = 713;
            AccessTools.Method(mod.GetType(ModId + ".Immunivax"), "Postfix").Invoke(null, new object[] { native });
            Check(ChemicalHelper.GetTotalVolume(native) == 4000 && ChemicalProductHelper.GetPurity(native) == 60 && Liquid.LiquidDict.ContainsKey("pe_immunivax") &&
                ChemFinisherRecipe.GetRecipeById("PE_immunivax") == null, "Starting dose gets numeric chemistry before asset recipes");
        }
        var tickType = mod.GetType(ModId + ".ExpansionTick", true);
        var tick = (Action)Delegate.CreateDelegate(typeof(Action), FormatterServices.GetUninitializedObject(tickType),
            AccessTools.Method(tickType, "Update"));
        var loaded = (Action)AccessTools.Field(typeof(ModHook), "OnGameLoadedLate").GetValue(null);
        var newGame = (Action<string>)AccessTools.Field(typeof(ModHook), "OnNewGameStarted").GetValue(null);
        Action startGame = delegate { newGame("probe"); };
        (language == "zh" ? loaded : startGame)();
        Check(harmony.GetPatchedMethods().Count() == (Ready ? 49 : 46), "Shop inventory installs seven presentation and interaction targets");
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
            InitializationCompleted.DynamicInvoke(new object[] { null });
            loadAssets();
        }
        else SelectLanguage(language);
        Check(harmony.GetPatchedMethods().Count() == 49, "All targets installed when the saved locale and inventory are ready");
        CheckFinisherNames(stockRecipes, package);
        var ownedRow = ChemFinisherRecipe.GetRecipeById("PE_immunivax");
        var lostLiquid = Liquid.LiquidDict["pe_salve"];
        Liquid.LiquidDict.Remove("pe_salve");
        ChemFinisherRecipe.chemFinisherRecipes.Remove(ownedRow);
        loadAssets();
        Check(ReferenceEquals(lostLiquid, Liquid.LiquidDict["pe_salve"]) &&
            Liquid.Liquids.Count(x => x.identifier == "pe_salve") == 1 &&
            ChemFinisherRecipe.chemFinisherRecipes.Count(x => x.identifier == "PE_immunivax") == 1 &&
            ChemFinisherRecipe.GetRecipeById("PE_immunivax").displayName == package.Localization[language]["item_immunivax_name"],
            "A registry reset in the same language restores the missing rows exactly once");
        Check(ChemFinisherRecipe.GetRecipeById("phagimycin_pill") == null, "Licensed medicine has no mod finisher recipe");
        Check(manifest.Name == package.Localization[language]["mod_name"], "Menu title on " + language + " startup");
        loadAssets();
        tick();
        difficulty.Invoke(null, new object[] { "normal" });
        (language == "zh" ? startGame : loaded)();
        tick();
        Check(harmony.GetPatchedMethods().Count() == 49 && harmony.GetPatchedMethods().All(target => {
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
        var translations = package.Localization[language];
        CheckAfterLoad(mod, translations);
        CheckGuideAndReadout(mod, translations);
        CheckBalanceFiles(mod);
        if (language == "zh")
        {
            CheckTrayExpansion(mod, headless);
            CheckImmunivaxClaim(mod);
            CheckStockEvents(mod, tick);
            CheckMotionWakeup(mod, tick);
        }
        string nextLanguage = language == "ru" ? "en" : "ru";
        SelectLanguage(nextLanguage);
        CheckFinisherNames(stockRecipes, package);
        Check(ReferenceEquals(ChemFinisherRecipe.GetRecipeById("caffeine_pill"), coffee) && coffee.requiredVolume == 4321 &&
            ChemFinisherRecipe.GetRecipeById(foreignRecipe.identifier) == foreignRecipe && foreignRecipe.displayName == "Custom label",
            "Refreshing names preserves live recipe settings and another mod's label");
        Check(manifest.Name == package.Localization[nextLanguage]["mod_name"], "Menu title after switching to " + nextLanguage);
        SelectLanguage("fr");
        Check(manifest.Name == package.Localization["en"]["mod_name"], "Untranslated menu title falls back to English");
        entry.OnDisable();
        Check(!(bool)AccessTools.Property(typeof(LocalizationSettings), "HasSelectedLocaleChangedSubscribers")
            .GetValue(settings, null), "Disabling removes the language listener even after repeated asset callbacks");
        SelectLanguage("ru");
        Check(manifest.Name == "专利药制作与认证" && otherMod.Manifest.Name == "Other MOD",
            "Disabling restores the packaged title and later language changes leave it intact");
        // Mirror the loader removing this Harmony owner after the disable hook.
        harmony.UnpatchAll(Owner);
        harmony.PatchAll(mod);
        entry.OnEnable();
        WantedLocale = Locale;
        ((Action<LoadedMod>)AccessTools.Field(typeof(ModHook), "OnModAssetsLoaded").GetValue(null))(package);
        difficulty.Invoke(null, new object[] { "normal" });
        ((Action)AccessTools.Field(typeof(ModHook), "OnGameLoadedLate").GetValue(null))();
        Check(harmony.GetPatchedMethods().Count() == 49 && Liquid.Liquids.Count(l => l.identifier == "pe_immunivax") == 1 &&
            ChemFinisherRecipe.chemFinisherRecipes.Count(r => r.identifier == "PE_immunivax") == 1,
            "A fresh enable restores a single registration after removing this owner's resources and hooks");
        entry.OnDisable();
        return 0;
    }

    // Get is backed by Translate. Allow item-name lookups through the game's GetLocalizedOrDefault as well.
    private static bool HasItemName(string __0, string __1, ref bool __result)
    {
        if (__0 == "ClientName" && __1.StartsWith("corpo_name_")) { __result = false; return false; }
        if (__0 != "Item" || !__1.StartsWith("item_") || !__1.EndsWith("_name")) return true;
        __result = true;
        return false;
    }

    private static void CheckFinisherNames(ChemFinisherRecipe[] stock, LoadedMod package)
    {
        foreach (var recipe in stock)
            Check(ChemFinisherRecipe.GetRecipeById(recipe.identifier).displayName == Translate("item_" + recipe.identifier + "_name"),
                Locale + " finisher shows the current item name for " + recipe.identifier);
        Check(ChemFinisherRecipe.GetRecipeById("salve").displayName == Translate("item_salve_name") &&
            ChemFinisherRecipe.GetRecipeById("PE_immunivax").displayName == package.Localization[Locale]["item_immunivax_name"],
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
        if (Locale == "ru")
        {
            var volume = AccessTools.Method(mod.GetType(ModId + ".L"), "Millilitres");
            Check((string)volume.Invoke(null, new object[] { 3777 }) == "3,777 мл",
                "Russian fractional volumes use the game language and the localized unit");
        }
        var book = ModHelper.ParsePaperBook(File.ReadAllText("certification_guide.json"));
        var edition = AccessTools.Method(mod.GetType(ModId + ".PharmaGuide"), "Edition");
        var ui = (PaperUI)FormatterServices.GetUninitializedObject(typeof(PaperUI));
        AccessTools.Field(typeof(PaperUI), "<ModId>k__BackingField").SetValue(ui, ModId);
        string[] titles = { "guide_r_pill_title", "guide_r_oxymo_title", "liq_salve", "guide_r_immunivax_title", "guide_r_synaprest_title" };
        foreach (int tier in new[] { 2, 3, 4 })
        {
            book = (PaperBookData)edition.Invoke(null, new object[] { book, tier });
            int count = tier == 2 ? 2 : tier == 3 ? 4 : 5;
            Check(book.pages.Count == count + 3 && book.pages.Take(count).Select(p => p.name).SequenceEqual(titles.Take(count).Select(k => text[k])),
                Locale + " guide unlocks the translated recipes at tier " + tier);
        }
        foreach (var page in book.pages)
        {
            var elements = page.elements.Concat(book.chrome);
            if (page.template == "medicine_recipe") elements = elements.Concat(book.GetTemplate(page.template).elements);
            foreach (var element in elements.Where(e => !string.IsNullOrEmpty(e.loc) || (!e.IsImage && !string.IsNullOrEmpty(e.slot))))
            {
                string line = ui.ResolveText(element, page);
                bool valid = !string.IsNullOrEmpty(element.loc) ? line == text[element.loc] :
                    !string.IsNullOrWhiteSpace(line) && !line.Contains("{") &&
                    (Locale != "ru" || element.slot == "title" || element.slot.EndsWith("_quality") || line.Any(c => c >= '\u0400' && c <= '\u04ff'));
                if (!valid) throw new Exception(Locale + " guide: " + page.name + "/" + element.id + " = " + line);
            }
        }
        Console.WriteLine("OK  " + Locale + " paper reader resolves all eight pages");
        string readout = (string)AccessTools.Method(mod.GetType(ModId + ".CertificateMachine"), "CapabilityText")
            .Invoke(null, new object[] { 200, 240 });
        Check(new[] { "drug_phagimycin_short", "drug_oxymo_short", "drug_immunivax_short", "drug_synaprest_short" }
            .All(k => readout.Contains(text[k])), Locale + " certifier lists all four patent medicines");
    }

    private static void CheckBalanceFiles(Assembly mod)
    {
        // This is the probe's temporary package. Reload via the same ModHelper path as gameplay.
        const string file = "Balance.json";
        string original = File.ReadAllText(file);
        var settings = mod.GetType(ModId + ".Settings");
        var load = AccessTools.Method(settings, "Load");
        var catalog = AccessTools.Method(mod.GetType(ModId + ".RecipeSpec"), "Find");
        int Dose()
        {
            var recipe = catalog.Invoke(null, new object[] { "PE_immunivax" });
            return (int)AccessTools.Property(recipe.GetType(), "Volume").GetValue(recipe, null);
        }
        void Reload(string text) { File.WriteAllText(file, text); load.Invoke(null, null); }
        try
        {
            File.Delete(file);
            load.Invoke(null, null);
            Check(Dose() == 4000, "Missing file uses embedded default");
            Reload("{invalid");
            Check(Dose() == 4000, "Malformed JSON falls back");
            Reload("{\"RecipeRevision\":17,\"Recipes\":[{\"Id\":\"PE_immunivax\",\"Volume\":8000}]}");
            Check(Dose() == 4000, "Pre-18 configuration uses current defaults");
            Reload(File.ReadAllText("Balance.Revision18.json"));
            var legacy = AccessTools.Field(settings, "Current").GetValue(null);
            var legacyRecipe = catalog.Invoke(null, new object[] { "PE_immunivax" });
            var speed = AccessTools.Property(legacyRecipe.GetType(), "Reaction").GetValue(legacyRecipe, null);
            Check(Dose() == 4200 && (int)AccessTools.Field(speed.GetType(), "PercentPerTick").GetValue(speed) == 8 &&
                ((IReadOnlyList<int>)AccessTools.Field(legacy.GetType(), "UpgradeCosts").GetValue(legacy))[1] == 1750,
                "Revision 18 preserves custom dose, reaction speed and upgrade cost");
            Reload("{\"Certifier\":{\"EfficiencyStep\":0},\"Drugs\":{\"Immunivax\":{\"DoseUL\":7000}}}");
            Check(Dose() == 4000, "Invalid division step rejects entire configuration");
            Reload("{\"Drugs\":{\"Immunivax\":{\"DoseUL\":7000}},\"Certifier\":{\"IrradiationUL\":29,\"ExtractionUL\":31},\"Trade\":{\"AnalyzerPricePercent\":83},\"Reactions\":{\"Oxymo\":{\"FastTemperature\":57,\"FastPercent\":17},\"Phagimycin\":{\"CatalystPermille\":135}}}");
            Check(Dose() == 7000, "New sparse tuning overrides only selected values");
            var source = ModHelper.ParsePaperBook(File.ReadAllText("certification_guide.json"));
            var edition = (PaperBookData)AccessTools.Method(mod.GetType(ModId + ".PharmaGuide"), "Edition").Invoke(null, new object[] { source, 4 });
            var slots = edition.pages.SelectMany(p => p.slots).ToList();
            Check(edition.pages[1].slots["reaction"].Contains("57") && edition.pages[1].slots["reaction"].Contains("17%") &&
                (edition.pages[0].slots["reaction"].Contains("13.5%") || edition.pages[0].slots["reaction"].Contains("13,5%")),
                Locale + " renders the live fast-temperature and catalyst rates");
            Check(edition.pages[3].slots["forming"].Contains("7") && slots.Single(k => k.Key == "guide_p1_trade").Value.Contains("83%") &&
                slots.Single(k => k.Key == "guide_p2_iso_cost").Value.Contains("29") && slots.Single(k => k.Key == "guide_p2_iso_use").Value.Contains("31"),
                Locale + " renders configured dose, quote and machine yields in the handbook");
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
            Select("静态贴图");
            Check(!Awake(), "A tracked static machine puts the visual driver to sleep");
            Select("常态播放");
            Check(Awake(), "Changing the stored mode wakes a continuously animated machine");
            Select("成功操作时播放");
            Check(!Awake(), "On-use mode sleeps between operations");
            AccessTools.Method(motion, "Play").Invoke(null, new object[] { machine });
            Check(Awake(), "An operation wakes animation without validating inventory slots");
            Select("跟随原版机器运行动画");
            Check(Awake(), "Follow mode without the companion mod keeps its continuous playback fallback");
        }
        finally
        {
            AccessTools.Method(motion, "Clear").Invoke(null, null);
            settingField.SetValue(null, oldSetting);
        }
    }

    private static readonly List<Action> claimButtons = new List<Action>();
    private static void RememberClaimDecision(Action __result)
    {
        if (__result != null) claimButtons.Add(__result);
    }

    // The native claim visitor creates a display item for the dialogue in a scene.
    private static bool ClaimDisplayItem(string __0, ref GameItem __result)
    {
        __result = NewItem(__0);
        return false;
    }

    private static void CheckImmunivaxClaim(Assembly mod)
    {
        var playerField = AccessTools.Field(typeof(PlayerStore), "instance");
        var shopField = AccessTools.Field(typeof(EmporiumEntry), "<Instance>k__BackingField");
        var previousPlayer = playerField.GetValue(null);
        var previousShop = shopField.GetValue(null);
        var afterSale = mod.GetType(ModId + ".AfterSaleAdapter", true);
        var claims = mod.GetType(ModId + ".CertificationClaims", true);
        var scene = new Harmony("test.claim.scene");
        try
        {
            scene.Patch(AccessTools.Method(typeof(DirectoryMaster), nameof(DirectoryMaster.Item), new[] { typeof(string), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(ClaimDisplayItem)));
            scene.Patch(AccessTools.Method(claims, "GuardDecision"),
                postfix: new HarmonyMethod(typeof(WaterQualityChecks), nameof(RememberClaimDecision)));
            var player = StandIn<PlayerStore>();
            player.modData = new Dictionary<string, string>();
            player.storeClientManager = new StoreClientManager();
            playerField.SetValue(null, player);
            var shop = StandIn<EmporiumEntry>();
            shopField.SetValue(null, shop);
            var sold = StandIn<GameGridInventory>();
            AccessTools.Field(typeof(EmporiumEntry), "<soldElement>k__BackingField").SetValue(shop, sold);
            var dose = NewItem("PE_immunivax");
            dose.SetUnitCount(1);
            AccessTools.Field(typeof(GameGridInventory), "items").SetValue(sold, new List<GameItem> { dose });
            dose.ModifyTag("INJECTOR_SERIAL", t => t.Enable().SetString("1234567"), true);
            var brand = mod.GetType(ModId + ".BrandCertification", true);
            AccessTools.Method(brand, "MarkOutput").Invoke(null, new object[] { dose });
            AccessTools.Method(brand, "Stamp").Invoke(null, new object[] { dose, "pastel", false, false });
            var buyer = new StoreClient { clientFaction = "FACTION_LOWER_LEVEL", isNoContributeToEvidence = true };
            AccessTools.Method(afterSale, "RecordSale").Invoke(null, new object[] { dose, buyer });
            Check(dose.GetTagReadonly("PE_CERT_SALE").GetString() == "Wrong" && dose.state.IsTag("PE_CERT_NO_EVIDENCE"),
                "The sold Immunivax records the buyer's evidence exemption and the defect before the dose changes");

            AccessTools.Method(brand, "Stamp").Invoke(null, new object[] { dose, "carmicheal", true, true });
            dose.modifiedState = dose.state.Clone(); // Sold inventory has rebuilt its derived tags by feedback time.
            var sale = new SoldItem { itemUniqueId = dose.uniqueId, itemName = "test dose", soldPrice = 7 };
            var lines = new List<string>();
            object[] feedback = { dose, sale, lines, false, true, true, 0 };
            AccessTools.Method(afterSale, "Merge").Invoke(null, feedback);
            Check(lines.Count == 1 && lines[0].Contains("厂标与专利企业不符") &&
                (int)feedback[6] == -4 && dose.IsTag("PE_CERT_SALE_SETTLED"),
                "After-sale feedback uses the recorded defect even after the live stamp changes");
            AccessTools.Method(afterSale, "Merge").Invoke(null, feedback);
            Check(lines.Count == 1, "Replaying feedback does not settle the same sale twice");
            int amount = (int)AccessTools.Method(afterSale, "RefundAmount").Invoke(null, new object[] { 7, sale });
            int paid = 0;
            var firstDecision = (Action)AccessTools.Method(claims, "GuardDecision").Invoke(null,
                new object[] { (Action)(() => paid += amount), sale });
            AccessTools.Method(claims, "Queue").Invoke(null, new object[] { sale, new List<SoldItem>(), lines, false, -4 });
            string key = ModId + ":certificate_refund_v2_" + sale.itemUniqueId;
            Check(player.modData.ContainsKey(key) && player.storeClientManager.chemicalFeedbackStack.Count == 1,
                "A real return claim queues one client and persists its sale receipt");
            AccessTools.Method(afterSale, "EndFeedback").Invoke(null, null);
            string saved = player.modData[key];
            player.modData = new Dictionary<string, string> { { key, saved } };
            player.storeClientManager.chemicalFeedbackStack.Clear();
            claimButtons.Clear();
            var restore = AccessTools.Method(claims, "Restore");
            restore.Invoke(null, null);
            restore.Invoke(null, null);
            Check(player.storeClientManager.chemicalFeedbackStack.Count == 1 && player.modData[key] == saved,
                "Reload reconstructs the return visit exactly once from the existing receipt");
            Check(claimButtons.Count > 0, "The restored native dialogue binds its decision callbacks to the saved refund");
            firstDecision();
            foreach (var decide in claimButtons) decide();
            firstDecision();
            restore.Invoke(null, null);
            Check(paid == 4 && !player.modData.ContainsKey(key), "The seven-credit sale refunds four credits once across reload and repeated decisions");
        }
        finally
        {
            AccessTools.Method(afterSale, "EndFeedback").Invoke(null, null);
            claimButtons.Clear();
            scene.UnpatchAll(scene.Id);
            shopField.SetValue(null, previousShop);
            playerField.SetValue(null, previousPlayer);
        }
    }

    private static int progressReads, scheduled, chipsPlaced;
    private static Action pendingDelivery;
    private static GameGridInventory freeGiftInventory;
    private static int guidesPlaced;
    private static bool MakeGuide(string __0, ref GameItem __result)
    {
        if (__0 != ModId + "_certification_guide") return true;
        __result = NewItem(__0);
        AccessTools.Field(typeof(GameItemElement), "<handler>k__BackingField").SetValue(__result, StandIn<TreeNodeRender>());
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
    private static void ReadProgress(string __1) { if (__1 == "chemist_progress_2026_11_06") progressReads++; }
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

    private static void CheckStockEvents(Assembly mod, Action frame)
    {
        var hooks = new Harmony("test.stock.scene");
        var shopField = AccessTools.Field(typeof(EmporiumEntry), "<Instance>k__BackingField");
        var dayField = AccessTools.Field(typeof(StoreStation), "instance");
        var playerField = AccessTools.Field(typeof(PlayerStore), "instance");
        var previousShop = shopField.GetValue(null);
        var previousDay = dayField.GetValue(null);
        var previousPlayer = playerField.GetValue(null);
        try
        {
            void Before(MethodBase target, string handler) => hooks.Patch(target, prefix: new HarmonyMethod(typeof(WaterQualityChecks), handler));
            Before(AccessTools.Method(typeof(ModHelper), "GetModData"), "ReadProgress");
            Before(AccessTools.Method(typeof(ModHelper), "Delay"), "CaptureDelay");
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
            string key = ModId + ":chemist_progress_2026_11_06";
            player.modData[key] = "{broken";
            opened();
            Check(player.modData[key] == "{broken" && scheduled == 0, "Unreadable receipt survives the real shutter event without a delivery");
            player.modData[key] = "{\"CentrifugeSale\":{\"Day\":1,\"Placed\":true},\"CertifierSale\":{\"Day\":1,\"Placed\":true}}";
            player.playerLocation = PlayerStore.PlayerLocation.INVENTOR;
            var late = (Action<List<GameItem>>)AccessTools.Field(typeof(ModHook), "OnPlaceInventorInventoryItemLate").GetValue(null);
            var arrive = (Action<string>)AccessTools.Field(typeof(ModHook), "OnAfterhourArriveLate").GetValue(null);
            var leave = (Action<string>)AccessTools.Field(typeof(ModHook), "OnAfterhourLeaveEarly").GetValue(null);
            late(new List<GameItem>());
            Check(scheduled == 1 && chipsPlaced == 0, "A full Monday counter arms one delayed delivery");
            var stale = pendingDelivery;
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
                player.modData[key] = "{}";
                grid.SetShape(1, 1);
                late(new List<GameItem>());
                var previousCallback = pendingDelivery;
                AccessTools.Method(typeof(ModHook), "FireOnDifficultyApplied").Invoke(null, new object[] { "normal" });
                readsBefore = progressReads;
                previousCallback();
                Check(progressReads == readsBefore && chipsPlaced == 1, "A fresh load invalidates retries even when the save slot repeats (" + slot + ")");
            }
        }
        finally
        {
            hooks.UnpatchAll(hooks.Id);
            shopField.SetValue(null, previousShop);
            dayField.SetValue(null, previousDay);
            playerField.SetValue(null, previousPlayer);
        }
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
        var machine = NewItem("PE_pharma_certifier_2026_11_07");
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
            { "PE_forged_pharma_certificate_2026_11_07", "confront_poor" },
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
        AccessTools.Field(typeof(PlayerStore), "instance").SetValue(null, FormatterServices.GetUninitializedObject(typeof(PlayerStore)));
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
