using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal static class SessionItems
    {
        private static ILookup<int, ItemFeature> savedPurity;
        internal static void Reset() => savedPurity = null;

        internal static void RememberSavedPurity()
        {
            // LoadGame clears this list before OnGameLoadedLate, including grades it could not attach.
            savedPurity = PlayerStore.Instance.savedItemFeatureList?
                .Where(feature => feature?.category == "CATEGORY_CHEMICAL_PURITY")
                .ToLookup(feature => feature.parentItemUniqueId);
        }

        private static IEnumerable<GameItem> StoreItems(EmporiumEntry store)
        {
            // Vanilla's general inventory walk omits the sold and hireling roots.
            return store.GetAllItems().Concat(GraphUtils.FindAllChildrenType<GameItem>(store.soldElement))
                .Concat(GraphUtils.FindAllChildrenType<GameItem>(store.hirelingInv)).Where(item => item != null).Distinct();
        }

        internal static void ReprojectAllManagedItems()
        {
            var grades = savedPurity;
            savedPurity = null;
            var store = EmporiumEntry.Instance;
            if (store == null) return;
            foreach (var item in StoreItems(store))
            {
                var grade = grades?[item.uniqueId].FirstOrDefault();
                if (grade != null && BrandCertification.IsManagedMedicine(item) &&
                    !ReferenceEquals(item.FindItemFeatureByCategory(grade.category), grade))
                {
                    item.RemoveFeatureByCategory(grade.category);
                    item.itemFeatures.Add(grade);
                }
                ReprojectItem(item);
            }
        }

        internal static void ReprojectItem(GameItem item)
        {
            RefreshAppearance(item);
            if (item.identifier == MedicineCatalog.Black)
            {
                if (item.IsGameItemType("NARCOTIC") || item.IsTag("NARCOTIC")) item.RemoveGameItemType("NARCOTIC");
                if (GeneralHelper.IsItemOwned(item)) SynaprestPurity.Bind(item);
            }
            if (item.identifier == Immunivax.NativeItemId) Immunivax.EnsureNativeComposition(item);
            else if (item.identifier == MedicineCatalog.Pink) Oxymo.RestoreGrade(item);
            else if (RecipeSpec.Find(item.identifier) is RecipeSpec spec) DoseComposition.RestoreComposition(item, spec);
            BrandCertification.Restore(item);
            switch (item.identifier)
            {
                case MedicineCatalog.Certifier:
                    CertificationSupplies.SetContraband(item, 2);
                    break;
                case MedicineCatalog.Chip:
                case MedicineCatalog.CarmichealPlate:
                case MedicineCatalog.PastelPlate: CertificationSupplies.SetContraband(item, 3); break;
            }
            if (item.identifier == MedicineCatalog.Certifier || item.identifier == MedicineCatalog.Centrifuge)
            {
                var modules = MachineHelper.GetModuleInv(item);
                if (modules != null)
                {
                    ModuleEffectHelper.ComputeAllModuleTempStat(modules.childItems);
                    ModuleHelper.ComputeModuleEffect(modules.childItems, item);
                    ModuleHelper.ApplyBasicModuleEffect(modules, null, item);
                }
                MachineMotion.Track(item);
            }
        }

        private static void RefreshAppearance(GameItem item)
        {
            switch (item.identifier)
            {
                case MedicineCatalog.Certifier: CertificateMachine.Appearance(item); break;
                case MedicineCatalog.Centrifuge: Centrifuge.Appearance(item); break;
                case MedicineCatalog.Chip: CertificationSupplies.ChipAppearance(item); break;
                case MedicineCatalog.CarmichealPlate: CompanyPlates.Appearance(item, CompanyPlates.Carmicheal); break;
                case MedicineCatalog.PastelPlate: CompanyPlates.Appearance(item, CompanyPlates.Pastel); break;
                case MedicineCatalog.Immunivax: Immunivax.Appearance(item); break;
            }
        }

        internal static void RefreshLanguage(EmporiumEntry store)
        {
            foreach (var item in StoreItems(store))
            {
                RefreshAppearance(item);
                BrandCertification.RefreshLabel(item);
            }
        }
    }
}
