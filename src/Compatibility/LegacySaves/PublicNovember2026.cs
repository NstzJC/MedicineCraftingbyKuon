namespace MedicineCraftingbyKuon
{
    // Released between 2026-11-27 and the unification of retail and crafted Immunivax.
    internal static class November2026Save
    {
        internal const string CraftedInjector = "PE_immunivax";

        internal static GameItem CreateInjector() => DirectoryMaster.Create<GameItem>(MedicineCatalog.Immunivax);
    }

    internal static partial class ItemFactories
    {
        static partial void RegisterLegacyFactories(ModItemDirectory directory)
        {
            if (!directory.Has(November2026Save.CraftedInjector))
                directory.Add(November2026Save.CraftedInjector, November2026Save.CreateInjector);
        }
    }

    internal static partial class SessionItems
    {
        static partial void MigrateLegacyItem(GameItem item, ref bool readable)
        {
            const string retired = November2026Save.CraftedInjector;
            const string selection = "SELECTED_CHEM_ID_TAG";
            if (item.identifier == "chem_finisher" && item.GetTagReadonly(selection).GetString() == retired)
                item.ModifyTag(selection, tag => tag.Enable().SetString(MedicineCatalog.Immunivax));
            if (item.identifier == MedicineCatalog.Black &&
                (item.IsTag("NARCOTIC") || item.IsGameItemType("NARCOTIC")))
                item.RemoveGameItemType("NARCOTIC");
            if (item.identifier == MedicineCatalog.Pink)
            {
                var parts = item.state.dict;
                string active = item.GetTagReadonly(DoseComposition.ActiveIngredientTag).GetString();
                if ((string.IsNullOrEmpty(active) || active == Liquids.Dream) &&
                    parts.TryGetValue(Liquids.DreamPart, out var dream) && dream.GetInt() > 0)
                {
                    long sum = (long)item.GetTagReadonly(Liquids.OxymoPart).GetInt() + dream.GetInt();
                    if (sum > int.MaxValue || sum < 0)
                    {
                        readable = false;
                        Entry.Warn("旧粉针成分无法换算，保留物品 #" + item.uniqueId);
                        return;
                    }
                    item.state.GetTag(Liquids.OxymoPart).Enable().SetInt((int)sum);
                    parts.Remove(Liquids.DreamPart);
                    if (parts.TryGetValue("CHEMICAL_INTENT_TAG", out var intent) &&
                        intent.GetInt() == (int)ChemicalFeedbackHelper.ChemicalIntent.NARCOTIC)
                        parts.Remove("CHEMICAL_INTENT_TAG");
                    item.ModifyTag(DoseComposition.ActiveIngredientTag, tag => tag.Enable().SetString(Liquids.Oxymo));
                }
            }
            if (item.identifier != retired) return;

            // Directory.Create stamps the lookup ID after the native factory returns. Decode
            // then restores the exact saved tags and values before this normalization runs.
            string origin = MedicineItemAdapter.Field(item, SaveKeys.Origin);
            if (item.state.IsTag(SaveKeys.Origin) && origin != MedicineOrigin.Self &&
                origin != MedicineOrigin.Original && origin != MedicineOrigin.Unlicensed)
            {
                readable = false;
                Entry.Warn("旧免疫宁来源无法识别，保留物品 #" + item.uniqueId);
                return;
            }
            if (origin == null)
            {
                // The old ID used the same original-stock fallback as other patented medicines.
                MedicineItemAdapter.Set(item, SaveKeys.Origin, MedicineOrigin.Original);
                MedicineItemAdapter.Set(item, SaveKeys.Stamp, MedicineCatalog.Carmicheal);
                MedicineItemAdapter.Set(item, SaveKeys.Isotope, MedicineCatalog.Carmicheal);
                MedicineItemAdapter.Set(item, SaveKeys.Network, MedicineCatalog.Carmicheal);
            }
            item.identifierName = TagSystem.StringToDisplayString(MedicineCatalog.Immunivax);
            item.identifier = MedicineCatalog.Immunivax;
            if (PlayerStore.HasInstance && PlayerStore.Instance.soldItemsTracker != null)
                foreach (var sale in PlayerStore.Instance.soldItemsTracker)
                    if (sale != null && sale.itemUniqueId == item.uniqueId && sale.itemId == retired)
                        sale.itemId = MedicineCatalog.Immunivax;
        }
    }
}
