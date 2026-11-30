using System;
using System.Collections.Generic;

namespace MedicineCraftingbyKuon
{
    internal static class CentrifugeAdapter
    {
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
        internal static string NameOf(Liquid liquid) => string.IsNullOrWhiteSpace(liquid.displayName) ? liquid.identifier ?? L.T("liq_unknown", "未知成分") : liquid.displayName;
        internal static bool CanSeparate(GameItem item) => !BrandCertification.CanLoad(item) &&
            item.IsTag("LIQUID_CONTAINER_TAG");

        internal sealed class Contents
        {
            internal readonly List<(Liquid liquid, int amount)> Available = new List<(Liquid, int)>();
            internal readonly List<string> Next = new List<string>();
            internal int NextSize = -1;
            internal bool HasLiquid;

            internal Contents(GameItem source, CentrifugeRatings r)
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
                Available.Sort((a, b) => CentrifugeRatings.CompareComponents(
                    a.liquid.particleSize, a.amount, a.liquid.identifier, b.liquid.particleSize, b.amount, b.liquid.identifier));
            }

            internal Batch BatchAt(int index, CentrifugeRatings r, int space)
            {
                var part = Available[index];
                return new Batch(part.liquid, r.SeparationUL(part.amount, space), r.Cost);
            }

            internal int IndexOf(Liquid component) => component == null
                ? (Available.Count == 0 ? -1 : 0) : Available.FindIndex(part => part.liquid == component);

        }

        internal static Batch Preview(GameItem source, GameItem target, GameItem cell, CentrifugeRatings r)
            => PreviewContents(source, target, cell, r, null);

        internal static Batch PreviewContents(GameItem source, GameItem target, GameItem cell, CentrifugeRatings r, Contents contents, Liquid requested = null)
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
}
