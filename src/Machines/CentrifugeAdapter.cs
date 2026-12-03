using System.Collections.Generic;

namespace MedicineCraftingbyKuon
{
    internal static class CentrifugeAdapter
    {
        internal enum Issue
        {
            None, Disabled, MachineNotOwned, Broken, NoInput, NoReceiver, InvalidContainers,
            NoBattery, NotOwned, Full, NoCapacity, SmallParticles, Empty, Power, Unavailable
        }

        internal readonly struct Batch
        {
            internal readonly Liquid Component;
            internal readonly int Amount, Cost;
            internal readonly Issue Blocker;
            internal bool Valid => Component != null;
            internal Batch(Issue reason) { Component = null; Amount = Cost = 0; Blocker = reason; }
            internal Batch(Liquid component, int amount, int cost)
            {
                Component = component; Amount = amount; Cost = cost;
                Blocker = Issue.None;
            }
            internal bool Same(Batch b) => Component == b.Component && Amount == b.Amount && Cost == b.Cost;
        }
        internal static bool CanSeparate(GameItem item) => !BrandCertification.CanLoad(item) &&
            item.IsTag("LIQUID_CONTAINER_TAG");

        internal sealed class Contents
        {
            internal readonly List<(Liquid liquid, int amount)> Available = new List<(Liquid, int)>();
            internal readonly List<Liquid> Next = new List<Liquid>();
            internal int NextSize = -1;
            internal bool HasLiquid;

            internal Contents(GameItem source, CentrifugeRatings r)
            {
                if (!ChemistryRegistry.IngredientsReady || source == null || !CanSeparate(source)) return;
                ReadLiquids(source, r);
            }

            private void ReadLiquids(GameItem source, CentrifugeRatings r)
            {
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
                        Next.Add(liquid);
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
            if (!ChemistryRegistry.IngredientsReady || source == null) return new Batch(Issue.NoInput);
            if (target == null) return new Batch(Issue.NoReceiver);
            if (source == target || !CanSeparate(source) || !target.IsTag("LIQUID_CONTAINER_TAG") ||
                source.unitCount != 1 || target.unitCount != 1) return new Batch(Issue.InvalidContainers);
            if (cell == null) return new Batch(Issue.NoBattery);
            if (!GeneralHelper.IsItemEffectivelyOwned(source) || !GeneralHelper.IsItemEffectivelyOwned(target) || !GeneralHelper.IsItemEffectivelyOwned(cell))
                return new Batch(Issue.NotOwned);
            int space = WaterHelper.GetFreeCapacity(target);
            if (space <= 0) return new Batch(Issue.Full);
            if (r.Limit == 0) return new Batch(Issue.NoCapacity);
            contents ??= new Contents(source, r);
            if (contents.Available.Count == 0) return new Batch(contents.HasLiquid ? Issue.SmallParticles : Issue.Empty);
            if (!PowerHelper.CanDrawPowerSource(cell, r.Cost)) return new Batch(Issue.Power);
            int index = contents.IndexOf(requested);
            return index < 0 ? new Batch(Issue.Unavailable) : contents.BatchAt(index, r, space);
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
