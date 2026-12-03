namespace MedicineCraftingbyKuon
{
    internal static class OriginalMedicineFactory
    {
        private static void Postfix(GameItem __result)
        {
            // Rev13 的四个零售药厂返回时还没有物品 ID。在字符串工厂出口按 ID 配药，也能避开预览对象。
            // 创建失败的占位件也带请求的 ID。必须先查 uniqueId，因为补成分或凭证本身就可能给它分配编号。
            if (!Entry.Enabled || __result == null || __result.uniqueId == 0) return;
            if (SessionItems.DeferFactoryDose(__result, RecipeSpec.Find(__result.identifier)) ||
                !ChemistryRegistry.CanUseDose(__result)) return;
            if (__result.identifier is MedicineCatalog.LicensedPill or MedicineCatalog.LoosePill or MedicineCatalog.Salve or MedicineCatalog.Black
                or MedicineCatalog.White or MedicineCatalog.BlueBlood)
                DoseComposition.InitializeComposition(__result, RecipeSpec.Find(__result.identifier));
            BrandCertification.Factory(__result);
            MedicinePurityPricing.Track(__result);
        }
    }

    // The vanilla factory applies the counterfeit variant after DirectoryMaster.Item has initialized the dose.
    internal static class CounterfeitImmunivaxOrigin
    {
        private static void Postfix(GameItem gameItem)
        {
            if (Entry.Enabled && gameItem?.identifier == MedicineCatalog.Immunivax &&
                !Immunivax.IsCrafted(gameItem) && BrandCertification.IsCounterfeitImmunivax(gameItem))
                MedicineItemAdapter.Set(gameItem, SaveKeys.Origin, MedicineOrigin.Unlicensed);
        }
    }
}
