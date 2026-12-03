namespace MedicineCraftingbyKuon
{
    // Released between 2026-11-27 and the unification of retail and crafted Immunivax.
    internal static class November2026Save
    {
        internal const string CraftedInjector = "PE_immunivax";

    }

    internal static partial class ItemFactories
    {
        static partial void RegisterLegacyFactories(ModItemDirectory directory)
        {
            PublishedItems.Register(directory);
        }
    }

    internal static partial class SessionItems
    {
        static partial void MigrateLegacyItem(GameItem item, ref bool readable)
        {
            NormalizePublishedItem(item, ref readable);
            if (!readable) return;
            CertificationContraband.MigrateNovemberInjector(item);
            // Editions through 2026.12.01.8 saved this exact vanilla cover.
            if (item.identifier == MedicineCatalog.GuideItem && item.spriteAtlasPath == "Items/items_misc" && item.spritePath == "book2")
                item.SetSprite(Entry.Id, "guide_cover");
            if (item.spriteAtlasPath == Entry.Id)
            {
                string sprite = item.spritePath;
                if (item.identifier == MedicineCatalog.Certifier && sprite == "pe_labeler_2026_11_08")
                    item.SetSprite(Entry.Id, CertificateMachine.SpriteKey);
                if (item.identifier == MedicineCatalog.CarmichealPlate && sprite == "pe_master_carmicheal_c")
                    item.SetSprite(Entry.Id, "pe_carmicheal_master_plate");
                if (item.identifier == MedicineCatalog.PastelPlate && sprite == "pe_master_pastel_d")
                    item.SetSprite(Entry.Id, "pe_pastel_master_plate");
            }
            if (!MedicineCatalog.TryGetItem(item.identifier, out _)) return;
            PublishedItems.MigrateFeature(item);
            foreach (var key in NovemberSlot.RetiredMedicineTags) PublishedItems.ClearTag(item, key);
        }

        private static void NormalizePublishedItem(GameItem item, ref bool readable)
        {
            const string retired = November2026Save.CraftedInjector;
            const string selection = "SELECTED_CHEM_ID_TAG";
            if (item.identifier == "chem_finisher" && item.GetTagReadonly(selection).GetString() == retired &&
                PublishedItems.Canonical(retired) == MedicineCatalog.Immunivax)
                item.ModifyTag(selection, tag => tag.Enable().SetString(MedicineCatalog.Immunivax));
            if (PublishedItems.IsAlias(item.identifier) && (!PublishedItems.IsOwned(item) ||
                PublishedItems.Canonical(item.identifier) == item.identifier))
            {
                readable = false;
                return;
            }
            if (item.identifier != retired)
            {
                string target = PublishedItems.Canonical(item.identifier);
                if (target != item.identifier && target != PublishedItems.Note)
                {
                    if (item.identifier == PublishedItems.OldMachine) PublishedItems.ClearTag(item, "PE_CERTIFIER_LAYOUT_V3");
                    PublishedItems.Rename(item, target);
                }
                return;
            }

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
            PublishedItems.Rename(item, MedicineCatalog.Immunivax);
        }
    }
}
