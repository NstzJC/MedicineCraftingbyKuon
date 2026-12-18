using System;
using System.Collections.Generic;
using static MedicineCraftingbyKuon.ReactionYield;

namespace MedicineCraftingbyKuon
{
    internal static class ReactionYieldSettings
    {
        internal const string Section = "Reaction yield / 反应产率";
        internal const string Key = "reaction_yield";
        internal sealed class Ingredient
        {
            internal readonly ConfigEntry<int> Rate;
            internal readonly ConfigEntry<bool> Follow;

            internal Ingredient(ModConfig config, string id, Func<string> name)
            {
                string key = Key + "_" + id;
                Rate = config.Define(key, Normal, Section, () => name() + " (%)", min: Minimum, max: Maximum);
                Follow = config.Define(key + "_follow", true, Section, () => L.T("yield_follow", "跟随"));
            }
        }

        private static ConfigEntry<int> total;
        private static readonly Dictionary<string, Ingredient> ingredients = new Dictionary<string, Ingredient>();
        internal static IEnumerable<Ingredient> Rows => ingredients.Values;

        internal static void Configure()
        {
            var config = ModHelper.GetConfig(Entry.Id);
            total = config.Define(Key, Normal, Section, () => L.T("yield_label", "总产率（%）"), min: Minimum, max: Maximum,
                tooltip: () => L.T("yield_tip", "拖动或输入 10～300，默认 100%。原料消耗和反应时间不变，装不下的产物会损失。单独调整会取消跟随，勾选后恢复总产率。"));
            ingredients.Clear();
            foreach (var recipe in RecipeSpec.All)
                ingredients.Add(recipe.Ingredient, new Ingredient(config, recipe.Ingredient, () => recipe.IngredientName));
            ingredients.Add(Liquids.ActiveGel, new Ingredient(config, Liquids.ActiveGel, () => L.T("liq_active_gel", "活性凝胶")));
        }

        internal static int Percent(string id) =>
            ingredients.TryGetValue(id, out var entry) && !entry.Follow.Value ? entry.Rate.Value : total?.Value ?? Normal;

        internal static void Applied(string modId)
        {
            if (modId == Entry.Id) PharmaGuide.RefreshOpen();
        }
    }
}
