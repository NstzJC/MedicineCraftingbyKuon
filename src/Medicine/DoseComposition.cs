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

        internal static void InitializeComposition(GameItem item, RecipeSpec r)
        {
            if (item == null || !ChemistryRegistry.PrepareDoseIngredient(r) || !ChemistryRegistry.CanReadContents(item)) return;
            // The decoder needs the targeting callbacks now and will replace the factory's tags next.
            if (SaveManager.IsDecoding)
                ChemicalHelper.InitChemItem(item, isBlendable: true, isSoluble: true);
            else RestoreComposition(item, r);
        }

        internal static void RestoreComposition(GameItem item, RecipeSpec r)
        {
            if (!ChemistryRegistry.PrepareDoseIngredient(r) || !ChemistryRegistry.CanReadContents(item) ||
                r.Id == MedicineCatalog.Pink && Oxymo.HasOtherContents(item.state, item.modifiedState)) return;
            if (!item.IsTag("CHEM_ITEM_TAG")) item.EnableTag("CHEM_ITEM_TAG");
            if (ChemicalHelper.GetTotalVolume(item) <= 0)
            {
                // InitChemItem zeros every liquid, so only use it on an empty dose.
                ChemicalHelper.InitChemItem(item, isBlendable: true, isSoluble: true);
                FillMissingDose(item, r);
            }
            RestoreProductGrade(item, r.Ingredient);
            DrugSaleFeedback.EnsureIntent(item, r);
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
            bool exposed = grade?.IsExposed() == true, disabled = grade?.isDisabled == true;
            bool relabeled = label != null && label.identifier != grade.realCondition?.identifier;
            // Vanilla grades the actual mixture and writes both conditions on the same feature.
            ChemicalProductHelper.GradeProduct(item);
            var current = ChemicalProductHelper.GetChemicalFeature(item);
            if (current != null && grade != null)
            {
                if (relabeled) current.fakeCondition = label;
                current.isDisabled = disabled;
                current.SetExposed(exposed);
            }
        }

        internal static void FillMissingDose(GameItem item, RecipeSpec recipe, int? defaultActiveUL = null)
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
            else ChemFinisherRecipe.SetCompositionByPurity(item, 60, 80, recipe.Volume, recipe.Ingredient);
            item.ModifyTag(ActiveIngredientTag, tag => tag.Enable().SetString(recipe.Ingredient));
        }
    }
}
