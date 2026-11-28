using System;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    // Store progress on the bottle so pausing heat or saving does not restart a batch.
    internal static class ProportionalBatch
    {
        internal static int Amount(GameItem bottle, string part) =>
            bottle.state.dict.TryGetValue(part, out var value) ? value.GetInt() : 0;

        private static void Clear(GameItem bottle, string tag)
        {
            bottle.state.dict.Remove(tag);
            bottle.modifiedState?.dict.Remove(tag);
        }

        internal static void CheckRemaining(GameItem bottle, string tag, int available)
        {
            if (bottle.state.dict.TryGetValue(tag, out var progress) && progress.GetLong() != available)
                Clear(bottle, tag);
        }

        internal static int Step(GameItem bottle, string tag, int available, int percentPerTick, int capacity)
        {
            if (available <= 0)
            {
                Clear(bottle, tag);
                return 0;
            }
            int initial = available;
            int elapsedPercent = 0;
            if (bottle.state.dict.TryGetValue(tag, out var progress) && progress.GetLong() == available &&
                progress.GetInt() >= available && progress.GetDouble() >= 0 && progress.GetDouble() < 100)
            {
                initial = progress.GetInt();
                elapsedPercent = (int)progress.GetDouble();
            }

            int nextPercent = Math.Min(100, elapsedPercent + percentPerTick);
            int remaining = initial - (int)((long)initial * nextPercent / 100);
            int reacted = available - remaining;
            if (reacted < 0 || reacted > capacity) return 0;
            if (remaining == 0)
                Clear(bottle, tag);
            else
                bottle.ModifyTag(tag, t => t.Enable().SetInt(initial).SetLong(remaining).SetDouble(nextPercent), skipValidate: true);
            return reacted;
        }
    }

    // This native stage runs once per temperature-reaction tick. Its result also refreshes liquid readouts.
    [HarmonyPatch(typeof(ChemicalHelper), nameof(ChemicalHelper.HandleProteinPrecipitation))]
    internal static class SalveReaction
    {
        private const string ProgressTag = "PE_SALVE_BATCH_V1";
        private const string Antibiotic = "CURRENT_PART_PE_ANTIBIOTIC";
        private const string PlantMatter = "CURRENT_PART_PLANT_MATTER";
        private const string Product = "CURRENT_PART_PE_SALVE";
        internal const int PlantParts = 2;

        internal static void LiquidChanged(GameItem bottle)
        {
            if (bottle?.state == null || !bottle.state.dict.ContainsKey(ProgressTag)) return;
            int available = Math.Min(ProportionalBatch.Amount(bottle, Antibiotic), ProportionalBatch.Amount(bottle, PlantMatter) / PlantParts);
            ProportionalBatch.CheckRemaining(bottle, ProgressTag, available);
        }

        private static void Postfix(GameItem container, ref int __result)
        {
            if (!Entry.Enabled || container == null || !container.IsTag("LIQUID_CONTAINER_TAG")) return;
            int antibiotic = ProportionalBatch.Amount(container, Antibiotic);
            int plant = ProportionalBatch.Amount(container, PlantMatter);
            int available = Math.Min(antibiotic, plant / PlantParts);
            if (available <= 0)
            {
                LiquidChanged(container);
                return;
            }

            var recipe = Catalog.Find("salve");
            double temperature = container.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble();
            if (!(temperature >= recipe.MinTemperature && temperature <= recipe.MaxTemperature)) return;
            int product = ProportionalBatch.Amount(container, Product);
            const int yieldPerUnit = 1 + PlantParts;
            int room = (int)(((long)int.MaxValue - product) / yieldPerUnit);
            int reacted = ProportionalBatch.Step(container, ProgressTag, available, recipe.ReactionPercentPerSecond, room);
            if (reacted == 0) return;

            container.ModifyTag(Antibiotic, t => t.Enable().SetInt(antibiotic - reacted), skipValidate: true);
            container.ModifyTag(PlantMatter, t => t.Enable().SetInt(plant - PlantParts * reacted), skipValidate: true);
            container.ModifyTag(Product, t => t.Enable().SetInt(product + yieldPerUnit * reacted));
            __result = Math.Max(1, __result);
        }
    }
}

