using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MedicineCraftingbyKuon
{
    internal static partial class SessionItems
    {
        private static ILookup<int, ItemFeature> savedFeatures;
        private static readonly HashSet<GameItem> unreadable = new HashSet<GameItem>();

        private static readonly HashSet<GameItem> pendingFactoryDoses = new HashSet<GameItem>();

        internal static bool DeferFactoryDose(GameItem item, RecipeSpec recipe)
        {
            if (ChemistryRegistry.IngredientsReady || recipe == null) return false;
            if (Entry.ChemistryFailed || Oxymo.HasOtherContents(item)) return true;
            bool decoding = SaveManager.IsDecoding;
            bool empty = !decoding && DoseComposition.HasEmptyStock(item);
            if (recipe.Id != MedicineCatalog.Immunivax && (decoding || empty))
                DoseComposition.BindColdSoluble(item);
            if (!decoding)
            {
                if (empty) DoseComposition.SeedColdStock(item, recipe);
                if (item.uniqueId > 0) pendingFactoryDoses.Add(item);
            }
            return true;
        }

        internal static void FinishFactoryDoses()
        {
            if (pendingFactoryDoses.Count == 0) return;
            foreach (var item in pendingFactoryDoses.ToArray())
            {
                if (item.uniqueId != 0 && !(item is GameItemElement view && view.IsDestroyed())) TryReprojectItem(item);
                pendingFactoryDoses.Remove(item);
            }
        }

        internal static void Reset()
        {
            MedicinePurityPricing.Reset();
            savedFeatures = null;
            unreadable.Clear();
            pendingFactoryDoses.Clear();
        }

        internal static void RememberSavedFeatures()
        {
            // LoadGame clears this list before OnGameLoadedLate, including grades it could not attach.
            savedFeatures = PlayerStore.Instance.savedItemFeatureList?
                .Where(feature => feature?.category == "CATEGORY_CHEMICAL_PURITY" || feature?.category == SaveKeys.FeatureCategory)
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

        internal static void PreserveLoadedFeatures()
        {
            var store = EmporiumEntry.Instance;
            if (savedFeatures != null && store != null) AttachSavedFeatures(StoreItems(store).ToArray());
        }

        internal static void ReprojectAllManagedItems()
        {
            var store = EmporiumEntry.Instance;
            if (store == null) return;
            var items = StoreItems(store).ToArray();
            if (savedFeatures != null) AttachSavedFeatures(items);
            MigrateLegacySlot(store, items);
            foreach (var item in items) TryReprojectItem(item);
        }

        private static void TryReprojectItem(GameItem item)
        {
            try { ReprojectItem(item); }
            catch (Exception error) { Entry.Warn("恢复物品 " + item.identifier + " #" + item.uniqueId + "：" + error); }
        }

        private static void AttachSavedFeatures(GameItem[] items)
        {
            var owners = items.ToLookup(item => item.uniqueId);
            foreach (var features in savedFeatures)
            {
                var matches = owners[features.Key].ToArray();
                bool certification = features.Any(f => f.category == SaveKeys.FeatureCategory);
                if (!certification && !matches.Any(item => MedicineCatalog.TryGetItem(item.identifier, out _))) continue;
                if (features.Key <= 0 || matches.Length != 1)
                {
                    // LoadGame clears its saved-feature list. Keeping only an in-memory
                    // reference here would lose this evidence on the next ordinary save.
                    PreserveUnboundFeatures(features.Key, features);
                    foreach (var ambiguous in matches) unreadable.Add(ambiguous);
                    continue;
                }
                var item = matches[0];
                foreach (var saved in features)
                {
                    if (item.itemFeatures.Contains(saved)) continue;
                    item.itemFeatures.RemoveAll(current => current?.category == saved.category &&
                        current.identifier == saved.identifier && !features.Contains(current));
                    item.itemFeatures.Add(saved);
                }
            }
        }

        // Json.NET already preserves the public fields and conditions. Rev13 also serializes
        // these private inspection fields; getters such as GetCurrentValueMod are derived.
        private static readonly string[] privateFeatureFields = {
            "publicDisplay", "actualDisplay", "removedByTool", "valueModifier", "initiallyShown",
            "isFeatureExposed", "isFeatureDiscovered", "usePreExposeValue", "preExposeValueModifier"
        };

        private static JObject RawFeature(ItemFeature feature)
        {
            var record = JObject.FromObject(feature);
            foreach (string name in privateFeatureFields)
            {
                object value = ModReflect.Get(feature, name);
                record[name] = value == null ? JValue.CreateNull() : JToken.FromObject(value);
            }
            return record;
        }

        private static void PreserveUnboundFeatures(int uid, IEnumerable<ItemFeature> features)
        {
            string json = new JArray(features.Select(RawFeature)).ToString(Formatting.None);
            for (int revision = 0; ; revision++)
            {
                string key = "unattached_item_features_v1_" + uid + "_" + revision;
                string existing = ModHelper.GetModData(Entry.Id, key);
                if (existing == json) return;
                if (existing != null) continue;
                ModHelper.SetModData(Entry.Id, key, json);
                if (ModHelper.GetModData(Entry.Id, key) != json)
                    throw new InvalidOperationException("无法保留缺少唯一物主的词条 #" + uid);
                Entry.Warn("已保留缺少唯一物主的原始词条 #" + uid);
                return;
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
            // The save restores the atlas and key, but leaves the provider flag set by the book factory.
            if (item.identifier == MedicineCatalog.GuideItem)
            {
                item.useSpriteFromMod = SavedEquipmentSprite.IsModAtlas(item.spriteAtlasPath);
                return;
            }
            if (!ChemistryRegistry.CanUseDose(item) || Oxymo.HasOtherContents(item)) return;
            RefreshAppearance(item);
            if (item.identifier == MedicineCatalog.Black) SynaprestPurity.Bind(item);
            if (item.identifier == MedicineCatalog.Immunivax)
            {
                Immunivax.EnsureNativeComposition(item);
                Immunivax.RestoreActions(item);
            }
            else if (item.identifier == MedicineCatalog.Pink) Oxymo.RestoreGrade(item);
            else if (RecipeSpec.Find(item.identifier) is RecipeSpec spec) DoseComposition.RestoreComposition(item, spec);
            BrandCertification.Restore(item);
            if (item.identifier == MedicineCatalog.Certifier) CertificationSupplies.SetContraband(item, 2);
            else if (item.identifier == MedicineCatalog.Chip || MedicineCatalog.TryGetIssuerByPlate(item.identifier, out _))
                CertificationSupplies.SetContraband(item, 3);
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
                    !ChemistryRegistry.CanUseDose(item) || Oxymo.HasOtherContents(item)) continue;
                try
                {
                    var grade = savedFeatures?[item.uniqueId].FirstOrDefault(f => f.category == "CATEGORY_CHEMICAL_PURITY");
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
            savedFeatures = null;
        }

        private static void RefreshAppearance(GameItem item)
        {
            string name = item.name, atlas = item.spriteAtlasPath, sprite = item.spritePath;
            bool customName = item.IsTag("CUSTOM_NAME_TAG"), modSprite = item.useSpriteFromMod;
            switch (item.identifier)
            {
                case MedicineCatalog.Certifier: CertificateMachine.Appearance(item); break;
                case MedicineCatalog.Centrifuge: Centrifuge.Appearance(item); break;
                case MedicineCatalog.Chip: CertificationSupplies.ChipAppearance(item); break;
                default:
                    if (!MedicineCatalog.TryGetIssuerByPlate(item.identifier, out var issuer)) return;
                    CompanyPlates.Appearance(item, issuer.Id);
                    break;
            }
            if (customName) item.name = name;
            if (!string.IsNullOrEmpty(atlas) && !string.IsNullOrEmpty(sprite) &&
                (atlas != item.spriteAtlasPath || sprite != item.spritePath))
            {
                item.SetSprite(atlas, sprite);
                item.useSpriteFromMod = modSprite;
            }
        }

        internal static void RefreshCertification()
        {
            var store = EmporiumEntry.Instance;
            if (store == null) return;
            foreach (var item in StoreItems(store))
            {
                if (unreadable.Contains(item) || !BrandCertification.CanLoad(item) ||
                    BrandCertification.Source(item) != MedicineOrigin.Self || Oxymo.HasOtherContents(item)) continue;
                try { BrandCertification.Restore(item); }
                catch (Exception error) { Entry.Warn("切换认证模式 #" + item.uniqueId + "：" + error.Message); }
            }
        }

        internal static void RefreshLanguage(EmporiumEntry store)
        {
            foreach (var item in StoreItems(store))
            {
                if (unreadable.Contains(item) || Oxymo.HasOtherContents(item)) continue;
                RefreshAppearance(item);
                BrandCertification.RefreshLabel(item);
                MachineWindowLanguage.Refresh(item);
            }
        }
    }
}
