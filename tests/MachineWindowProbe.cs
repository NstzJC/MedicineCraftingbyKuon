using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;

// Exercise the shipped window builders and language callbacks. Only widget drawing
// is substituted because the standalone game Mono process has no Unity canvas.
internal static class MachineWindowProbe
{
    private static readonly Dictionary<object, string> captions = new Dictionary<object, string>();
    private static readonly Dictionary<MachineryPanel, PixelElement> contents = new Dictionary<MachineryPanel, PixelElement>();
    private static readonly Dictionary<PixelWindow, MachineryPanel[]> layouts = new Dictionary<PixelWindow, MachineryPanel[]>();
    private static T Widget<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

    private static bool DrawCaption<T>(T __instance, string __0, ref T __result)
    {
        captions[__instance] = __0;
        __result = __instance;
        return false;
    }
    private static bool Panel(string __0, PixelElement __1, ref MachineryPanel __result)
    {
        __result = Widget<MachineryPanel>();
        contents[__result] = __1;
        captions[__result] = __0;
        return false;
    }
    private static bool Battery(GameSlotInventory __0, ref MachineryPanel __result) =>
        Panel("", __0, ref __result);
    private static bool Width(MachineryPanel __instance, ref MachineryPanel __result)
    { __result = __instance; return false; }
    private static bool Window(MachineryPanel[] __1, ref PixelWindow __result)
    {
        __result = Widget<PixelWindow>();
        layouts[__result] = __1;
        return false;
    }
    private static bool SkipReadout() => false;

    internal static void Check(Assembly mod, LoadedMod package, Action<string> select, string from, string to)
    {
        var h = new Harmony("test.medicine.window-renderer");
        void Before(MethodInfo method, string prefix) => h.Patch(method, prefix: new HarmonyMethod(typeof(MachineWindowProbe), prefix));
        void Caption(Type widget, string method) =>
            h.Patch(AccessTools.Method(widget, method, new[] { typeof(string) }),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(MachineWindowProbe), nameof(DrawCaption)).MakeGenericMethod(widget)));
        var owner = mod.GetType("MedicineCraftingbyKuon.MachineWindowLanguage", true);
        var windows = new List<Action<string>>();
        try
        {
            Before(AccessTools.Method(typeof(MachineHelper), "CreateMachineryWindow", new[] { typeof(bool), typeof(MachineryPanel[]) }), nameof(Window));
            Before(AccessTools.Method(typeof(MachineHelper), "PowerPanel"), nameof(Battery));
            Before(AccessTools.Method(typeof(MachineHelper), "Panel"), nameof(Panel));
            Before(AccessTools.Method(typeof(MachineryPanel), "SetMinWidth"), nameof(Width));
            Caption(typeof(PixelWindow), "SetTitle");
            Caption(typeof(MachineryPanel), "SetLabel");
            Caption(typeof(MachineryButton), "SetText");
            Caption(typeof(MachineryRadioButton), "SetText");

            foreach (string machineName in new[] { "CertificateMachine", "Centrifuge" })
            {
                var type = mod.GetType("MedicineCraftingbyKuon." + machineName, true);
                var machine = FormatterServices.GetUninitializedObject(type);
                var item = Widget<GameItemElement>();
                bool cert = machineName == "CertificateMachine";
                void Field(string name, object value) => AccessTools.Field(type, name).SetValue(machine, value);
                Field("machine", item);
                Field("battery", Widget<GameSlotInventory>());
                Field("modules", Widget<GameGridInventory>());
                var buttons = Enumerable.Range(0, cert ? 4 : 1).Select(_ => Widget<MachineryButton>()).ToArray();
                var extract = Widget<MachineryButton>();
                var smart = Widget<MachineryRadioButton>();
                if (cert)
                {
                    Field("drugs", Widget<GameGridInventory>()); Field("plate", Widget<GameSlotInventory>()); Field("chip", Widget<GameSlotInventory>());
                    Field("certify", buttons); Field("extract", extract); Field("smartExtraction", smart);
                }
                else
                {
                    Field("input", Widget<GameSlotInventory>()); Field("output", Widget<GameSlotInventory>()); Field("start", buttons[0]);
                }
                Before(AccessTools.Method(type, "Refresh"), nameof(SkipReadout));
                var binding = Activator.CreateInstance(owner, true);
                var win = (PixelWindow)AccessTools.Method(type, "CreateWindow").Invoke(machine, new[] { binding, Widget<MachineryText>() });
                AccessTools.Field(typeof(GameItem), "<contentWindow>k__BackingField").SetValue(item, win);
                var update = (Action)Delegate.CreateDelegate(typeof(Action), machine, AccessTools.Method(type, "RefreshWindowControls"));
                AccessTools.Method(owner, "Attach").Invoke(binding, new object[] { item, update });
                var panels = layouts[win].ToArray();
                var storage = panels.Select(panel => contents[panel]).ToArray();
                var panelKeys = cert ? new[] { "panel_modules", "panel_drugs", "panel_plate", "chip_name", "panel_certify" }
                    : new[] { "panel_modules", "panel_input", "panel_output", "panel_centrifuge" };
                windows.Add(language => {
                    if (language == from) win.openCallback();
                    else AccessTools.Method(owner, "Refresh").Invoke(null, new object[] { item });
                    var texts = package.Localization[language];
                    bool ok = item.contentWindow == win && layouts[win].SequenceEqual(panels) && panels.Select(panel => contents[panel]).SequenceEqual(storage) &&
                        captions[win] == texts[cert ? "certifier_name" : "centrifuge_name"] &&
                        panelKeys.Select((key, i) => captions[panels[i + 1]] == texts[key]).All(match => match) &&
                        buttons.Select((button, i) => captions[button] == texts[cert ? "cert_btn_" + i : "centrifuge_btn_start"]).All(match => match) &&
                        (!cert || (captions[extract] == texts["cert_btn_extract"] && captions[smart] == texts["certifier_smart_extract"] &&
                            smart.description == texts["certifier_smart_extract_tip"]));
                    if (!ok) throw new Exception(machineName + " reused a stale label or replaced its storage on " + language);
                    Console.WriteLine("OK  " + machineName + " relabels existing controls with original storage on " + language);
                });
            }
            foreach (var verify in windows) verify(from);
            select(to);
            foreach (var verify in windows) verify(to);
        }
        finally
        {
            h.UnpatchAll(h.Id);
            captions.Clear(); contents.Clear(); layouts.Clear();
        }
    }
}
