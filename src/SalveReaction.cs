using System;

namespace MedicineCraftingbyKuon
{
    internal static class BottleReaction
    {
        private static int Amount(GameItem bottle, string key) =>
            bottle.state.dict.TryGetValue(key, out var value) ? value.GetInt() : 0;

        private static BatchProgress SavedProgress(GameItem bottle, string key) =>
            key != null && bottle.state.dict.TryGetValue(key, out var tag)
                ? new BatchProgress(tag.GetInt(), tag.GetLong(), tag.GetDouble()) : default;

        private static ReactionInput Read(GameItem bottle, ReactionSpec recipe, bool tick)
        {
            int ReadPart(int i) => i < recipe.Reagents.Count ? Amount(bottle, recipe.Reagents[i].Part) : 0;
            int a = ReadPart(0), b = ReadPart(1), c = ReadPart(2), d = ReadPart(3);
            bool unlocked = !tick || recipe.Drug != Drug.Synaprest ||
                (a > 0 && b > 0 && c > 0 && d > 0 && ChemistUpgrades.IsRecipeUnlocked(MedicineCatalog.Black));
            return new ReactionInput(a, b, c, d,
                tick ? Amount(bottle, recipe.ProductPart) : 0,
                tick && recipe.Drug != Drug.Synaprest ? bottle.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble() : 0, unlocked);
        }

        private static void ApplyProgress(GameItem bottle, ReactionSpec recipe, ReactionStep step)
        {
            if (!step.UpdateProgress) return;
            string key = recipe.ProgressTag;
            var next = step.Progress;
            if (!next.Present)
            {
                bottle.state.dict.Remove(key);
                bottle.modifiedState?.dict.Remove(key);
            }
            else if (recipe.Drug == Drug.Phagimycin)
                bottle.ModifyTag(key, t => t.Enable().SetInt(next.Initial), skipValidate: true);
            else
                bottle.ModifyTag(key, t => t.Enable().SetInt(next.Initial).SetLong(next.Remaining).SetDouble(next.Elapsed), skipValidate: true);
        }

        internal static void LiquidChanged(GameItem bottle, Drug drug)
        {
            var recipe = ReactionRules.For(drug);
            if (bottle?.state == null || !bottle.state.dict.ContainsKey(recipe.ProgressTag)) return;
            ApplyProgress(bottle, recipe, ReactionRules.LiquidChanged(recipe, Read(bottle, recipe, false), SavedProgress(bottle, recipe.ProgressTag)));
        }

        internal static bool Tick(GameItem bottle, Drug drug)
        {
            if (!Entry.Enabled || bottle == null || !bottle.IsTag("LIQUID_CONTAINER_TAG")) return false;
            var recipe = ReactionRules.For(drug);
            if (drug == Drug.Synaprest && Amount(bottle, recipe.Reagents[0].Part) <= 0) return false;
            var input = Read(bottle, recipe, true);
            var step = ReactionRules.Step(recipe, Settings.Current.Reactions[drug], input, SavedProgress(bottle, recipe.ProgressTag));
            ApplyProgress(bottle, recipe, step);
            if (step.Units <= 0) return false;
            for (int i = 0; i < recipe.Reagents.Count; i++)
            {
                var reagent = recipe.Reagents[i];
                if (reagent.Consumed == 0) continue;
                int amount = step.ReagentAfter(recipe, input, i);
                bottle.ModifyTag(reagent.Part, t => t.Enable().SetInt(amount), skipValidate: true);
            }
            int product = step.ProductAfter(recipe, input);
            bottle.ModifyTag(recipe.ProductPart, t => t.Enable().SetInt(product));
            return true;
        }
    }

    internal static class SalveReaction
    {
        private static void Postfix(GameItem container, ref int __result)
        {
            if (BottleReaction.Tick(container, Drug.Salve)) __result = Math.Max(1, __result);
        }
    }
}
