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
    private static int widgetIndex;
    private static string[] widgetLabels;
    private static readonly List<string> warnings = new List<string>();

    public static string ToJsonInternal(object value, bool pretty) =>
        JsonConvert.SerializeObject(value, pretty ? Formatting.Indented : Formatting.None);
    public static object FromJsonInternal(string value, object existing, Type type) =>
        JsonConvert.DeserializeObject(value, type);

    private static bool SetOptions(IList<string> __0, CustomUIElement __instance, ref CustomUIElement __result)
    {
        widgetLabels = __0.ToArray();
        __result = __instance;
        return false;
    }

    private static bool SetIndex(int __0, bool __1, CustomUIElement __instance, ref CustomUIElement __result)
    {
        if (__1) throw new Exception("Drawing a dropdown triggered a change");
        widgetIndex = __0;
        __result = __instance;
        return false;
    }

    private static bool GetIndex(ref int __result) { __result = widgetIndex; return false; }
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
        var setting = (ConfigEntry<string>)config.Get(key);
        Check(setting.Choices.Take(4).SequenceEqual(canonical) && setting.Choices.Length == (legacyReader ? 12 : 4),
            "Four stable choices are sufficient after physical retirement of the eight historical spellings");
        Check(setting.Value == (restarting ? canonical[expected] : initial) && before.SequenceEqual(File.ReadAllBytes(path)),
            restarting ? "Fresh process loaded canonical choice without rewriting its file" : "Native load preserved the input choice and file");
        var scene = new Harmony("test.config.window");
        void Prefix(Type type, string member, string handler) =>
            scene.Patch(AccessTools.Method(type, member), prefix: new HarmonyMethod(typeof(WaterQualityChecks), handler));
        try
        {
            Prefix(typeof(CustomUIElement), "SetOptions", nameof(SetOptions));
            Prefix(typeof(CustomUIElement), "SetIndex", nameof(SetIndex));
            Prefix(typeof(CustomUIElement), "GetIndex", nameof(GetIndex));
            Prefix(mod.GetType(ModId + ".Entry"), "Warn", nameof(LogWarning));
            var menu = StandIn<CustomUIWindow>();
            var widget = StandIn<CustomUIElement>();
            AccessTools.Field(typeof(CustomUIWindow), "root").SetValue(menu, StandIn<UnityEngine.GameObject>());
            AccessTools.Field(typeof(CustomUIElement), "root").SetValue(widget, StandIn<UnityEngine.GameObject>());
            AccessTools.Field(typeof(CustomUIWindow), "elements").SetValue(menu, new Dictionary<string, CustomUIElement> { { key, widget } });
            var draw = AccessTools.Method(mod.GetType(ModId + ".MachineMotion"), "LocalizeConfig");
            draw.Invoke(null, new object[] { menu });
            var localized = new[] { "motion_mode_always", "motion_mode_on_use", "motion_mode_static", "motion_mode_follow" };
            Check(widgetLabels.SequenceEqual(localized.Select(k => ModHelper.GetLocalized(ModId, k))) &&
                widgetLabels.Distinct().Count() == 4 && !widgetLabels.Intersect(localized).Any() &&
                widgetIndex == expected && before.SequenceEqual(File.ReadAllBytes(path)), Locale + " renders four labels without writing");
            AccessTools.Method(typeof(ModConfigWindow), "ResetWidgets").Invoke(null, new object[] { menu, config });
            Check(widgetIndex == 0 && before.SequenceEqual(File.ReadAllBytes(path)), "Reset is pending until Apply");
            widgetIndex = expected;
            AccessTools.Method(typeof(ModConfigWindow), "Apply").Invoke(null, new object[] { menu, config });
            var saved = (JArray)JObject.Parse(File.ReadAllText(path))["entries"];
            Check((string)saved.Single(j => (string)j["key"] == key)["value"] == canonical[expected] &&
                (string)saved.Single(j => (string)j["key"] == "future_setting")["value"] == "keep-me",
                Locale + " native Apply persists the canonical value alongside unknown keys");
            if (restarting) Check(before.SequenceEqual(File.ReadAllBytes(path)), "No-op Apply preserves canonical file bytes");
            else
            {
                CheckBalanceFiles(mod);
                Check(warnings.Any(w => w.Contains("Drugs.Immunivax.DsoeUL")) && warnings.Any(w => w.Contains("Drugs.Salve.MinimumPurity")) &&
                    (!legacyReader || warnings.Any(w => w.Contains("旧版 Balance.json 已停止支持"))), "Warnings name obsolete formats and exact unknown paths");
            }
        }
        finally { scene.UnpatchAll(scene.Id); }
        return 0;
    }
}
