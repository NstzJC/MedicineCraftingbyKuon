namespace MedicineCraftingbyKuon
{
    internal static class Oxymo
    {
        private static void Postfix(GameItem __result, string ability)
        {
            if (Entry.Enabled && ability == MedicineCatalog.Pink && __result != null)
            {
                var recipe = RecipeSpec.Find(MedicineCatalog.Pink);
                if (!SessionItems.DeferFactoryDose(__result, recipe)) DoseComposition.InitializeComposition(__result, recipe);
            }
        }

        // A pink injector may legitimately hold another mod's preparation. An absent
        // ingredient on a nonempty foreign mixture is insufficient evidence for relabelling.
        internal static bool HasOtherContents(GameItem item) =>
            item?.identifier == MedicineCatalog.Pink && HasOtherContents(item.state, item.modifiedState);

        internal static bool HasOtherContents(TagSystem saved, TagSystem effective) =>
            HasOtherContents(saved) || (!ReferenceEquals(saved, effective) && HasOtherContents(effective));

        private static bool HasOtherContents(TagSystem tags)
        {
            if (tags?.dict == null) return false;
            if (tags.dict.TryGetValue(DoseComposition.ActiveIngredientTag, out var active) &&
                active.IsEnabled() && !string.IsNullOrEmpty(active.GetString()))
                return active.GetString() != Liquids.Oxymo;
            foreach (var part in tags.dict)
                if (part.Key != Liquids.OxymoPart && part.Key.StartsWith("CURRENT_PART_", System.StringComparison.Ordinal) &&
                    part.Value.GetInt() > 0)
                    return true;
            return false;
        }

        internal static void RestoreGrade(GameItem item)
        {
            if (!Entry.Enabled || item?.identifier != MedicineCatalog.Pink || !ChemistryRegistry.CanUseDose(item) || HasOtherContents(item))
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
