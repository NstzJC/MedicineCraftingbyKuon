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
        private static readonly Dictionary<string, string> conflicts = new Dictionary<string, string>();
        private static readonly Dictionary<string, (string current, string part, string diagnostic)> liquidKeys =
            new Dictionary<string, (string, string, string)>();
        private static readonly Dictionary<Liquid, string> appliedLiquidNames = new Dictionary<Liquid, string>();
        private static readonly Dictionary<ChemFinisherRecipe, string> appliedRecipeNames = new Dictionary<ChemFinisherRecipe, string>();
        private static string syncedLocale;
        private static readonly Dictionary<Liquid, string> ownedLiquids = new Dictionary<Liquid, string>();
        private static List<ChemFinisherRecipe> syncedRecipes;

        internal static bool IngredientsReady { get; private set; }
        internal static bool CanProjectGrades => syncedRecipes != null && !StorePatches.WaitingForLocale;

        // A starting dose may precede the asynchronous asset notification. Only its
        // numeric component is needed here. No recipe or translated label is requested.
        internal static bool PrepareDoseIngredient(RecipeSpec recipe) =>
            IngredientsReady && recipe != null && ResolveLiquid(recipe.Ingredient, true) != null;

        internal static bool CanUseDose(GameItem item)
        {
            var spec = RecipeSpec.Find(item?.identifier);
            return spec == null || PrepareDoseIngredient(spec) && CanReadContents(item);
        }

        // Native volume enumerates registered keys in modifiedState; save and fill
        // write state. Never use a zero in the effective view to erase stored material.
        internal static bool CanReadContents(GameItem item)
        {
            if (!IngredientsReady || item?.state?.dict == null || item.modifiedState?.dict == null) return false;
            if (!CheckPartKeys(item.state, out bool saved)) return false;
            if (ReferenceEquals(item.state.dict, item.modifiedState.dict)) return true;
            return CheckPartKeys(item.modifiedState, out bool effective) && (!saved || effective);
        }

        private static bool CheckPartKeys(TagSystem tags, out bool hasMaterial)
        {
            hasMaterial = false;
            foreach (var pair in tags.dict)
            {
                if (!pair.Key.StartsWith("CURRENT_PART_", System.StringComparison.Ordinal) || pair.Value.GetInt() <= 0) continue;
                hasMaterial = true;
                Liquid match = null;
                foreach (var liquid in Liquid.Liquids)
                {
                    if (liquid?.currentPart != pair.Key) continue;
                    if (match != null)
                        return Conflict("part/" + pair.Key, "multiple liquid rows would count the same stored microlitres");
                    match = liquid;
                }
                if (match?.identifier == null || !Liquid.LiquidDict.TryGetValue(match.identifier, out var indexed) ||
                    !ReferenceEquals(match, indexed))
                    return Conflict("part/" + pair.Key, "stored microlitres have no unique matching dictionary and list entry");
                if (conflicts.Count != 0) conflicts.Remove("part/" + pair.Key);
            }
            return true;
        }

        internal static bool CanRunReaction(ReactionSpec reaction)
        {
            if (!IngredientsReady || ResolveLiquid(MedicineCatalog.For(reaction.Drug).Ingredient, false) == null) return false;
            foreach (var reagent in reaction.Reagents)
                if (ResolveLiquid(reagent.Id, false) == null) return false;
            return true;
        }

        internal static bool HasLiquid(string id) => IngredientsReady && ResolveLiquid(id, false) != null;

        internal static void PrepareDoseIngredients()
        {
            // A saved mixture can contain more than one mod ingredient. Register all
            // numeric part keys before vanilla adds volumes to reconstruct its purity.
            // Even numeric factory doses use ChemFinisherRecipe.SetCompositionByPurity.
            // Establish both native tables before enabling any dose processing.
            if (ChemFinisherRecipe.chemFinisherRecipes == null)
                throw new System.InvalidOperationException("Native finisher recipes are unavailable");
            foreach (var spec in RecipeSpec.All) ResolveLiquid(spec.Ingredient, true);
            ResolveLiquid(Liquids.GelMash, true);
            ResolveLiquid(Liquids.ActiveGel, true);
            IngredientsReady = true;
        }

        internal static void EnsureChemistrySynced()
        {
            if (!IngredientsReady) PrepareDoseIngredients();
            var registry = ChemFinisherRecipe.chemFinisherRecipes;
            string locale = L.LocaleCode;
            bool refreshNames = syncedLocale != locale || syncedRecipes != registry;
            NameIntermediate(Liquids.GelMash, L.T("liq_gel_mash", "活性凝胶糊"));
            NameIntermediate(Liquids.ActiveGel, L.T("liq_active_gel", "活性凝胶"));
            foreach (var spec in RecipeSpec.All)
            {
                var liquid = ResolveLiquid(spec.Ingredient, true);
                if (liquid == null) continue;
                if (spec.Ingredient == Liquids.Synaprest)
                {
                    if (!ReferenceEquals(nativeSynaprest, liquid))
                    {
                        nativeSynaprest = liquid;
                        previousSynaprestName = liquid.displayName;
                        appliedSynaprestName = null;
                    }
                    if (liquid.displayName == appliedSynaprestName || appliedSynaprestName == null &&
                        liquid.displayName == LocHelper.GetLocalizedMechanic("liquid_synaprest"))
                        liquid.displayName = appliedSynaprestName = spec.IngredientName;
                }
                else if (ownedLiquids.ContainsKey(liquid) && (appliedLiquidNames.TryGetValue(liquid, out var previous)
                    ? liquid.displayName == previous : liquid.displayName == spec.Ingredient))
                    appliedLiquidNames[liquid] = liquid.displayName = spec.IngredientName;

                if (StorePatches.MarkingFailed && spec.Item.Company != null) continue;
                if (!CheckRecipe(spec, out var existing) || existing != null) continue;
                var recipe = ownedRecipes.Find(row => row.identifier == spec.Id && row.activeIngredientId == spec.Ingredient &&
                    row.requiredVolume == spec.Volume && row.isRequireDry);
                if (recipe == null)
                {
                    recipe = new ChemFinisherRecipe { identifier = spec.Id, requiredVolume = spec.Volume,
                        isRequireDry = true, activeIngredientId = spec.Ingredient };
                    ownedRecipes.Add(recipe);
                }
                registry.Add(recipe);
                refreshNames = true;
            }
            if (refreshNames) RefreshFinisherNames();
            syncedRecipes = registry;
            syncedLocale = locale;
        }

        private static void NameIntermediate(string id, string name)
        {
            var liquid = ResolveLiquid(id, true);
            if (liquid != null && ownedLiquids.ContainsKey(liquid) && (appliedLiquidNames.TryGetValue(liquid, out var previous)
                ? liquid.displayName == previous : liquid.displayName == id))
                appliedLiquidNames[liquid] = liquid.displayName = name;
        }

        internal static bool HasProductionDefinition(RecipeSpec spec) =>
            IngredientsReady && ResolveLiquid(spec.Ingredient, false) != null && CheckRecipe(spec, out var row) && row != null;

        private static bool CheckRecipe(RecipeSpec spec, out ChemFinisherRecipe found)
        {
            found = null;
            foreach (var row in ChemFinisherRecipe.chemFinisherRecipes)
            {
                if (row?.identifier != spec.Id) continue;
                if (found != null || !MatchesRecipe(row, spec))
                    return Conflict("recipe/" + spec.Id, "expected one dry " + spec.Ingredient + " x " + spec.Volume +
                        " uL, found " + (found != null ? "duplicate " : "") + row.activeIngredientId + " x " +
                        row.requiredVolume + " uL, dry=" + row.isRequireDry);
                found = row;
            }
            conflicts.Remove("recipe/" + spec.Id);
            return true;
        }

        internal static bool MatchesRecipe(ChemFinisherRecipe row, RecipeSpec spec) =>
            row.activeIngredientId == spec.Ingredient && row.requiredVolume == spec.Volume && row.isRequireDry;

        private static bool Conflict(string key, string reason)
        {
            if (!conflicts.TryGetValue(key, out var previous) || previous != reason)
                Entry.Warn("Chemistry definition conflict [" + key + "] " + reason);
            conflicts[key] = reason;
            return false;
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
                if (spec == null || !ChemFinisherRecipe.chemFinisherRecipes.Contains(recipe)) continue;
                if (appliedRecipeNames.TryGetValue(recipe, out var previous)
                    ? recipe.displayName != previous : !string.IsNullOrEmpty(recipe.displayName)) continue;
                SetName(recipe, appliedRecipeNames[recipe] = spec.DisplayName);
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
            appliedRecipeNames.Clear();
            nativeNames.Clear();
            inspectedTranslations.Clear();
            appliedLiquidNames.Clear();
            conflicts.Clear();
            if (nativeSynaprest != null && nativeSynaprest.displayName == appliedSynaprestName)
                nativeSynaprest.displayName = previousSynaprestName;
            nativeSynaprest = null;
            previousSynaprestName = appliedSynaprestName = null;
            foreach (var created in ownedLiquids)
            {
                var liquid = created.Key;
                Liquid.Liquids.Remove(liquid);
                if (Liquid.LiquidDict.TryGetValue(created.Value, out var current) && ReferenceEquals(current, liquid))
                    Liquid.LiquidDict.Remove(created.Value);
            }
            ownedLiquids.Clear();
            syncedRecipes = null;
            syncedLocale = null;
            IngredientsReady = false;
        }

        private static Liquid ResolveLiquid(string id, bool prepare)
        {
            if (!liquidKeys.TryGetValue(id, out var keys))
                liquidKeys[id] = keys = (Liquids.CurrentPart(id), "PART_" + id.ToUpperInvariant(), "liquid/" + id);
            string current = keys.current, part = keys.part;
            Liquid listed = null;
            foreach (var entry in Liquid.Liquids)
            {
                if (entry == null) continue;
                if (entry.identifier == id && listed == null) { listed = entry; continue; }
                if (entry.identifier != id && entry.currentPart != current && entry.part != part) continue;
                Conflict(keys.diagnostic, "duplicate ID or part key " + entry.identifier + " / " + entry.part + " / " + entry.currentPart);
                return null;
            }
            bool hasIndex = Liquid.LiquidDict.TryGetValue(id, out var indexed);
            var liquid = listed ?? indexed;
            bool owned = liquid != null && ownedLiquids.ContainsKey(liquid);
            if (hasIndex && (indexed == null || listed != null && !ReferenceEquals(listed, indexed)) ||
                liquid != null && (liquid.identifier != id || liquid.part != part || liquid.currentPart != current ||
                    (listed == null || !hasIndex) && !(prepare && owned)))
            {
                Conflict(keys.diagnostic, "expected " + part + " / " + current + ", list=" + Describe(listed) +
                    ", dictionary=" + Describe(indexed) + ", same reference=" + ReferenceEquals(listed, indexed));
                return null;
            }
            if (liquid == null)
            {
                if (!prepare || id == Liquids.Synaprest)
                {
                    Conflict(keys.diagnostic, "missing from native liquid registries");
                    return null;
                }
                liquid = ownedLiquids.Keys.FirstOrDefault(previous => previous.identifier == id &&
                    previous.part == part && previous.currentPart == current);
            }
            if (liquid == null)
            {
                liquid = new Liquid
                {
                    identifier = id,
                    displayName = id,
                    part = "PART_" + id.ToUpperInvariant(),
                    currentPart = Liquids.CurrentPart(id),
                    particleSize = id == Liquids.GelMash ? 200 : id == Liquids.ActiveGel ? 20 : 5,
                    baseMaxPurityFromMachine = 12,
                    basePurifierRemoveAmount = 4000,
                    filterMinimumPurity = 0.0,
                    filterDurabilityUsage = 2,
                    filterVolumeRemoved = 1000,
                    color = id switch {
                        Liquids.Oxymo => "9f526d", Liquids.Salve => "c69052",
                        Liquids.Immunivax => "9b7bc1", Liquids.GelMash => "91a691", Liquids.ActiveGel => "77b9aa",
                        Liquids.Biogel => "478bd2", Liquids.Naloxgone => "e1e7df", _ => "a1ac8b"
                    }
                };
                ownedLiquids.Add(liquid, id);
            }
            if (!hasIndex) Liquid.LiquidDict.Add(id, liquid);
            if (listed == null) Liquid.Liquids.Add(liquid);
            if (conflicts.Count != 0) conflicts.Remove(keys.diagnostic);
            return liquid;
        }

        private static string Describe(Liquid liquid) => liquid == null ? "<missing>" :
            liquid.identifier + " / " + liquid.part + " / " + liquid.currentPart;
    }
}
