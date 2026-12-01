namespace MedicineCraftingbyKuon
{
    internal static class Oxymo
    {
        private static void Postfix(GameItem __result, string ability)
        {
            if (Entry.Enabled && ability == MedicineCatalog.Pink && __result != null)
            {
                DoseComposition.InitializeComposition(__result, RecipeSpec.Find(MedicineCatalog.Pink));
            }
        }

        internal static void RestoreGrade(GameItem item)
        {
            if (!Entry.Enabled || item?.identifier != MedicineCatalog.Pink || !ChemistryRegistry.CanUseDose(item))
            {
                return;
            }
            // A vanilla injector first loaded with the mod needs its chemical composition.
            if (!item.state.IsTag("CHEMICAL_PRODUCT_TAG") || item.state.GetTag(DoseComposition.ActiveIngredientTag).GetString() != Liquids.Oxymo || ChemicalHelper.GetTotalVolume(item) <= 0)
            {
                item.state.EnableTag("CHEM_ITEM_TAG").EnableTag("BLENDABLE_TAG").EnableTag("SOLUBLE_TAG")
                    .EnableTag("CHEMICAL_PRODUCT_TAG");
                item.ModifyTag(DoseComposition.ActiveIngredientTag, tag => tag.Enable().SetString(Liquids.Oxymo));
            }
            if (ChemicalHelper.GetTotalVolume(item) <= 0)
            {
                var recipe = RecipeSpec.Find(MedicineCatalog.Pink);
                DoseComposition.FillMissingDose(item, recipe, defaultActiveUL: recipe.Volume * 7 / 10);
            }
            DoseComposition.RestoreProductGrade(item, Liquids.Oxymo);
        }
    }
}
