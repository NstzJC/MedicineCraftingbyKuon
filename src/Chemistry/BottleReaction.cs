namespace MedicineCraftingbyKuon
{
    internal static class BottleReaction
    {
        private static int Amount(GameItem bottle, string key) =>
            bottle.state.dict.TryGetValue(key, out var value) ? value.GetInt() : 0;

        internal static BatchProgress SavedProgress(GameItem bottle, string key) =>
            key != null && bottle.state.dict.TryGetValue(key, out var tag)
                ? new BatchProgress(tag.GetInt(), tag.GetLong(), tag.GetDouble()) : default;

        private static ReactionInput Read(GameItem bottle, ReactionSpec recipe, bool tick)
        {
            int ReadPart(int i) => i < recipe.Reagents.Count ? Amount(bottle, recipe.Reagents[i].Part) : 0;
            int a = ReadPart(0), b = ReadPart(1), c = ReadPart(2), d = ReadPart(3);
            return new ReactionInput(a, b, c, d,
                tick ? Amount(bottle, recipe.ProductPart) : 0,
                tick && recipe.Drug != Drug.Synaprest ? bottle.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble() : 0);
        }

        internal static void ApplyProgress(GameItem bottle, string key, ReactionStep step)
        {
            if (!step.UpdateProgress) return;
            var next = step.Progress;
            if (!next.Present)
            {
                bottle.state.dict.Remove(key);
                bottle.modifiedState?.dict.Remove(key);
            }
            else if (key == ReactionRules.For(Drug.Phagimycin).ProgressTag)
                bottle.ModifyTag(key, t => t.Enable().SetInt(next.Initial), skipValidate: true);
            else
                bottle.ModifyTag(key, t => t.Enable().SetInt(next.Initial).SetLong(next.Remaining).SetDouble(next.Elapsed), skipValidate: true);
        }

        internal static void LiquidChanged(GameItem bottle, ReactionSpec recipe)
        {
            if (!bottle.state.dict.ContainsKey(recipe.ProgressTag)) return;
            var step = ReactionRules.LiquidChanged(recipe, Read(bottle, recipe, false), SavedProgress(bottle, recipe.ProgressTag));
            if (step.UpdateProgress && ChemistryRegistry.CanRunReaction(recipe)) ApplyProgress(bottle, recipe.ProgressTag, step);
        }

        // Calculate before mutating the bottle. Only discard excess NEW product,
        // after accounting for consumed reagents and unchanged by-products.
        internal static int ProductAfter(GameItem bottle, int current, long released, long produced)
        {
            if (produced > released)
                produced = System.Math.Min(produced, released + System.Math.Max(0, WaterHelper.GetFreeCapacity(bottle)));
            return (int)System.Math.Min(int.MaxValue, current + produced);
        }

        internal static bool Tick(GameItem bottle, Drug drug)
        {
            if (!Entry.Enabled || bottle == null || !bottle.IsTag("LIQUID_CONTAINER_TAG")) return false;
            var recipe = ReactionRules.For(drug);
            if (drug == Drug.Synaprest && Amount(bottle, recipe.Reagents[0].Part) <= 0) return false;
            var input = Read(bottle, recipe, true);
            var step = ReactionRules.Step(recipe, Settings.Current.Reactions[drug], input, SavedProgress(bottle, recipe.ProgressTag));
            if ((!step.UpdateProgress && step.Units <= 0) || !ChemistryRegistry.CanRunReaction(recipe)) return false;
            if (step.Units <= 0)
            {
                ApplyProgress(bottle, recipe.ProgressTag, step);
                return false;
            }
            int percent = ReactionYieldSettings.Percent(MedicineCatalog.For(drug).Ingredient);
            long output = percent == ReactionYield.Normal ? (long)step.Units * recipe.Yield
                : ReactionYield.Produced(ReactionRules.Available(recipe, input), step.Units, recipe.Yield, percent);
            int product = ProductAfter(bottle, input.Product, (long)step.Units * recipe.ConsumedPerUnit, output);
            ApplyProgress(bottle, recipe.ProgressTag, step);
            for (int i = 0; i < recipe.Reagents.Count; i++)
            {
                var reagent = recipe.Reagents[i];
                if (reagent.Consumed == 0) continue;
                int amount = step.ReagentAfter(recipe, input, i);
                bottle.ModifyTag(reagent.Part, t => t.Enable().SetInt(amount), skipValidate: true);
            }
            bottle.ModifyTag(recipe.ProductPart, t => t.Enable().SetInt(product));
            return true;
        }
    }
}
