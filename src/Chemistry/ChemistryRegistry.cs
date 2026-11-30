using System.Collections.Generic;
using System.Linq;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace MedicineCraftingbyKuon
{
    internal static class ChemistryRegistry
    {
        private static readonly List<ChemFinisherRecipe> ownedRecipes = new List<ChemFinisherRecipe>();
        private static readonly Dictionary<string, HashSet<string>> nativeNames = new Dictionary<string, HashSet<string>>();
        private static readonly HashSet<string> inspectedTranslations = new HashSet<string>(System.StringComparer.Ordinal);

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

        internal static void PrepareDoseIngredients()
        {
            // A saved mixture can contain more than one mod ingredient. Register all
            // numeric part keys before vanilla adds volumes to reconstruct its purity.
            foreach (var spec in RecipeSpec.All) PrepareDoseIngredient(spec);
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

                if (StorePatches.MarkingFailed && spec.Item.Company != null) continue;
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

        internal static void RemoveUnmarkedPatentRecipes()
        {
            foreach (var recipe in ownedRecipes.ToArray())
            {
                if (RecipeSpec.Find(recipe.identifier)?.Item.Company == null) continue;
                syncedRecipes?.Remove(recipe);
                ownedRecipes.Remove(recipe);
            }
        }

        private static HashSet<string> KnownNames(string id)
        {
            if (!nativeNames.TryGetValue(id, out var names))
                nativeNames.Add(id, names = new HashSet<string>(System.StringComparer.Ordinal));
            return names;
        }

        internal static void RememberNativeNames()
        {
            foreach (var native in ChemFinisherRecipe.InitRecipes())
                KnownNames(native.identifier).Add(native.displayName);
        }

        private static bool IsKnownNativeName(string id, string current, HashSet<string> names)
        {
            if (string.IsNullOrEmpty(current) || names.Contains(current)) return true;
            if (!inspectedTranslations.Add(id)) return false;
            try
            {
                var locales = LocalizationSettings.AvailableLocales?.Locales;
                var db = LocalizationSettings.StringDatabase;
                if (locales == null || db == null) return false;
                string key = "item_" + id + "_name";
                foreach (var locale in locales)
                {
                    if (locale == null) continue;
                    string translated = db.GetLocalizedString((TableReference)"Item", (TableEntryReference)key, locale);
                    if (!string.IsNullOrEmpty(translated)) names.Add(translated);
                }
            }
            catch { }
            return names.Contains(current);
        }

        private static void RefreshFinisherNames()
        {
            var ui = ChemFinisherUIManager.Instance;
            var openRows = ui != null && ui.UIPanel != null && ui.UIPanel.activeSelf && ui.LayoutGroup != null
                ? ui.LayoutGroup.GetComponentsInChildren<ChemFinishElement>(true) : null;
            // Vanilla caches these names at first use. Both the picker and the selected target read this field.
            // InitRecipes builds a fresh localized list without changing the registered recipes.
            foreach (var native in ChemFinisherRecipe.InitRecipes())
            {
                var row = ChemFinisherRecipe.GetRecipeById(native.identifier);
                var names = KnownNames(native.identifier);
                names.Add(native.displayName);
                if (row != null && IsKnownNativeName(native.identifier, row.displayName, names))
                    SetName(row, native.displayName);
            }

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
            nativeNames.Clear();
            inspectedTranslations.Clear();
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
                    color = id switch {
                        Liquids.Oxymo => "9f526d", Liquids.Salve => "c69052",
                        Liquids.Immunivax => "9b7bc1", _ => "a1ac8b"
                    }
                };
                ownedLiquids.Add(liquid);
            }
            Liquid.LiquidDict[id] = liquid;
            if (!Liquid.Liquids.Contains(liquid)) Liquid.Liquids.Add(liquid);
            return liquid;
        }
    }
}
