using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal static class ChemistryRegistry
    {
        private static readonly List<ChemFinisherRecipe> ownedRecipes = new List<ChemFinisherRecipe>();

        private static Liquid nativeSynaprest;
        private static string previousSynaprestName, appliedSynaprestName;
        private static string syncedLocale;
        private static readonly List<Liquid> ownedLiquids = new List<Liquid>();
        private static List<ChemFinisherRecipe> syncedRecipes;

        internal static bool CanProjectGrades => syncedRecipes != null && !StorePatches.WaitingForLocale;

        // A starting dose may precede the asynchronous asset notification. Only its
        // numeric component is needed here. No recipe or translated label is requested.
        internal static void PrepareDoseIngredient(RecipeSpec recipe)
        {
            if (Liquid.LiquidDict.ContainsKey(recipe.Ingredient)) return;
            EnsureLiquid(recipe.Ingredient);
        }

        internal static void EnsureChemistrySynced()
        {
            var registry = ChemFinisherRecipe.chemFinisherRecipes;
            string locale = L.LocaleCode;
            bool refreshNames = syncedLocale != locale || syncedRecipes != registry;
            ownedRecipes.RemoveAll(row => !registry.Contains(row));
            foreach (var spec in RecipeSpec.All)
            {
                var liquid = EnsureLiquid(spec.Ingredient);
                if (spec.Ingredient == Liquids.Synaprest)
                {
                    if (!ReferenceEquals(nativeSynaprest, liquid))
                    {
                        nativeSynaprest = liquid;
                        previousSynaprestName = liquid.displayName;
                    }
                    liquid.displayName = appliedSynaprestName = spec.IngredientName;
                }
                else liquid.displayName = spec.IngredientName;

                if (registry.Any(row => row.identifier == spec.Id)) continue;
                var recipe = new ChemFinisherRecipe { identifier = spec.Id, requiredVolume = spec.Volume,
                    isRequireDry = true, activeIngredientId = spec.Ingredient };
                registry.Add(recipe);
                ownedRecipes.Add(recipe);
                refreshNames = true;
            }
            if (refreshNames) RefreshFinisherNames();
            syncedRecipes = registry;
            syncedLocale = locale;
        }

        private static void RefreshFinisherNames()
        {
            var ui = ChemFinisherUIManager.Instance;
            var openRows = ui != null && ui.UIPanel != null && ui.UIPanel.activeSelf && ui.LayoutGroup != null
                ? ui.LayoutGroup.GetComponentsInChildren<ChemFinishElement>(true) : null;
            // Vanilla caches these names at first use. Both the picker and the selected target read this field.
            // InitRecipes builds a fresh localized list without changing the registered recipes.
            foreach (var native in ChemFinisherRecipe.InitRecipes())
                SetName(ChemFinisherRecipe.GetRecipeById(native.identifier), native.displayName);

            foreach (var recipe in ownedRecipes)
            {
                var spec = RecipeSpec.Find(recipe.identifier);
                if (spec != null) SetName(recipe, spec.DisplayName);
            }

            void SetName(ChemFinisherRecipe recipe, string name)
            {
                if (recipe == null) return;
                recipe.displayName = name;
                if (openRows == null) return;
                foreach (var row in openRows)
                    if (row.identifier == recipe.identifier && row.displayTMP != null) row.displayTMP.text = name;
            }
        }

        internal static void Cleanup()
        {
            foreach (var recipe in ownedRecipes) ChemFinisherRecipe.chemFinisherRecipes.Remove(recipe);
            ownedRecipes.Clear();
            if (nativeSynaprest != null && nativeSynaprest.displayName == appliedSynaprestName)
                nativeSynaprest.displayName = previousSynaprestName;
            nativeSynaprest = null;
            previousSynaprestName = appliedSynaprestName = null;
            foreach (var liquid in ownedLiquids)
            {
                Liquid.Liquids.Remove(liquid);
                if (Liquid.LiquidDict.TryGetValue(liquid.identifier, out var current) && ReferenceEquals(current, liquid))
                    Liquid.LiquidDict.Remove(liquid.identifier);
            }
            ownedLiquids.Clear();
            syncedRecipes = null;
            syncedLocale = null;
        }

        private static Liquid EnsureLiquid(string id)
        {
            // The save stores microlitres by currentPart. Keep the same key in both native registries.
            Liquid liquid = Liquid.Liquids.FirstOrDefault(part => part.identifier == id);
            if (liquid == null) Liquid.LiquidDict.TryGetValue(id, out liquid);
            if (liquid == null)
            {
                liquid = new Liquid
                {
                    identifier = id,
                    displayName = id,
                    part = "PART_" + id.ToUpperInvariant(),
                    currentPart = Liquids.CurrentPart(id),
                    particleSize = 5,
                    baseMaxPurityFromMachine = 12,
                    basePurifierRemoveAmount = 4000,
                    filterMinimumPurity = 0.0,
                    filterDurabilityUsage = 2,
                    filterVolumeRemoved = 1000,
                    color = id == Liquids.Oxymo ? "9f526d" : "a1ac8b"
                };
                ownedLiquids.Add(liquid);
            }
            Liquid.LiquidDict[id] = liquid;
            if (!Liquid.Liquids.Contains(liquid)) Liquid.Liquids.Add(liquid);
            return liquid;
        }
    }
}
