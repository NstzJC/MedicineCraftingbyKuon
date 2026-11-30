namespace MedicineCraftingbyKuon
{
    internal static class Oxymo
    {
        private static void Postfix(GameItem __result, string ability)
        {
            if (Entry.Enabled && !TradeAdapter.CreatingReference && ability == MedicineCatalog.Pink && __result != null)
            {
                DoseComposition.InitializeComposition(__result, RecipeSpec.Find(MedicineCatalog.Pink));
            }
        }

        private static void MigrateNativeDoseTags(TagSystem tags)
        {
            var parts = tags.dict;
            string active = tags.GetTag(DoseComposition.ActiveIngredientTag).GetString();
            if ((string.IsNullOrEmpty(active) || active == Liquids.Dream) && parts.TryGetValue(Liquids.DreamPart, out var dream) && dream.GetInt() > 0)
            {
                var oxymo = tags.GetTag(Liquids.OxymoPart);
                long combined = (long)oxymo.GetInt() + dream.GetInt();
                if (combined <= int.MaxValue)
                {
                    oxymo.Enable().SetInt((int)combined);
                    parts.Remove(Liquids.DreamPart);
                }
            }
            tags.EnableTag("CHEM_ITEM_TAG").EnableTag("BLENDABLE_TAG").EnableTag("SOLUBLE_TAG")
                .EnableTag("CHEMICAL_PRODUCT_TAG");
            tags.GetTag(DoseComposition.ActiveIngredientTag).Enable().SetString(Liquids.Oxymo);
            if (parts.TryGetValue("CHEMICAL_INTENT_TAG", out var intent) && intent.GetInt() == 3)
            {
                parts.Remove("CHEMICAL_INTENT_TAG");
            }
        }

        internal static void RestoreGrade(GameItem item)
        {
            if (!Entry.Enabled || item?.identifier != MedicineCatalog.Pink)
            {
                return;
            }
            // A vanilla injector first loaded with the mod needs its chemical composition.
            if (!item.state.IsTag("CHEMICAL_PRODUCT_TAG") || item.state.GetTag(DoseComposition.ActiveIngredientTag).GetString() != Liquids.Oxymo || ChemicalHelper.GetTotalVolume(item) <= 0)
            {
                MigrateNativeDoseTags(item.state);
                item.ValidateShapeState();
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
