using System;

namespace MedicineCraftingbyKuon
{
    internal static class DoseComposition
    {
        internal const string ActiveIngredientTag = "ACTIVATE_INGREDIENT_TAG";

        internal static bool Matches(GameItem dose, string ingredient) =>
            dose != null && !string.IsNullOrEmpty(ingredient) && ChemicalProductHelper.HasChemicalPurity(dose) &&
            string.Equals(ingredient, dose.GetTagReadonly(ActiveIngredientTag).GetString(), StringComparison.Ordinal);

        internal static bool Reaches(GameItem dose, double minimum)
        {
            return DoseRules.ReachesMinimum(ChemicalProductHelper.GetPurity(dose), minimum);
        }

        internal static void ConsumeOne(GameItem item)
        {
            if (item.unitCount > 1) item.SetUnitCount(item.unitCount - 1);
            else item.Destroy();
        }

        // Rev13 InitChemItem installs these callbacks and zeros every registered part.
        // During decode the host will replace the tags. Bind here without enumerating
        // Liquid or erasing an already restored mixture, including another mod's parts.
        internal static void BindColdSoluble(GameItem item)
        {
            item.EnableTag("CHEM_ITEM_TAG", true);
            item.EnableTag("BLENDABLE_TAG", true);
            item.EnableTag("SOLUBLE_TAG", true);
            item.maySelectSlotItemFunc = (self, inventory, slot) => true;
            item.canSelectSlotItemFunc = (self, inventory, slot) => true;
            item.mayThisTargetItemFunc = CanDissolve;
            item.canThisTargetItemFunc = CanDissolve;
            item.onItemTargetItemFunc = (self, target) =>
            {
                if (CanDissolve(item, target)) ChemicalHelper.DissolveInto(item, target);
            };
        }

        internal static bool CanDissolve(GameItem item, GameItem target) =>
            ChemistryRegistry.IngredientsReady && target != null && target.IsTag("LIQUID_CONTAINER_TAG") &&
            GeneralHelper.IsItemOwned(item) && GeneralHelper.IsItemOwned(target);

        // The new dose must survive an immediate save, even before the global tables
        // exist. Use the native serialized part keys and the same RNG draws and amounts
        // as Rev13 SetCompositionByPurity. Existing or foreign mixtures stay intact.
        internal static void SeedColdStock(GameItem item, RecipeSpec r)
        {
            var (minimum, maximum) = StockRange(true);
            int volume = r.Volume;
            int active = RNG.GetRandomIntExculsive((int)Math.Ceiling(volume * (minimum / 100d)),
                (int)Math.Floor(volume * (maximum / 100d)));
            int rest = volume - active;
            int physical = RNG.GetRandomIntExculsive(0, rest + 1);
            int chemical = RNG.GetRandomIntExculsive(0, rest - physical + 1);
            Part(r.Ingredient, active);
            Part("physical_contaminant", physical);
            Part("chemical_contaminant", chemical);
            Part("starch", rest - physical - chemical);
            item.EnableTag("CHEM_ITEM_TAG", true);
            item.EnableTag("CHEMICAL_PRODUCT_TAG", true);
            item.ModifyTag(ActiveIngredientTag, tag => tag.Enable().SetString(r.Ingredient), true);
            item.ModifyTag("CHEMICAL_PRODUCT_PURITY_TAG", tag => tag.Enable().SetDouble(100d * active / volume), true);
            item.ValidateShapeState();

            void Part(string id, int amount) =>
                item.ModifyTag(Liquids.CurrentPart(id), tag => tag.Enable().SetInt(amount), true);
        }

        internal static bool HasEmptyStock(GameItem item) =>
            item.state?.dict != null && item.modifiedState?.dict != null &&
            !item.IsTag("CHEMICAL_PRODUCT_PURITY_TAG") && !HasParts(item.state) && !HasParts(item.modifiedState);

        private static bool HasParts(TagSystem state)
        {
            foreach (var part in state.dict)
                if (part.Key.StartsWith("CURRENT_PART_", StringComparison.Ordinal) && part.Value.GetInt() > 0) return true;
            return false;
        }

        private static (int minimum, int maximum) StockRange(bool newStock) =>
            (newStock ? MedicinePuritySettings.Baseline : null) switch
            {
                "near_pharma" => (80, 90),
                "pharma_grade" => (90, 99),
                _ => (60, 80)
            };

        internal static void InitializeComposition(GameItem item, RecipeSpec r)
        {
            if (item == null || !ChemistryRegistry.PrepareDoseIngredient(r) || !ChemistryRegistry.CanReadContents(item)) return;
            // The decoder needs the targeting callbacks now and will replace the factory's tags next.
            if (SaveManager.IsDecoding)
                ChemicalHelper.InitChemItem(item, isBlendable: true, isSoluble: true);
            else RestoreComposition(item, r, newStock: true);
        }

        internal static void RestoreComposition(GameItem item, RecipeSpec r, bool newStock = false)
        {
            if (!ChemistryRegistry.PrepareDoseIngredient(r) || !ChemistryRegistry.CanReadContents(item) ||
                r.Id == MedicineCatalog.Pink && Oxymo.HasOtherContents(item.state, item.modifiedState)) return;
            if (!item.IsTag("CHEM_ITEM_TAG")) item.EnableTag("CHEM_ITEM_TAG");
            if (ChemicalHelper.GetTotalVolume(item) <= 0)
            {
                // InitChemItem zeros every liquid, so only use it on an empty dose.
                ChemicalHelper.InitChemItem(item, isBlendable: true, isSoluble: true);
                FillMissingDose(item, r, newStock: newStock);
            }
            RestoreProductGrade(item, r.Ingredient);
            DrugSaleFeedback.EnsureIntent(item, r);
        }

        internal static bool EnsureBuyerGrade(GameItem item)
        {
            if (!ChemicalProductHelper.HasChemicalPurity(item)) return true;
            var grade = ChemicalProductHelper.GetChemicalFeature(item);
            if (grade?.realCondition != null && grade.fakeCondition != null) return true;

            // An item can arrive after the session's inventory walk. Only measured material
            // can establish a missing grade at the counter; a numeric label alone cannot.
            var recipe = RecipeSpec.Find(item.identifier);
            if (SaveManager.IsDecoding || !ChemistryRegistry.CanProjectGrades || recipe == null ||
                !Matches(item, recipe.Ingredient) || Oxymo.HasOtherContents(item) ||
                !ChemistryRegistry.CanUseDose(item) || ChemicalHelper.GetTotalVolume(item) <= 0) return false;
            RestoreProductGrade(item, recipe.Ingredient);
            return ChemicalProductHelper.GetChemicalFeature(item)?.GetCurrentItemCondition() != null;
        }

        internal static void RestoreProductGrade(GameItem item, string ingredient)
        {
            if (!ChemicalProductHelper.HasChemicalPurity(item)) item.EnableTag("CHEMICAL_PRODUCT_TAG");
            string active = item.GetTagReadonly(ActiveIngredientTag).GetString();
            if (string.IsNullOrEmpty(active))
            {
                active = ingredient;
                item.ModifyTag(ActiveIngredientTag, tag => tag.Enable().SetString(active));
            }
            // The vanilla grade table localizes itself on first use. Starting items
            // can arrive earlier; session projection attaches their grade after that point.
            if (!ChemistryRegistry.CanProjectGrades)
            {
                int volume = ChemicalHelper.GetTotalVolume(item);
                if (volume > 0)
                    item.ModifyTag("CHEMICAL_PRODUCT_PURITY_TAG", tag => tag.Enable().SetDouble(
                        100d * item.GetTagReadonly(Liquids.CurrentPart(active)).GetInt() / volume));
                return;
            }
            var grade = ChemicalProductHelper.GetChemicalFeature(item);
            var label = grade?.fakeCondition;
            bool relabeled = label != null && label.identifier != grade.realCondition?.identifier;
            // Rev13 updates both conditions on the existing feature. It leaves exposure and
            // disabled state alone; calling SetExposed again would replay activation callbacks.
            ChemicalProductHelper.GradeProduct(item);
            if (relabeled)
            {
                grade.fakeCondition = label;
                grade.isFeatureMatch = label.identifier == grade.realCondition?.identifier;
            }
        }

        internal static void FillMissingDose(GameItem item, RecipeSpec recipe, int? defaultActiveUL = null, bool newStock = false)
        {
            int? activeUL = defaultActiveUL;
            if (item.IsTag("CHEMICAL_PRODUCT_PURITY_TAG"))
            {
                double saved = item.GetTagReadonly("CHEMICAL_PRODUCT_PURITY_TAG").GetDouble();
                activeUL = DoseRules.SavedActiveUL(recipe.Volume, saved) ?? defaultActiveUL;
            }
            if (activeUL.HasValue)
            {
                // Purity records the active fraction but cannot identify the original filler.
                ChemicalHelper.SetChemContentUL(item, recipe.Ingredient, activeUL.Value);
                ChemicalHelper.SetChemContentUL(item, "starch", recipe.Volume - activeUL.Value);
            }
            else
            {
                // A previously unmeasured old dose follows its original fallback. The selected
                // stock standard applies to new factory doses only. The host excludes the upper bound.
                var (minimum, maximum) = StockRange(newStock);
                ChemFinisherRecipe.SetCompositionByPurity(item, minimum, maximum, recipe.Volume, recipe.Ingredient);
            }
            item.ModifyTag(ActiveIngredientTag, tag => tag.Enable().SetString(recipe.Ingredient));
        }
    }
}
