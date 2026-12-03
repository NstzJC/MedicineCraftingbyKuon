namespace MedicineCraftingbyKuon
{
    // Released between 2026-11-27 and the unification of retail and crafted Immunivax.
    internal static class November2026Save
    {
        internal const string CraftedInjector = "PE_immunivax";

        internal static string CurrentSprite(string id, string sprite) => (id, sprite) switch {
            (MedicineCatalog.Certifier, "pe_labeler_2026_11_08") => CertificateMachine.SpriteKey,
            (MedicineCatalog.CarmichealPlate, "pe_master_carmicheal_c") or (MedicineCatalog.PastelPlate, "pe_master_pastel_d")
                when MedicineCatalog.TryGetIssuerByPlate(id, out var issuer) => issuer.Sprite,
            _ => sprite
        };
    }

    internal static partial class SavedEquipmentSprite
    {
        static partial void ReadPublishedSprite(GameItem item, string atlas, ref string id, ref string sprite)
        {
            if ((id == PublishedItems.OldMachine || id == PublishedItems.OldMaster) && PublishedItems.IsOwned(item))
                id = PublishedItems.Canonical(id);
            if (atlas == Entry.Id) sprite = November2026Save.CurrentSprite(id, sprite);
        }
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
                string sprite = November2026Save.CurrentSprite(item.identifier, item.spritePath);
                if (sprite != item.spritePath) item.SetSprite(Entry.Id, sprite);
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
