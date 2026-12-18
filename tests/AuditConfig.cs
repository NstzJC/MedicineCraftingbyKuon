using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static partial class WaterQualityChecks
{
    public static string AuditProfileRoot;
    private static readonly Dictionary<CustomUIElement,int> dropdownIndices = new Dictionary<CustomUIElement,int>();
    private static readonly Dictionary<CustomUIElement,string[]> dropdownLabels = new Dictionary<CustomUIElement,string[]>();
    private static readonly List<string> warnings = new List<string>();
    private static readonly Dictionary<CustomUIElement, float> sliderValues = new Dictionary<CustomUIElement, float>();
    private static readonly Dictionary<CustomUIElement, string> factorLabels = new Dictionary<CustomUIElement, string>();
    private static readonly Dictionary<CustomUIElement, Action<float>> onSlide = new Dictionary<CustomUIElement, Action<float>>();
    private static readonly Dictionary<CustomUIElement, Action<string>> onType = new Dictionary<CustomUIElement, Action<string>>();
    private static readonly Dictionary<CustomUIElement, Action<string>> onEnd = new Dictionary<CustomUIElement, Action<string>>();
    private static Action resetCaptions;
    private static readonly Dictionary<CustomUIElement, bool> followValues = new Dictionary<CustomUIElement, bool>();
    private static readonly Dictionary<CustomUIElement, Action<bool>> followCallbacks = new Dictionary<CustomUIElement, Action<bool>>();
    private static readonly HashSet<CustomUIElement> visibleRates = new HashSet<CustomUIElement>();
    private static Action expandRates;
    private static bool SetFollow(CustomUIElement __instance, bool __0, ref CustomUIElement __result)
    { followValues[__instance] = __0; __result = __instance; return false; }
    private static bool GetFollow(CustomUIElement __instance, ref bool __result)
    { __result = followValues[__instance]; return false; }
    private static bool FollowCallback(CustomUIElement __instance, Action<bool> __0, ref CustomUIElement __result)
    { followCallbacks.Add(__instance, __0); __result = __instance; return false; }
    private static bool Disclosure(Action __2, ref CustomUIElement __result)
    { expandRates = __2; __result = StandIn<CustomUIElement>(); return false; }
    private static bool RowVisibility(CustomUIElement __0, bool __1)
    { if (__1) visibleRates.Add(__0); else visibleRates.Remove(__0); return false; }

    private static bool SetFactorLabel(CustomUIElement __instance, string __0, ref CustomUIElement __result)
    { factorLabels[__instance] = __0; __result = __instance; return false; }
    private static bool TypingCallback(CustomUIElement __instance, Action<string> __0, ref CustomUIElement __result)
    { onType.Add(__instance, __0); __result = __instance; return false; }
    private static bool EndEditCallback(CustomUIElement __instance, Action<string> __0, ref CustomUIElement __result)
    { onEnd.Add(__instance, __0); __result = __instance; return false; }
    private static bool SetInputText(CustomUIElement __instance, string __0, bool __1, ref CustomUIElement __result)
    {
        if (__1) throw new Exception("Formatting an input field should not notify listeners");
        return SetFactorLabel(__instance, __0, ref __result);
    }
    private static bool SlideCallback(CustomUIElement __instance, Action<float> __0, ref CustomUIElement __result)
    { onSlide.Add(__instance, __0); __result = __instance; return false; }
    private static bool ResetCallback(CustomUIElement __instance, Action __0, ref CustomUIElement __result)
    { resetCaptions += __0; __result = __instance; return false; }

    private static bool SetSliderFloat(CustomUIElement __instance, float __0, ref CustomUIElement __result)
    {
        sliderValues[__instance] = __0;
        __result = __instance;
        return false;
    }
    private static bool GetSliderFloat(CustomUIElement __instance, ref float __result)
    { __result = sliderValues[__instance]; return false; }

    public static string ToJsonInternal(object value, bool pretty) =>
        JsonConvert.SerializeObject(value, pretty ? Formatting.Indented : Formatting.None);
    public static object FromJsonInternal(string value, object existing, Type type) =>
        JsonConvert.DeserializeObject(value, type);

    private static bool SetOptions(IList<string> __0, CustomUIElement __instance, ref CustomUIElement __result)
    {
        dropdownLabels[__instance] = __0.ToArray();
        __result = __instance;
        return false;
    }

    private static bool SetIndex(int __0, bool __1, CustomUIElement __instance, ref CustomUIElement __result)
    {
        if (__1) throw new Exception("Drawing a dropdown triggered a change");
        dropdownIndices[__instance] = __0;
        __result = __instance;
        return false;
    }

    private static bool GetIndex(CustomUIElement __instance, ref int __result) { __result = dropdownIndices[__instance]; return false; }
    private static bool LogWarning(string __0) { warnings.Add(__0); return false; }

    private static int AuditConfig(Assembly mod, ModManifest manifest)
    {
        Locale = WantedLocale;
        SelectedLocale.Identifier = new UnityEngine.Localization.LocaleIdentifier(Locale);
        AuditProfileRoot = Path.Combine(Environment.CurrentDirectory, "profile-" + Locale);
        var folder = Path.Combine(AuditProfileRoot, "ModConfigs");
        System.IO.Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, ModId + ".json");
        bool restarting = File.Exists(path);
        const string key = "machine_animation_mode";
        const string purityKey = "medicine_purity_baseline";
        string[] purityOptions = { "street_standard", "near_pharma", "pharma_grade" };
        int purityIndex = Locale == "en" ? 1 : 2;
        int expected = Locale == "zh" ? 2 : Locale == "en" ? 3 : 1;
        var canonical = new[] { "always", "on_use", "static", "follow_vanilla" };
        bool legacyReader = mod.GetType(ModId + ".MachineMotion").GetMethod("AppendLegacyChoices",
            BindingFlags.Static | BindingFlags.NonPublic) != null;
        string initial = legacyReader
            ? new[] { "", "成功操作时播放", "静态贴图 / Static", "跟随原版机器运行动画" }[expected]
            : canonical[expected];
        if (!restarting)
            File.WriteAllText(path, JsonConvert.SerializeObject(new { entries = new[] {
                new { key, value = initial }, new { key = "future_setting", value = "keep-me" }
            } }));
        var before = File.ReadAllBytes(path);
        var entry = (IMod)Activator.CreateInstance(mod.GetType(ModId + ".Entry"));
        entry.Init(manifest);
        var config = ModConfig.Find(ModId);
        const string certKey = "certification_mode";
        var cert = (ConfigEntry<string>)config.Get(certKey);
        var settings = mod.GetType(ModId + ".CertificationSettings");
        bool Waived() => (bool)AccessTools.Property(settings, "WaiveCertification").GetValue(null);
        Check(cert.Default == "standard" && cert.Choices.SequenceEqual(new[] { "standard", "waived" }) &&
            cert.Label() == ModHelper.GetLocalized(ModId, "cert_mode_label") &&
            cert.Tooltip() == ModHelper.GetLocalized(ModId, "cert_mode_tip") && Waived() == restarting,
            Locale + " certification defaults to standard and reloads the waiver");
        var purity = (ConfigEntry<string>)config.Get(purityKey);
        Check(purity.Choices.SequenceEqual(purityOptions) && purity.Default == purityOptions[0] &&
            purity.Label() == ModHelper.GetLocalized(ModId, "purity_baseline_label") &&
            purity.Tooltip() == ModHelper.GetLocalized(ModId, "purity_baseline_tip") &&
            purity.Value == purityOptions[restarting ? purityIndex : 0],
            Locale + " native purity setting defaults to street standard and restores its saved selection");
        string ActiveBaseline() => (string)AccessTools.Property(mod.GetType(ModId + ".MedicinePuritySettings"), "Baseline").GetValue(null);
        var setting = (ConfigEntry<string>)config.Get(key);
        Check(setting.Choices.Take(4).SequenceEqual(canonical) && setting.Choices.Length == (legacyReader ? 12 : 4),
            "Four stable choices are sufficient after physical retirement of the eight historical spellings");
        Check(setting.Value == (restarting ? canonical[expected] : initial) && before.SequenceEqual(File.ReadAllBytes(path)),
            restarting ? "Fresh process loaded canonical choice without rewriting its file" : "Native load preserved the input choice and file");
        var scene = new Harmony("test.config.window");
        var originalWindows = WindowsHandler.current;
        var manager = AccessTools.Property(typeof(CustomUIManager), "Instance");
        var originalManager = manager.GetValue(null);
        void Prefix(Type type, string member, string handler) =>
            scene.Patch(AccessTools.Method(type, member), prefix: new HarmonyMethod(typeof(WaterQualityChecks), handler));
        try
        {
            Prefix(typeof(LocHelper), "HasEntry", nameof(HasItemName));
            Prefix(typeof(CustomUIElement), "SetOptions", nameof(SetOptions));
            Prefix(typeof(CustomUIElement), "SetIndex", nameof(SetIndex));
            Prefix(typeof(CustomUIElement), "GetIndex", nameof(GetIndex));
            Prefix(typeof(CustomUIElement), "SetFloat", nameof(SetSliderFloat));
            Prefix(typeof(CustomUIElement), "GetFloat", nameof(GetSliderFloat));
            Prefix(typeof(CustomUIElement), "SetBool", nameof(SetFollow));
            Prefix(typeof(CustomUIElement), "GetBool", nameof(GetFollow));
            Prefix(typeof(CustomUIElement), "OnToggle", nameof(FollowCallback));
            var yields = mod.GetType(ModId + ".ReactionYieldMenu");
            Prefix(yields, "JoinRow", nameof(SkipRendering));
            Prefix(yields, "ShowRow", nameof(RowVisibility));
            Prefix(yields, "AddDisclosure", nameof(Disclosure));
            Prefix(typeof(CustomUIElement), "SetText", nameof(SetFactorLabel));
            Prefix(typeof(CustomUIElement), "SetString", nameof(SetInputText));
            Prefix(typeof(CustomUIElement), "OnInputChanged", nameof(TypingCallback));
            Prefix(typeof(CustomUIElement), "OnInput", nameof(EndEditCallback));
            Prefix(typeof(CustomUIElement), "OnSlider", nameof(SlideCallback));
            Prefix(typeof(CustomUIElement), "OnClick", nameof(ResetCallback));
            Prefix(mod.GetType(ModId + ".Entry"), "Warn", nameof(LogWarning));
            var menu = StandIn<CustomUIWindow>();
            var widget = StandIn<CustomUIElement>();
            AccessTools.Field(typeof(CustomUIWindow), "root").SetValue(menu, StandIn<UnityEngine.GameObject>());
            AccessTools.Field(typeof(CustomUIElement), "root").SetValue(widget, StandIn<UnityEngine.GameObject>());
            var purityWidget = StandIn<CustomUIElement>();
            AccessTools.Field(typeof(CustomUIElement), "root").SetValue(purityWidget, StandIn<UnityEngine.GameObject>());
            var certWidget = StandIn<CustomUIElement>();
            AccessTools.Field(typeof(CustomUIElement), "root").SetValue(certWidget, StandIn<UnityEngine.GameObject>());
            var widgets = new Dictionary<string, CustomUIElement> { { key, widget }, { purityKey, purityWidget }, { certKey, certWidget } };
            AccessTools.Field(typeof(CustomUIWindow), "elements").SetValue(menu, widgets);
            widgets["reset"] = StandIn<CustomUIElement>();
            string[] keys = { "module_performance_factor", "module_efficiency_factor", "module_quality_factor" };
            float[] chosen = { 0.5f, 2f, 0.2f };
            var factors = keys.Select(k => (ConfigEntry<float>)config.Get(k)).ToArray();
            for (int i = 0; i < keys.Length; i++)
            {
                var factor = factors[i];
                Check(factor.HasRange && factor.Min == 0.2f && factor.Max == 2f && factor.Default == 1f &&
                    factor.Value == (restarting ? chosen[i] : 1f) && factor.Label() == ModHelper.GetLocalized(ModId, keys[i]) &&
                    factor.Tooltip().StartsWith(ModHelper.GetLocalized(ModId, "module_factor_tip") + "\n\n") &&
                    factor.Tooltip().Contains(ExpectedPercent("+50")), Locale + " native slider example " + keys[i]);
                widgets[keys[i]] = StandIn<CustomUIElement>();
                AccessTools.Field(typeof(CustomUIElement), "root").SetValue(widgets[keys[i]], StandIn<UnityEngine.GameObject>());
                var input = AccessTools.Field(typeof(CustomUIElement), "input");
                var nativeInput = (UnityEngine.Object)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(input.FieldType);
                AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(nativeInput, new IntPtr(1));
                input.SetValue(widgets[keys[i]], nativeInput);
                sliderValues[widgets[keys[i]]] = factor.Value;
                widgets["label_" + keys[i]] = StandIn<CustomUIElement>();
                factorLabels[widgets["label_" + keys[i]]] = factor.Label() + " [info]";
            }
            const string totalKey = "reaction_yield";
            string[] ingredients = { "pe_antibiotic", "pe_oxymo", "pe_naloxgone", "pe_salve", "pe_immunivax", "pe_biogel", "synaprest", "pe_active_gel" };
            int Rate(string id) => (int)AccessTools.Method(mod.GetType(ModId + ".ReactionYieldSettings"), "Percent").Invoke(null, new object[] {id});
            CustomUIElement Widget(string id)
            {
                var element = widgets[id] = StandIn<CustomUIElement>();
                AccessTools.Field(typeof(CustomUIElement), "root").SetValue(element, StandIn<UnityEngine.GameObject>());
                return element;
            }
            foreach (string id in ingredients.Select(s => totalKey + "_" + s).Prepend(totalKey))
            {
                var rate = (ConfigEntry<int>)config.Get(id);
                Check(rate.HasRange && rate.Min == 10 && rate.Max == 300 && rate.Default == 100 &&
                    !string.IsNullOrEmpty(rate.Label()), "Integer yield slider " + id);
                var control = Widget(id);
                var input = AccessTools.Field(typeof(CustomUIElement), "input");
                input.SetValue(control, input.GetValue(widgets[keys[0]]));
                sliderValues[control] = rate.Value;
                if (id == totalKey) continue;
                var follow = (ConfigEntry<bool>)config.Get(id + "_follow");
                followValues[Widget(follow.Key)] = follow.Value;
            }
            var totalSlider = widgets[totalKey];
            var gelSlider = widgets[totalKey + "_pe_active_gel"];
            var gelFollow = widgets[totalKey + "_pe_active_gel_follow"];
            var packages = (List<LoadedMod>)AccessTools.Field(typeof(ModLoader), "mods").GetValue(null);
            var package = packages.Single(p => p.Manifest.ID == ModId);
            packages.Remove(package);
            try { entry.OnEnable(); }
            finally { packages.Add(package); }
            if (!restarting) CheckBalanceFiles(mod);
            int BatchPower() => (int)AccessTools.Method(mod.GetType(ModId + ".CertificateMachine"), "BatchPowerCost").Invoke(null, new object[] {64});
            Check(BatchPower() == (restarting ? 1 : 5), "Gameplay starts with the factors saved in this profile");
            WindowsHandler.current = StandIn<WindowsHandler>();
            var openMachine = StandIn<PixelWindow>();
            AccessTools.Field(typeof(WindowsHandler), "<visibleWindows>k__BackingField").SetValue(WindowsHandler.current, new List<PixelWindow>{openMachine});
            var item = NewItem("PE_pharma_certifier");
            AccessTools.Field(typeof(GameItem), "<contentWindow>k__BackingField").SetValue(item, openMachine);
            var bindings = mod.GetType(ModId + ".MachineWindowLanguage");
            var visibleCost = BatchPower();
            Action refreshOpenQuote = () => visibleCost = BatchPower();
            AccessTools.Method(bindings, "Attach").Invoke(Activator.CreateInstance(bindings, true), new object[] {item, refreshOpenQuote});
            var draw = AccessTools.Method(mod.GetType(ModId + ".MachineMotion"), "LocalizeConfig");
            draw.Invoke(null, new object[] { menu });
            AccessTools.Method(mod.GetType(ModId + ".MedicinePuritySettings"), "LocalizeWindow").Invoke(null, new object[] {menu});
            AccessTools.Method(settings, "LocalizeWindow").Invoke(null, new object[] {menu});
            Check(dropdownLabels[certWidget].SequenceEqual(new[] { "cert_mode_standard", "cert_mode_waived" }
                .Select(k => ModHelper.GetLocalized(ModId, k))) && dropdownIndices[certWidget] == (restarting ? 1 : 0),
                Locale + " localized certification mode");
            string[] purityLabels = { "purity_standard_street", "purity_standard_near", "purity_standard_pharma" };
            Check(dropdownLabels[purityWidget].SequenceEqual(purityLabels.Select(k => ModHelper.GetLocalized(ModId, k))) &&
                dropdownLabels[purityWidget].Distinct().Count() == 3 && !dropdownLabels[purityWidget].Intersect(purityLabels).Any() &&
                dropdownIndices[purityWidget] == (restarting ? purityIndex : 0), Locale + " has three localized purity grades");
            var rates = AccessTools.Method(mod.GetType(ModId + ".MachineModuleSettings"), "LocalizeWindow");
            var ui = StandIn<CustomUIManager>();
            var openMenus = new Dictionary<string, CustomUIWindow> { {"mod_config:" + ModId, menu} };
            AccessTools.Field(typeof(CustomUIManager), "windowsById").SetValue(ui, openMenus);
            AccessTools.Field(typeof(CustomUIManager), "windowOrder").SetValue(ui, new List<CustomUIWindow> {menu});
            manager.SetValue(null, ui);
            rates.Invoke(null, new object[] { menu });
            rates.Invoke(null, new object[] { menu });
            var setupYield = AccessTools.Method(yields, "LocalizeWindow");
            setupYield.Invoke(null, new object[] {menu});
            setupYield.Invoke(null, new object[] {menu});
            Check(visibleRates.Count == 0 && Rate("pe_biogel") == (restarting ? 150 : 100) &&
                Rate("pe_active_gel") == (restarting ? 120 : 100) && followValues[gelFollow] == !restarting,
                "Yield starts collapsed with saved per-ingredient override and global rate");
            expandRates();
            Check(visibleRates.Count == 8, "Expand all eight ingredient rows");
            onEnd[totalSlider]("1");
            Check(sliderValues[totalSlider] == 10, "Yield lower bound");
            onEnd[gelSlider]("450%");
            Check(!followValues[gelFollow] && sliderValues[gelSlider] == 300, "Editing clamps high and detaches from global yield");
            onSlide[totalSlider](178);
            Check(sliderValues[gelSlider] == 300 && sliderValues[widgets[totalKey + "_pe_biogel"]] == 178,
                "Dragging total changes only linked rows");
            var linked = widgets[totalKey + "_pe_biogel"];
            foreach (string text in new[] { "178", "17x" })
            {
                onType[totalSlider]("17");
                Check(sliderValues[linked] == 17 && sliderValues[gelSlider] == 300, "Only linked yields preview partial input");
                onType[totalSlider](text);
                onEnd[totalSlider](text);
                Check(sliderValues[totalSlider] == 178 && sliderValues[linked] == 178 &&
                    factorLabels[linked] == "178" && sliderValues[gelSlider] == 300,
                    "Linked yields follow a return to the confirmed total after typing " + text);
            }
            followValues[gelFollow] = true;
            followCallbacks[gelFollow](true);
            onEnd[totalSlider]("155%");
            Check(sliderValues[gelSlider] == 155 && factorLabels[gelSlider] == "155", "Re-link picks up the new global value");
            onType[totalSlider]("12");
            onEnd[totalSlider]("12.3.4");
            Check(sliderValues[totalSlider] == 155 && sliderValues[gelSlider] == 155 &&
                followValues[gelFollow], "Invalid edits restore the confirmed total and all linked readouts");
            expandRates();
            Check(visibleRates.Count == 0 && Rate("pe_active_gel") == (restarting ? 120 : 100), "Collapsed edits stay pending");
            var perfSlider = widgets[keys[0]];
            onSlide[perfSlider](0.7358f);
            Check(sliderValues[perfSlider] == 0.74f && factorLabels[perfSlider] == (UsesDecimalComma ? "0,74" : "0.74") &&
                factorLabels[widgets["label_" + keys[0]]].EndsWith("[info]") &&
                factors[0].Value == (restarting ? chosen[0] : 1f), "Dragging previews the rounded multiplier and preserves the help link without applying");
            string Msg(string id, params object[] args) => ModHelper.GetLocalized(ModId, id, args);
            string Company(string id) => (string)AccessTools.Method(mod.GetType(ModId + ".CompanyPlates"), "CompanyName").Invoke(null, new object[]{id, null});
            onType[perfSlider]("1,60");
            Check(sliderValues[perfSlider] == 1.6f && factors[0].Tooltip().Contains(Msg("module_performance_example", 50, Msg("volume_ml", 36), 130)) &&
                factors[0].Tooltip().Contains(Msg("module_extract_next", 25, Company("pastel"))) && factors[0].Tooltip().Contains(Company("ashvins")),
                Locale + " typing updates the live tooltip and uses the remaining nominal bonus for the next issuer");
            onEnd[perfSlider]("1,60");
            onType[perfSlider]("");
            onEnd[perfSlider]("1.2.3");
            Check(sliderValues[perfSlider] == 1.6f && factorLabels[perfSlider] == (UsesDecimalComma ? "1,6" : "1.6"), "Invalid input restores the previous confirmed draft");
            onEnd[perfSlider]("0.194");
            Check(sliderValues[perfSlider] == 0.2f && factors[0].Tooltip().Contains(Msg("module_extract_next", 200, Company("carmicheal"))) &&
                !factors[0].Tooltip().Contains(Msg("module_extract_ready", Company("carmicheal"))), "Lower bound shows the first still-locked issuer");
            onEnd[perfSlider]("0.995");
            Check(sliderValues[perfSlider] == 1f && factors[0].Tooltip().Contains(Msg("module_extract_ready", Company("carmicheal"))) &&
                factors[0].Tooltip().Contains(Msg("module_extract_next", 30, Company("ashvins"))), "Rounded input at the exact first gate lists the available issuer and the next gap");
            var effSlider = widgets[keys[1]];
            onEnd[effSlider]("9.99");
            Check(sliderValues[effSlider] == 2f && factors[1].Tooltip().Contains(Msg("module_efficiency_example", 50, 1, 1, 1)) &&
                factors[1].Tooltip().Contains(Msg("module_efficiency_isotope", 5, 15)), "Upper bound shows capped isotope and energy costs");
            var qualitySlider = widgets[keys[2]];
            onEnd[qualitySlider]("1");
            Check(factors[2].Tooltip().Contains(Msg("module_quality_example", 50, 130)) &&
                factors[2].Tooltip().Contains(Msg("module_certify_next", 50, Msg("drug_synaprest_short"))), "Quality preview lists particle size and the next certification gap");
            onEnd[qualitySlider]("2");
            Check(factors[2].Tooltip().Contains(Msg("module_quality_example", 50, 80)) && factors[2].Tooltip().Contains(Msg("module_certify_all")),
                "Quality preview switches to all certifiable drugs at the final gate");
            string oldBalance = File.ReadAllText("Balance.json");
            var reload = AccessTools.Method(mod.GetType(ModId + ".Settings"), "Reset");
            try
            {
                File.WriteAllText("Balance.json", "{\"ExtractionPerformance\":{\"carmicheal\":80,\"ashvins\":80,\"pastel\":90},\"Centrifuge\":{\"LimitUL\":1000}}");
                reload.Invoke(null, null);
                Check(factors[0].Tooltip().Contains(Msg("module_extract_next", 30, Company("carmicheal") + Msg("list_sep") + Company("ashvins"))) &&
                    factors[0].Tooltip().Contains(Msg("module_performance_example", 50, Msg("volume_ml", 11), 100)), "Preview honors custom balance and groups tied next issuers");
                onEnd[perfSlider]("2");
                Check(factors[0].Tooltip().Contains(Msg("module_extract_all")), "All issuers available under custom balance");
            }
            finally { File.WriteAllText("Balance.json", oldBalance); reload.Invoke(null, null); }
            var localized = new[] { "motion_mode_always", "motion_mode_on_use", "motion_mode_static", "motion_mode_follow" };
            var widgetLabels = dropdownLabels[widget];
            Check(widgetLabels.SequenceEqual(localized.Select(k => ModHelper.GetLocalized(ModId, k))) &&
                widgetLabels.Distinct().Count() == 4 && !widgetLabels.Intersect(localized).Any() &&
                dropdownIndices[widget] == expected && before.SequenceEqual(File.ReadAllBytes(path)), Locale + " renders four labels without writing");
            AccessTools.Method(typeof(ModConfigWindow), "ResetWidgets").Invoke(null, new object[] { menu, config });
            resetCaptions();
            Check(dropdownIndices[widget] == 0 && dropdownIndices[purityWidget] == 0 && ActiveBaseline() == purityOptions[restarting ? purityIndex : 0] &&
                keys.All(k => sliderValues[widgets[k]] == 1f && factorLabels[widgets[k]] == (UsesDecimalComma ? "1,0" : "1.0")) &&
                factors[0].Tooltip().Contains(Msg("module_extract_next", 30, Company("ashvins"))) && BatchPower() == (restarting ? 1 : 5) &&
                before.SequenceEqual(File.ReadAllBytes(path)), "Reset is pending until Apply");
            Check(dropdownIndices[certWidget] == 0 && Waived() == restarting, "Reset is only a draft until Apply");
            Check(sliderValues[totalSlider] == 100 && sliderValues[gelSlider] == 100 && followValues.Values.All(v => v),
                "Reset restores all yields and links");
            expandRates();
            onSlide[gelSlider](120);
            onEnd[totalSlider]("150");
            expandRates();
            dropdownIndices[certWidget] = 1;
            dropdownIndices[widget] = expected;
            dropdownIndices[purityWidget] = purityIndex;
            for (int i = 0; i < keys.Length; i++) onType[widgets[keys[i]]](chosen[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
            AccessTools.Method(typeof(ModConfigWindow), "Apply").Invoke(null, new object[] { menu, config });
            // The guide's particle-size reference becomes available after locale/tables.
            Ready = true;
            ((Action<LoadedMod>)AccessTools.Field(typeof(ModHook), "OnModAssetsLoaded").GetValue(null))(package);
            var saved = (JArray)JObject.Parse(File.ReadAllText(path))["entries"];
            Check(ingredients.All(id => Rate(id) == (id == "pe_active_gel" ? 120 : 150)), "Apply retains overrides while collapsed");
            Check(Waived() && (string)saved.Single(j => (string)j["key"] == certKey)["value"] == "waived", "Applied certification waiver");
            Check((string)saved.Single(j => (string)j["key"] == key)["value"] == canonical[expected] &&
                (string)saved.Single(j => (string)j["key"] == purityKey)["value"] == purityOptions[purityIndex] && ActiveBaseline() == purityOptions[purityIndex] &&
                (string)saved.Single(j => (string)j["key"] == "future_setting")["value"] == "keep-me",
                Locale + " native Apply persists the canonical value alongside unknown keys");
            Check(factors.Select(f => f.Value).SequenceEqual(chosen) && BatchPower() == 1 && visibleCost == 1,
                "Applied sliders [" + string.Join(", ", factors.Select(f => f.Value)) + "] must give a 1 kJ batch, observed " + BatchPower());
            var guide = ModHelper.ParsePaperBook(File.ReadAllText("certification_guide.json"));
            var edition = (PaperBookData)AccessTools.Method(mod.GetType(ModId + ".PharmaGuide"), "Edition").Invoke(null, new object[] {guide, 4});
            Check(edition.pages.Single(p => p.name == "synaprest").slots["reaction"].Contains("3") &&
                edition.pages.Single(p => p.name == "salve").slots["reaction"].Contains("3"),
                "The two explicit handbook yields change from two to three parts at 150%");
            Check(edition.pages.Count(p => p.slots.TryGetValue("certification", out var label) &&
                label == ModHelper.GetLocalized(ModId, "guide_cert_waived")) == 6, "Only the six patent recipes show the waiver");
            var slots = edition.pages.SelectMany(p => p.slots).ToList();
            string SlotText(string name) => slots.Single(pair => pair.Key == name).Value;
            Check(SlotText("guide_p3_cert_use").Contains(ExpectedPercent("+100")) && SlotText("guide_p3_cert_use").Contains(ExpectedPercent("+240")) &&
                SlotText("guide_p3_cent_coarse").Contains(ExpectedPercent("+650")) && SlotText("guide_p3_cent_fine").Contains(ExpectedPercent("+850")) &&
                SlotText("pastel_quality").Contains(ExpectedPercent("+500")),
                Locale + " handbook shows configured separation, extraction and certification requirements");
            if (restarting)
            {
                Check(before.SequenceEqual(File.ReadAllBytes(path)), "No-op Apply preserves canonical file bytes");
                AccessTools.Method(typeof(ModConfigWindow), "ResetWidgets").Invoke(null, new object[] {menu, config});
                AccessTools.Method(typeof(ModConfigWindow), "Apply").Invoke(null, new object[] {menu, config});
                Check(ingredients.All(id => Rate(id) == 100), "Apply reset restores default yield for every ingredient");
                Check(!Waived() && ActiveBaseline() == "street_standard" && factors.All(f => f.Value == 1f) && BatchPower() == 5 && visibleCost == 5,
                    "Applying reset restores the street baseline, stock effects and the open window");
            }
            else
            {
                Check(warnings.Count(w => w.Contains("未找到 Balance.json")) == 1 &&
                    warnings.Any(w => w.Contains("Balance.json 读取或校验失败")) && !warnings.Any(w => w.Contains("Unknown mod")),
                    "Missing and malformed balance files have distinct diagnostics");
                Check(warnings.Any(w => w.Contains("Drugs.Immunivax.DsoeUL")) && warnings.Any(w => w.Contains("Drugs.Salve.MinimumPurity")) &&
                    (!legacyReader || warnings.Any(w => w.Contains("旧版 Balance.json 已停止支持"))), "Warnings name obsolete formats and exact unknown paths");
            }
        }
        finally { manager.SetValue(null, originalManager); WindowsHandler.current = originalWindows; entry.OnDisable(); scene.UnpatchAll(scene.Id); }
        return 0;
    }
}
