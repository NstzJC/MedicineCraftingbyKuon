using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using static MedicineCraftingbyKuon.CentrifugeAdapter;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MedicineCraftingbyKuon
{
    internal sealed class Centrifuge
    {
        internal const int GridWidth = 4, GridHeight = 3;
        internal const string ArtKey = "pe_centrifuge";
        internal static int Price => Settings.Current.Prices.CentrifugePrice;
        private readonly GameSlotInventory battery = new GameSlotInventory();
        private readonly GameSlotInventory input = new GameSlotInventory();
        private readonly GameSlotInventory output = new GameSlotInventory();
        private readonly GameGridInventory modules = new GameGridInventory(MachineHelper.DEFAULT_MODULE_BAY_CONFIG, MachineHelper.DEFAULT_MODULE_BAY_WIDTH);
        private static string StartText => L.T("centrifuge_btn_start", "启动");
        private static string MachineName => L.T("centrifuge_name", "离心机");
        private readonly MachineryButton start = new MachineryButton(StartText, width: 54).SetFillWidth(false);
        private static int ReadoutLineLength => L.UsesCjkLayout ? 21 : 34;
        private readonly MachineryText forecast = new MachineryText("", 7, HorizontalAlignmentOptions.Left, false).SetMinHeight(0);
        private readonly GameItem machine;
        private bool busy;
        private bool ready;
        private Batch shown;
        private Contents choices;
        private GameItem previewInput;
        private Dictionary<Liquid, string> componentColors;
        private Liquid selected;

        internal static GameItem Create() => new Centrifuge().machine;

        private Centrifuge()
        {
            var language = new MachineWindowLanguage();
            var window = CreateWindow(language, MachineryStack.Vertical(forecast, start));
            window.SetTitle(MachineName);
            machine = ItemDirectory.CreateEmptyItem(MedicineCatalog.Centrifuge).SetContentWindow(window);
            machine.SetShape(new GridShapeBuilder().SetDataFill(GridWidth, GridHeight));
            if (!SaveManager.IsDecoding) Appearance(machine);
            machine.unitValue = Price;
            machine.EnableTag("CONTAINER_TAG");
            machine.EnableTag(MachineHelper.STANDARD_MACHINE_TAG);
            machine.mayStackItemFunc = (_, __) => false;
            MachineryHelper.InitMachinery(machine, 12);
            MachineHelper.SetupBatterySlot(battery, machine);
            MachineHelper.SetupModuleBay(modules, machine, Refresh);
            foreach (var slot in new[]{input,output})
            {
                slot.mayInventoryAddItemFunc = (b, _) => b.unitCount == 1 && b.IsTag("LIQUID_CONTAINER_TAG") && GeneralHelper.IsItemOwned(b);
                slot.SetBackgroundFadeSprite("Items/water_container4", "xl");
            }
            input.mayInventoryAddItemFunc = (item, _) => item.unitCount == 1 && GeneralHelper.IsItemOwned(item) &&
                CanSeparate(item);
            foreach (var slot in new[]{battery,input,output})
            {
                slot.onSlotAddItemEndFunc += (_, __, ___) => Refresh();
                slot.onSlotRemoveItemEndFunc += (_, __, ___) => Refresh();
            }
            var text = forecast.rectTransform.GetComponentInChildren<TextMeshProUGUI>(true);
            text.gameObject.AddComponent<CentrifugeLinks>().Bind(text, OptionAt, SelectComponent);
            start.SetCallback(Run);
            language.Attach(machine, RefreshWindowControls);
            machine.onOneSecondItemFunc += (_, __, ___) => Refresh();
            ModHelper.SetSource(machine, Entry.Id, Entry.DisplayName);
            if (!SaveManager.IsDecoding) MachineMotion.Track(machine);
            ready = true;
            Refresh();
        }

        private PixelWindow CreateWindow(MachineWindowLanguage language, PixelElement controls) =>
            MachineHelper.CreateMachineryWindow(true, MachineHelper.PowerPanel(battery),
                language.Panel(() => L.T("panel_modules", "通用模组"), modules, "module"),
                language.Panel(() => L.T("panel_input", "输入瓶"), input, "input"),
                language.Panel(() => L.T("panel_output", "接收瓶"), output, "output"),
                language.Panel(() => L.T("panel_centrifuge", "离心"), controls, "control").SetMinWidth(120));

        private void RefreshWindowControls()
        {
            machine.contentWindow.SetTitle(MachineName);
            start.SetText(StartText);
            Refresh();
        }

        internal static void Appearance(GameItem item)
        {
            item.useSpriteFromMod = true;
            item.SetSprite(Entry.Id, ArtKey);
            item.name = MachineName;
            item.shortDescription = L.T("centrifuge_desc", "点击带下划线的成分名，查看该成分的预计分离量。点击「启动」分离一次。默认选取粒径最大的成分，同粒径先取含量最多的。");
        }

        internal static CentrifugeRatings Ratings(int performance, int quality, int efficiency) =>
            new CentrifugeRatings(Settings.Current.Centrifuge, performance, quality, efficiency, MachineModuleSettings.Current);

        internal static string ModuleEffect(string tag, int bonus)
        {
            var basis = Ratings(0, 0, 0);
            switch (tag)
            {
                case ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT: return L.T("centrifuge_mod_perf", "单次上限 {0} mL", MachineReadout.Change(basis.Limit / 1000m, Ratings(bonus, 0, 0).Limit / 1000m));
                case ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT: return L.T("centrifuge_mod_eff", "每次耗电 {0} kJ", MachineReadout.Change(basis.Cost, Ratings(0, 0, bonus).Cost));
                case ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT: return L.T("centrifuge_mod_qual", "最低粒径 {0}", MachineReadout.Change(basis.Threshold, Ratings(0, bonus, 0).Threshold));
                default: return null;
            }
        }
        private static string NameOf(Liquid liquid) => string.IsNullOrWhiteSpace(liquid.displayName) ? liquid.identifier ?? L.T("liq_unknown", "未知成分") : liquid.displayName;

        private static string Reason(Issue issue, CentrifugeRatings r) => issue switch
        {
            Issue.Disabled => L.T("centrifuge_err_disabled", "模组已停用"),
            Issue.MachineNotOwned => L.T("centrifuge_err_buy", "购买后可使用"),
            Issue.Broken => L.T("centrifuge_err_broken", "需要先修理机器"),
            Issue.NoInput => L.T("centrifuge_err_no_in", "请放入输入瓶"),
            Issue.NoReceiver => L.T("centrifuge_err_no_out", "请放入接收瓶"),
            Issue.InvalidContainers => L.T("centrifuge_err_containers", "两边各放一只独立的液体容器"),
            Issue.NoBattery => L.T("centrifuge_err_no_bat", "请装入电池"),
            Issue.NotOwned => L.T("centrifuge_err_not_owned", "请使用自己的瓶子和电池"),
            Issue.Full => L.T("centrifuge_err_out_full", "接收瓶已满"),
            Issue.NoCapacity => L.T("centrifuge_err_low_perf", "性能过低，调整模组后可启动"),
            Issue.SmallParticles => L.T("centrifuge_err_small_particle", "剩余成分粒径小于 {0}", r.Threshold),
            Issue.Empty => L.T("centrifuge_err_empty", "输入瓶是空的"),
            Issue.Power => L.T("centrifuge_err_power", "电量不足，需要 {0} kJ", r.Cost),
            Issue.Unavailable => L.T("centrifuge_err_unavail", "该成分已不可分离"),
            _ => null
        };

        private static string Readout(Contents contents, CentrifugeRatings r, Batch prediction, Issue issue, bool hasReceiver, Func<Liquid, string> colorFor)
        {
            string label = L.T("centrifuge_avail_label", "当前可分离出的物质：");
            string text = label + MachineReadout.Names(contents.Available.Select(v => NameOf(v.liquid)), label.Length, ReadoutLineLength,
                (i, name) => $"<link=\"{i}\"><color=#{colorFor(contents.Available[i].liquid)}><u>{name}</u></color></link>");
            if (contents.Next.Count > 0)
            {
                text += MachineReadout.Next(r.QualityNeeded(contents.NextSize), L.T("centrifuge_sep_verb", "分离"), contents.Next.Select(NameOf), ReadoutLineLength);
            }
            if (prediction.Valid)
            {
                string name = NameOf(prediction.Component);
                const string yieldKey = "centrifuge_yield", fallback = "此次离心可获得{0}的量：{1}";
                string wrap = L.T(yieldKey, fallback, name, "").Length > ReadoutLineLength ? "\n" : "";
                string component = $"{wrap}<color=#{colorFor(prediction.Component)}>{name}</color>";
                string amount = L.Millilitres(prediction.Amount);
                if (!hasReceiver) amount = L.T("centrifuge_upto", "最多 {0}", amount);
                text += "\n" + L.T(yieldKey, fallback, component, MachineReadout.Value(amount));
            }
            string blocker = Reason(issue, r);
            return blocker == null ? text : text + "\n" + blocker;
        }

        private CentrifugeRatings ReadRatings() => Ratings(
            machine.GetTagReadonly(ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT).GetInt(),
            machine.GetTagReadonly(ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT).GetInt(),
            machine.GetTagReadonly(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT).GetInt());

        private Batch Current(CentrifugeRatings r, Contents contents = null, Liquid requested = null)
        {
            if (!Entry.Enabled) return new Batch(Issue.Disabled);
            if (!GeneralHelper.IsItemEffectivelyOwned(machine)) return new Batch(Issue.MachineNotOwned);
            if (machine.IsTag("BROKEN_MACHINE_TAG")) return new Batch(Issue.Broken);
            return PreviewContents(input.childItem, output.childItem, battery.childItem, r, contents, requested);
        }

        private Liquid OptionAt(int index) => choices != null && index >= 0 && index < choices.Available.Count
            ? choices.Available[index].liquid : null;

        private void SelectComponent(Liquid component)
        {
            if (component == null) return;
            AudioManager.Instance?.Play("interface_click");
            if (component == selected) return;
            selected = component;
            Refresh();
        }

        private string UpdateForecast(CentrifugeRatings r)
        {
            if (input.childItem != previewInput)
            {
                selected = null;
                componentColors = new Dictionary<Liquid, string>();
            }
            previewInput = input.childItem;
            choices = previewInput == null ? null : new Contents(previewInput, r);
            int index = choices?.IndexOf(selected) ?? -1;
            if (index < 0 && selected != null)
            {
                selected = null;
                index = choices?.IndexOf(null) ?? -1;
            }
            shown = Current(r, choices, selected);
            if (choices == null) return "";
            var estimate = shown;
            var receiver = output.childItem;
            if (!shown.Valid && index >= 0)
                estimate = choices.BatchAt(index, r, receiver == null ? int.MaxValue : Math.Max(0, WaterHelper.GetFreeCapacity(receiver)));
            return Readout(choices, r, estimate, shown.Blocker, receiver != null, ColorFor);
        }

        private string ColorFor(Liquid component)
        {
            if (!componentColors.TryGetValue(component, out string color))
            {
                // Space successive hues by the golden angle. Keep the assignment when a batch changes the list order.
                float hue = (0.48f + componentColors.Count * 0.618034f) % 1f;
                color = ColorUtility.ToHtmlStringRGB(Color.HSVToRGB(hue, 0.38f, 0.99f));
                componentColors.Add(component, color);
            }
            return color;
        }

        private void Refresh()
        {
            if (SaveManager.IsDecoding) return;
            MachineMotion.MachineChanged(machine);
            if (!ready || busy || !machine.contentWindow.IsVisible()) return;
            string readout = UpdateForecast(ReadRatings());
            if (forecast.GetText() != readout) forecast.SetText(readout);
            if (shown.Valid) start.Enable(); else start.Disable();
        }

        private void Run()
        {
            if (busy || !shown.Valid) return;
            busy = true;
            try
            {
                var plan = Current(ReadRatings(), requested: selected);
                if (input.childItem != previewInput || !plan.Valid || !plan.Same(shown)) return;
                if (!Transfer(input.childItem,output.childItem,battery.childItem,plan)) return;
                MachineHelper.OnMachineActioned(machine,modules);
                MachineMotion.Play(machine);
                ModHelper.PlaySound2(Entry.Id, "centrifuge");
            }
            finally { busy = false; Refresh(); }
        }

    }

    internal sealed class CentrifugeLinks : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
    {
        private TextMeshProUGUI label;
        private Func<int, Liquid> optionAt;
        private Action<Liquid> select;
        private Liquid pressed;

        internal void Bind(TextMeshProUGUI text, Func<int, Liquid> option, Action<Liquid> onSelect)
        {
            label = text;
            optionAt = option;
            select = onSelect;
            label.raycastTarget = true;
        }

        private Liquid Hit(PointerEventData e)
        {
            var canvas = label?.canvas?.rootCanvas;
            if (canvas == null) return default;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera ?? e.enterEventCamera;
            int hit = TMP_TextUtilities.FindIntersectingLink(label, e.position, camera);
            return hit >= 0 && int.TryParse(label.textInfo.linkInfo[hit].GetLinkID(), out int index) ? optionAt(index) : default;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) pressed = Hit(e);
        }
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            var component = pressed;
            pressed = null;
            if (!e.dragging && component != null && component == Hit(e)) select(component);
        }
        private void OnDisable() { pressed = null; }
    }
}
