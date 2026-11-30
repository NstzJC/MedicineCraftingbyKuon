namespace MedicineCraftingbyKuon
{
    internal static class NativeDrugFactories
    {
        private static void Postfix(GameItem __result)
        {
            if (Entry.Enabled && __result != null)
            {
                RecipeSpec recipeSpec = RecipeSpec.Find(__result.identifier);
                DoseComposition.InitializeComposition(__result, recipeSpec);
            }
        }
    }

    internal static class OriginalMedicineFactory
    {
        private static void Postfix(GameItem __result) { if (Entry.Enabled) BrandCertification.Factory(__result); }
    }

    // The vanilla factory applies the counterfeit variant after DirectoryMaster.Item has initialized the dose.
    internal static class CounterfeitImmunivaxOrigin
    {
        private static void Postfix(GameItem gameItem)
        {
            if (Entry.Enabled && gameItem?.identifier == Immunivax.ItemId &&
                !Immunivax.IsCrafted(gameItem) && BrandCertification.IsCounterfeitImmunivax(gameItem))
                MedicineItemAdapter.Set(gameItem, BrandCertification.Origin, MedicineOrigin.Unlicensed);
        }
    }
}
