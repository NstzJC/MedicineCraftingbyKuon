using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MedicineCraftingbyKuon
{
    internal sealed class Centrifuge
    {
        internal const string Id = "PE_centrifuge";
        internal const string ArtKey = "pe_centrifuge";
        internal const int Price = 400;
        private readonly GameSlotInventory battery = new GameSlotInventory();
        private readonly GameSlotInventory input = new GameSlotInventory();
        private readonly GameSlotInventory output = new GameSlotInventory();
        private readonly GameGridInventory modules = new GameGridInventory(MachineHelper.DEFAULT_MODULE_BAY_CONFIG, MachineHelper.DEFAULT_MODULE_BAY_WIDTH);
        private readonly MachineryButton start = new MachineryButton(L.T("centrifuge_btn_start", "启动"), width: 54).SetFillWidth(false);
        private static int ReadoutLineLength => L.IsChinese ? 21 : 34;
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
            var window = MachineHelper.CreateMachineryWindow(true,
                MachineHelper.PowerPanel(battery), MachineHelper.Panel(L.T("panel_modules", "通用模组"), modules, "module"),
                MachineHelper.Panel(L.T("panel_input", "输入瓶"), input, "input"), MachineHelper.Panel(L.T("panel_output", "接收瓶"), output, "output"),
                MachineHelper.Panel(L.T("panel_centrifuge", "离心"), MachineryStack.Vertical(forecast, start), "control").SetMinWidth(120));
            window.SetTitle(L.T("centrifuge_name", "离心机"));
            machine = ItemDirectory.CreateEmptyItem(Id).SetContentWindow(window);
            machine.useSpriteFromMod = true;
            machine.SetSprite(Entry.Id, ArtKey);
            machine.SetShape(new GridShapeBuilder().SetDataFill(4, 3));
            machine.name = L.T("centrifuge_name", "离心机");
            machine.shortDescription = L.T("centrifuge_desc", "点击带下划线的成分名，查看该成分的预计分离量。点击「启动」分离一次。默认选取粒径最大的成分，同粒径先取含量最多的。");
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
            machine.onLoaded += _ => {
                machine.name = L.T("centrifuge_name", "离心机");
                machine.shortDescription = L.T("centrifuge_desc", "点击带下划线的成分名，查看该成分的预计分离量。点击「启动」分离一次。默认选取粒径最大的成分，同粒径先取含量最多的。");
                ModuleEffectHelper.ComputeAllModuleTempStat(modules.childItems);
                ModuleHelper.ComputeModuleEffect(modules.childItems, machine);
                ModuleHelper.ApplyBasicModuleEffect(modules, null, machine);
                Refresh();
            };
            window.openCallback += Refresh;
            machine.onOneSecondItemFunc += (_, __, ___) => Refresh();
            ModHelper.SetSource(machine, Entry.Id, Entry.DisplayName);
            MachineMotion.Track(machine);
            ready = true;
            Refresh();
        }

        internal readonly struct Ratings
        {
            internal readonly int Limit, Threshold, Cost, Quality;
            internal Ratings(int performance, int quality, int efficiency)
            {
                Quality = quality;
                Limit = (int)Math.Min(int.MaxValue, Math.Max(0L, 20000L + 200L * performance));
                Threshold = (int)Math.Max(0L, 200L - quality / 2);
                Cost = (int)Math.Max(1L, 12L - 12L * efficiency / 100);
            }
        }

        internal readonly struct Batch
        {
            internal readonly Liquid Component;
            internal readonly int Amount, Cost;
            internal readonly string Blocker;
            internal bool Valid => Component != null;
            internal Batch(string reason) { Component = null; Amount = Cost = 0; Blocker = reason; }
            internal Batch(Liquid component, int amount, int cost)
            {
                Component = component; Amount = amount; Cost = cost;
                Blocker = null;
            }
            internal bool Same(Batch b) => Component == b.Component && Amount == b.Amount && Cost == b.Cost;
        }
        private static string Ml(int ul) => (ul / 1000m).ToString("0.###", CultureInfo.InvariantCulture);
        internal static string ModuleEffect(string tag, int bonus)
        {
            var basis = new Ratings(0, 0, 0);
            switch (tag)
            {
                case ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT: return L.T("centrifuge_mod_perf", "单次上限 {0} mL", MachineReadout.Change(basis.Limit / 1000m, new Ratings(bonus, 0, 0).Limit / 1000m));
                case ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT: return L.T("centrifuge_mod_eff", "每次耗电 {0} kJ", MachineReadout.Change(basis.Cost, new Ratings(0, 0, bonus).Cost));
                case ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT: return L.T("centrifuge_mod_qual", "最低粒径 {0}", MachineReadout.Change(basis.Threshold, new Ratings(0, bonus, 0).Threshold));
                default: return null;
            }
        }
        private static string NameOf(Liquid liquid) => string.IsNullOrWhiteSpace(liquid.displayName) ? liquid.identifier ?? L.T("liq_unknown", "未知成分") : liquid.displayName;
        private static bool CanSeparate(GameItem item) => !BrandCertification.CanLoad(item) &&
            item.IsTag("LIQUID_CONTAINER_TAG");

        private sealed class Contents
        {
            internal readonly List<(Liquid liquid, int amount)> Available = new List<(Liquid, int)>();
            internal readonly List<string> Next = new List<string>();
            internal int NextSize = -1;
            internal bool HasLiquid;

            internal Contents(GameItem source, Ratings r)
            {
                if (source == null || !CanSeparate(source)) return;
                foreach (var liquid in Liquid.Liquids)
                {
                    if (!source.state.dict.TryGetValue(liquid.currentPart, out var part) || part.GetInt() <= 0) continue;
                    HasLiquid = true;
                    if (liquid.particleSize >= r.Threshold)
                        Available.Add((liquid, part.GetInt()));
                    else if (liquid.particleSize >= 0 && liquid.particleSize >= NextSize)
                    {
                        if (liquid.particleSize > NextSize) Next.Clear();
                        NextSize = liquid.particleSize;
                        Next.Add(NameOf(liquid));
                    }
                }
                Available.Sort((a, b) => {
                    int c = b.liquid.particleSize.CompareTo(a.liquid.particleSize);
                    if (c == 0) c = b.amount.CompareTo(a.amount);
                    return c != 0 ? c : string.CompareOrdinal(a.liquid.identifier, b.liquid.identifier);
                });
            }

            internal Batch BatchAt(int index, Ratings r, int space)
            {
                var part = Available[index];
                return new Batch(part.liquid, Math.Min(space, Math.Min(part.amount, r.Limit)), r.Cost);
            }

            internal int IndexOf(Liquid component) => component == null
                ? (Available.Count == 0 ? -1 : 0) : Available.FindIndex(part => part.liquid == component);

            internal string Readout(Ratings r, Batch prediction, string blocker, bool hasReceiver, Func<Liquid, string> colorFor)
            {
                string label = L.T("centrifuge_avail_label", "当前可分离出的物质：");
                string text = label + MachineReadout.Names(Available.Select(v => NameOf(v.liquid)), label.Length, ReadoutLineLength,
                    (i, name) => $"<link=\"{i}\"><color=#{colorFor(Available[i].liquid)}><u>{name}</u></color></link>");
                if (Next.Count > 0)
                {
                    // C# integer division truncates negative quality toward zero in Ratings.Threshold.
                    long gate = 2L * (200 - (long)NextSize);
                    if (gate <= 0) gate--;
                    text += MachineReadout.Next(gate - r.Quality, L.T("centrifuge_sep_verb", "分离"), Next, ReadoutLineLength);
                }
                if (prediction.Valid)
                {
                    string prefix = L.T("centrifuge_yield_prefix", "此次离心可获得");
                    string suffix = L.T("centrifuge_yield_suffix", "的量：");
                    string name = NameOf(prediction.Component);
                    string wrap = prefix.Length + name.Length + suffix.Length > ReadoutLineLength ? "\n" : "";
                    text += $"\n{prefix}{wrap}<color=#{colorFor(prediction.Component)}>{name}</color>{suffix}" +
                        MachineReadout.Value((hasReceiver ? "" : L.T("centrifuge_upto", "最多 ")) + Ml(prediction.Amount) + " mL");
                }
                return blocker == null ? text : text + "\n" + blocker;
            }
        }

        internal static Batch Preview(GameItem source, GameItem target, GameItem cell, Ratings r)
            => PreviewContents(source, target, cell, r, null);

        private static Batch PreviewContents(GameItem source, GameItem target, GameItem cell, Ratings r, Contents contents, Liquid requested = null)
        {
            if (source == null) return new Batch(L.T("centrifuge_err_no_in", "请放入输入瓶"));
            if (target == null) return new Batch(L.T("centrifuge_err_no_out", "请放入接收瓶"));
            if (source == target || !CanSeparate(source) || !target.IsTag("LIQUID_CONTAINER_TAG") ||
                source.unitCount != 1 || target.unitCount != 1) return new Batch(L.T("centrifuge_err_containers", "两边各放一只独立的液体容器"));
            if (cell == null) return new Batch(L.T("centrifuge_err_no_bat", "请装入电池"));
            if (!GeneralHelper.IsItemEffectivelyOwned(source) || !GeneralHelper.IsItemEffectivelyOwned(target) || !GeneralHelper.IsItemEffectivelyOwned(cell))
                return new Batch(L.T("centrifuge_err_not_owned", "请使用自己的瓶子和电池"));
            int space = WaterHelper.GetFreeCapacity(target);
            if (space <= 0) return new Batch(L.T("centrifuge_err_out_full", "接收瓶已满"));
            if (r.Limit == 0) return new Batch(L.T("centrifuge_err_low_perf", "性能过低，调整模组后可启动"));
            contents ??= new Contents(source, r);
            if (contents.Available.Count == 0) return new Batch(contents.HasLiquid ? L.T("centrifuge_err_small_particle", "剩余成分粒径小于 {0}", r.Threshold) : L.T("centrifuge_err_empty", "输入瓶是空的"));
            if (!PowerHelper.CanDrawPowerSource(cell, r.Cost)) return new Batch(L.T("centrifuge_err_power", "电量不足，需要 {0} kJ", r.Cost));
            int index = contents.IndexOf(requested);
            return index < 0 ? new Batch(L.T("centrifuge_err_unavail", "该成分已不可分离")) : contents.BatchAt(index, r, space);
        }
        private Ratings ReadRatings() => new Ratings(
            machine.GetTagReadonly(ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT).GetInt(),
            machine.GetTagReadonly(ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT).GetInt(),
            machine.GetTagReadonly(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT).GetInt());

        private Batch Current(Ratings r, Contents contents = null, Liquid requested = null)
        {
            if (!Entry.Enabled) return new Batch(L.T("centrifuge_err_disabled", "模组已停用"));
            if (!GeneralHelper.IsItemEffectivelyOwned(machine)) return new Batch(L.T("centrifuge_err_buy", "购买后可使用"));
            if (machine.IsTag("BROKEN_MACHINE_TAG")) return new Batch(L.T("centrifuge_err_broken", "需要先修理机器"));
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

        private string UpdateForecast(Ratings r)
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
            return choices.Readout(r, estimate, shown.Blocker, receiver != null, ColorFor);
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

        internal static bool Transfer(GameItem source, GameItem target, GameItem cell, Batch plan)
        {
            if (!plan.Valid || plan.Amount <= 0 || source == target) return false;
            string key = plan.Component.currentPart;
            if (!CanSeparate(source) || !target.IsTag("LIQUID_CONTAINER_TAG")) return false;
            int from = source.GetTagReadonly(key).GetInt();
            int into = target.GetTagReadonly(key).GetInt();
            if (from < plan.Amount || into < 0 || int.MaxValue - into < plan.Amount || WaterHelper.GetFreeCapacity(target) < plan.Amount ||
                !PowerHelper.CanDrawPowerSource(cell, plan.Cost)) return false;
            var oldTemp = target.state.dict.TryGetValue("CONTAINER_TEMP_TAG", out var temp) ? temp.Clone() : null;
            var oldSourcePart = source.state.dict[key].Clone();
            var oldTargetPart = target.state.dict.TryGetValue(key, out var part) ? part.Clone() : null;
            var oldCharge = cell.state.dict.TryGetValue("power_source_item_energy", out var charge) ? charge.Clone() : null;
            bool exposed = !target.IsTag("WINE_CONTAINER_TAG") && (WaterFeatureHelper.GetWaterFeature(target)?.IsExposed() ?? false);
            bool charged = false;
            try
            {
                ChemicalHelper.HandleReceiveLiquidTemp(target, plan.Amount, source);
                target.ModifyTag(key, t => t.Enable().SetInt(into + plan.Amount), skipValidate: true);
                source.ModifyTag(key, t => t.Enable().SetInt(from - plan.Amount), skipValidate: true);
                charged = PowerHelper.DrawPowerSource(cell, plan.Cost);
            }
            finally
            {
                if (!charged)
                {
                    if (oldCharge != null) cell.state.dict["power_source_item_energy"] = oldCharge;
                    source.state.dict[key] = oldSourcePart;
                    if (oldTargetPart == null) target.state.dict.Remove(key); else target.state.dict[key] = oldTargetPart;
                    if (oldTemp == null) target.state.dict.Remove("CONTAINER_TEMP_TAG"); else target.state.dict["CONTAINER_TEMP_TAG"] = oldTemp;
                    target.ValidateShapeState();
                    source.ValidateShapeState();
                    if (oldCharge != null) cell.ValidateShapeState();
                }
            }
            if (!charged) return false;
            source.ValidateShapeState();
            target.ValidateShapeState();
            ChemicalHelper.HandleEmptyContainerTemp(source);
            if (WaterHelper.IsEmpty(source)) source.ValidateShapeState();
            WaterFeatureHelper.OnLiquidContainerPourOutOf(source);
            WaterHelper.UpdateContainerGoodType(source);
            if (source.IsTag("WINE_CONTAINER_TAG")) WaterHelper.ResetLastScanResult(source);
            if (!target.IsTag("WINE_CONTAINER_TAG"))
            {
                WaterFeatureHelper.UpdateWaterFeature(target, exposed);
                WaterFeatureHelper.OnLiquidChanged(target, exposed);
            }
            else
            {
                WaterHelper.UpdateContainerGoodType(target);
                WaterHelper.ResetLastScanResult(target);
            }
            return true;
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
            var canvas = label.canvas.rootCanvas;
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
