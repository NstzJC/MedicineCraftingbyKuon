namespace MedicineCraftingbyKuon
{
    internal static class DrugSaleFeedback
    {
        internal static void EnsureIntent(GameItem item, RecipeSpec recipe)
        {
            if (recipe != null && recipe.Id != MedicineCatalog.Pink && ChemicalProductHelper.HasChemicalPurity(item) && ChemicalFeedbackHelper.GetChemicalIntent(item) == ChemicalFeedbackHelper.ChemicalIntent.NONE)
            {
                var intent = recipe.Id == MedicineCatalog.Black ? ChemicalFeedbackHelper.ChemicalIntent.SYNAPREST : ChemicalFeedbackHelper.ChemicalIntent.MEDICAL;
                ChemicalFeedbackHelper.InitChemicalIntentItem(item, intent);
            }
        }

        private static void Postfix(GameItem __result)
        {
            if (Entry.Enabled && __result != null)
            {
                EnsureIntent(__result, RecipeSpec.Find(__result.identifier));
            }
        }
    }

    internal static class SoldBlackInjectorEffect
    {
        private static void Postfix(GameItem item, ref bool __result)
        {
            if (Entry.Enabled && item?.identifier == MedicineCatalog.Black && ChemicalProductHelper.HasChemicalPurity(item))
            {
                __result = SynaprestPurity.HasEffectivePurity(item);
            }
        }
    }
}
