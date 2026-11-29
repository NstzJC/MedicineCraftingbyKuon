using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using HarmonyLib;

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
            if (args[0] == "run") return WaterQualityChecks.Run(args[1]);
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
            string[] inner = { fileName, "run", args[1] };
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
    private static int earlyGradeLookups;
    private const string ModId = "MedicineCraftingbyKuon";

    // The temporary game copy routes localization services here. A prefix marks the
    // locale at lookup time, so no test depends on the wording in a translation file.
    public static string Translate(string key)
    {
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

    public static int Run(string language)
    {
        Console.WriteLine("Cold start with target locale " + language);
        WantedLocale = language;
        var mod = Assembly.LoadFrom(ModId + ".dll");
        var harmony = new Harmony(ModId);
        var mods = (List<LoadedMod>)AccessTools.Field(typeof(ModLoader), "mods").GetValue(null);
        var package = new LoadedMod { Manifest = new ModManifest { ID = ModId }, IsEnabled = true, HarmonyInstance = harmony,
            FolderPath = Environment.CurrentDirectory };
        mods.Add(package);
        AccessTools.Method(typeof(ModLoader), "LoadLocalization").Invoke(FormatterServices.GetUninitializedObject(typeof(ModLoader)),
            new object[] { package });
        SelectedLocale = (UnityEngine.Localization.Locale)FormatterServices.GetUninitializedObject(typeof(UnityEngine.Localization.Locale));
        // Make Unity's managed null check recognize this stand-in as a live Locale.
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(SelectedLocale, new IntPtr(1));
        SelectedLocale.Identifier = new UnityEngine.Localization.LocaleIdentifier(Locale);
        harmony.PatchAll(mod);
        ((IMod)Activator.CreateInstance(mod.GetType(ModId + ".Entry", true))).OnEnable();
        Check(earlyGradeLookups == 0, "Quality translations requested during main-menu patching: " + earlyGradeLookups);
        // These two calls start the unrelated scene work following the deferred
        // installer. Stop there so the actual loader hooks and Update run headlessly.
        var headless = new Harmony("test.water-quality.scene");
        var stop = new HarmonyMethod(typeof(WaterQualityChecks), "StopAtSceneServices");
        headless.Patch(AccessTools.Method(mod.GetType(ModId + ".IsotopeHighlights"), "Clear"), prefix: stop);
        headless.Patch(AccessTools.Method(mod.GetType(ModId + ".MachineMotion"), "Tick"), prefix: stop);
        var tickType = mod.GetType(ModId + ".ExpansionTick", true);
        var tick = (Action)Delegate.CreateDelegate(typeof(Action), FormatterServices.GetUninitializedObject(tickType),
            AccessTools.Method(tickType, "Update"));
        var loaded = (Action)AccessTools.Field(typeof(ModHook), "OnGameLoadedLate").GetValue(null);
        var newGame = (Action<string>)AccessTools.Field(typeof(ModHook), "OnNewGameStarted").GetValue(null);
        Action startGame = delegate { newGame("probe"); };
        RunUntilSceneServices(language == "zh" ? loaded : startGame);
        RunUntilSceneServices(tick);
        Check(earlyGradeLookups == 0, "Loading waits for Unity localization");
        if (language != Locale)
        {
            Ready = true;
            RunUntilSceneServices(tick);
            Check(earlyGradeLookups == 0, "The temporary English locale does not initialize quality tables");
        }
        Ready = true;
        Locale = language;
        SelectedLocale.Identifier = new UnityEngine.Localization.LocaleIdentifier(Locale);
        RunUntilSceneServices(tick);
        RunUntilSceneServices(language == "zh" ? startGame : loaded);
        RunUntilSceneServices(tick);
        var translations = package.Localization[language];
        CheckAfterLoad(mod, translations);
        CheckGuideAndReadout(mod, translations);
        return 0;
    }

    private sealed class SceneServicesReached : Exception { }
    private static void StopAtSceneServices() { throw new SceneServicesReached(); }

    private static void RunUntilSceneServices(Action callback)
    {
        try { callback(); }
        catch (SceneServicesReached) { return; }
        throw new Exception("The loader or frame callback did not reach the scene services");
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
                    (Locale != "ru" || element.slot == "title" || line.Any(c => c >= '\u0400' && c <= '\u04ff'));
                if (!valid) throw new Exception(Locale + " guide: " + page.name + "/" + element.id + " = " + line);
            }
        }
        Console.WriteLine("OK  " + Locale + " paper reader resolves all eight pages");
        string readout = (string)AccessTools.Method(mod.GetType(ModId + ".CertificateMachine"), "CapabilityText")
            .Invoke(null, new object[] { 200, 240 });
        Check(new[] { "drug_phagimycin_short", "drug_oxymo_short", "drug_immunivax_short", "drug_synaprest_short" }
            .All(k => readout.Contains(text[k])), Locale + " certifier lists all four patent medicines");
    }

    private static GameItemElement NewItem(string identifier)
    {
        var item = (GameItemElement)FormatterServices.GetUninitializedObject(typeof(GameItemElement));
        typeof(GameItem).GetConstructors(AccessTools.all).Single(c => c.GetParameters().Length == 2)
            .Invoke(item, new object[] { identifier, null });
        AccessTools.Field(typeof(GameItemElement), "validateLock").SetValue(item, true);
        return item;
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
            Check(info != null && info.Prefixes.Concat(info.Postfixes).Count(p => p.owner == ModId) == 1,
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
        medicine.ModifyTag("PE_PHARMA_ORIGIN_V2", t => t.Enable().SetString("original"), true);
        foreach (var key in new[] { "PE_PHARMA_BRAND_STAMP", "PE_PHARMA_ISOTOPE_V2", "PE_PHARMA_NETWORK_V2" })
            medicine.ModifyTag(key, t => t.Enable().SetString("pastel"), true);
        AccessTools.Method(mod.GetType(ModId + ".BrandCertification"), "Factory").Invoke(null, new object[] { medicine });
        var savedLabel = new ItemFeature("PE_PHARMA_BRAND_AUTHENTICITY") { identifier = "PE_PHARMA_CERTIFIED_LABEL" };
        savedLabel.SetActualDisplay("old saved label").SetPublicDisplay("old saved label");
        medicine.itemFeatures.Add(savedLabel);
        medicine.onLoaded(medicine);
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
