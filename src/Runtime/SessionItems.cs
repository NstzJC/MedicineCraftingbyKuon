using System;
using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal static partial class SessionItems
    {
        private static ILookup<int, ItemFeature> savedPurity;
        private static readonly HashSet<GameItem> unreadable = new HashSet<GameItem>();

        internal static void Reset()
        {
            savedPurity = null;
            unreadable.Clear();
        }

        internal static void RememberSavedPurity()
        {
            // LoadGame clears this list before OnGameLoadedLate, including grades it could not attach.
            savedPurity = PlayerStore.Instance.savedItemFeatureList?
                .Where(feature => feature?.category == "CATEGORY_CHEMICAL_PURITY")
                .ToLookup(feature => feature.parentItemUniqueId);
        }

        private static IEnumerable<GameItem> StoreItems(EmporiumEntry store)
        {
            // The shop's general inventory walk omits these separately saved roots.
            return store.GetAllItems().Concat(GraphUtils.FindAllChildrenType<GameItem>(store.soldElement))
                .Concat(GraphUtils.FindAllChildrenType<GameItem>(store.hirelingInv))
                .Concat(GraphUtils.FindAllChildrenType<GameItem>(store.cassettePlayerElement))
                .Concat(GraphUtils.FindAllChildrenType<GameItem>(store.trashcanInvElement)).Where(item => item != null).Distinct();
        }

        internal static void ReprojectAllManagedItems()
        {
            var store = EmporiumEntry.Instance;
            if (store == null) return;
            var items = StoreItems(store).ToArray();
            MigrateLegacySlot(store, items);
            foreach (var item in items)
            {
                try { ReprojectItem(item); }
                catch (Exception error) { Entry.Warn("恢复物品 " + item.identifier + " #" + item.uniqueId + "：" + error.Message); }
            }
        }

        // An absent migration module compiles to no call. Domain code sees only canonical IDs.
        static partial void MigrateLegacySlot(EmporiumEntry store, GameItem[] items);
        static partial void MigrateLegacyItem(GameItem item, ref bool readable);

        internal static void ReprojectItem(GameItem item)
        {
            if (unreadable.Contains(item)) return;
            bool readable = true;
            MigrateLegacyItem(item, ref readable);
            if (!readable)
            {
                unreadable.Add(item);
                return;
            }
            if (!ChemistryRegistry.CanUseDose(item)) return;
            RefreshAppearance(item);
            if (item.identifier == MedicineCatalog.Black) SynaprestPurity.Bind(item);
            if (item.identifier == MedicineCatalog.Immunivax)
            {
                Immunivax.EnsureNativeComposition(item);
                if (Immunivax.IsCrafted(item)) Immunivax.BindCrafted(item);
            }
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

        internal static void FinishGrades()
        {
            var store = EmporiumEntry.Instance;
            if (store == null || !ChemistryRegistry.CanProjectGrades) return;
            foreach (var item in StoreItems(store))
            {
                if (unreadable.Contains(item) || !MedicineCatalog.TryGetItem(item.identifier, out var medicine) ||
                    !ChemistryRegistry.CanUseDose(item)) continue;
                try
                {
                    var grade = savedPurity?[item.uniqueId].FirstOrDefault();
                    if (grade != null && !ReferenceEquals(item.FindItemFeatureByCategory(grade.category), grade))
                    {
                        item.RemoveFeatureByCategory(grade.category);
                        item.itemFeatures.Add(grade);
                    }
                    DoseComposition.RestoreProductGrade(item, medicine.Ingredient);
                    BrandCertification.RefreshLabel(item);
                }
                catch (Exception error) { Entry.Warn("恢复药品等级 #" + item.uniqueId + "：" + error.Message); }
            }
            savedPurity = null;
        }

        private static void RefreshAppearance(GameItem item)
        {
            switch (item.identifier)
            {
                case MedicineCatalog.Certifier: CertificateMachine.Appearance(item); break;
                case MedicineCatalog.Centrifuge: Centrifuge.Appearance(item); break;
                case MedicineCatalog.Chip: CertificationSupplies.ChipAppearance(item); break;
                case MedicineCatalog.CarmichealPlate: CompanyPlates.Appearance(item, MedicineCatalog.Carmicheal); break;
                case MedicineCatalog.PastelPlate: CompanyPlates.Appearance(item, MedicineCatalog.Pastel); break;
            }
        }

        internal static void RefreshLanguage(EmporiumEntry store)
        {
            foreach (var item in StoreItems(store))
            {
                if (unreadable.Contains(item)) continue;
                RefreshAppearance(item);
                BrandCertification.RefreshLabel(item);
                MachineWindowLanguage.Refresh(item);
            }
        }
    }
}
