using System;

namespace MedicineCraftingbyKuon
{
    internal static class Immunivax
    {
        private static double MinimumPurity => Settings.Current.Drugs[Drug.Immunivax].MinimumPurity;

        private static void Postfix(GameItem __result)
        {
            if (!Entry.Enabled || __result == null) return;
            // Vanilla chooses a variant after this factory returns. Check its real condition at use time.
            BindPour(__result);
            if (!SaveManager.IsDecoding && !SessionItems.DeferFactoryDose(__result, RecipeSpec.Find(MedicineCatalog.Immunivax)))
                EnsureNativeComposition(__result, newStock: true);
        }

        internal static void EnsureNativeComposition(GameItem item, bool newStock = false)
        {
            if (!Entry.Enabled) return;
            var recipe = RecipeSpec.Find(MedicineCatalog.Immunivax);
            if (!ChemistryRegistry.PrepareDoseIngredient(recipe) || !ChemistryRegistry.CanReadContents(item)) return;
            if (!item.IsTag("CHEM_ITEM_TAG")) item.EnableTag("CHEM_ITEM_TAG");
            if (ChemicalHelper.GetTotalVolume(item) <= 0)
                DoseComposition.FillMissingDose(item, recipe, newStock: newStock);
            DoseComposition.RestoreProductGrade(item, Liquids.Immunivax);
        }

        internal static bool IsCrafted(GameItem dose) => dose?.identifier == MedicineCatalog.Immunivax &&
            MedicineItemAdapter.Field(dose, SaveKeys.Origin) == MedicineOrigin.Self;

        internal static void MarkCrafted(GameItem dose)
        {
            dose.unitValue = RecipeSpec.Find(MedicineCatalog.Immunivax).Value;
            // Native factory stock starts with a manufacturer's serial and inspection marks.
            foreach (var key in new[] { "INJECTOR_SERIAL", "ISSUE_BODY", "ISSUE_INDICATOR", "ISSUE_COLOR", "ISSUE_SERIAL", "ISSUE_LABEL" })
                dose.DisableTag(key, skipValidate: true);
            dose.ModifyTag("INJECTOR_BODY", t => t.Enable().SetInt(0), true);
            dose.ModifyTag("INJECTOR_INDICATOR", t => t.Enable().SetInt(0), true);
            dose.ModifyTag("INJECTOR_COLOR", t => t.Enable().SetInt(-1), true);
            dose.ModifyTag("INJECTOR_COMPANY", t => t.Enable().SetString(L.T("immunivax_self_batch", "自制批次")), true);
            dose.ModifyTag("INJECTOR_MODEL", t => t.Enable().SetString("Immunivax"), true);
            BindCrafted(dose);
        }

        internal static void RestoreActions(GameItem dose)
        {
            if (IsCrafted(dose)) BindCrafted(dose);
            else BindPour(dose);
        }

        internal static void BindCrafted(GameItem dose)
        {
            SyncNativeCondition(dose);
            DoseActivationBindings.Bind(dose, IsCrafted, CanUse, Activate, nameof(ConsumableHelper.InitImmunivax));
            // InitChemItem would empty the finished dose. Bind only its bottle interaction here.
            dose.EnableTag("SOLUBLE_TAG");
            BindPour(dose);
        }

        // Vanilla ConsumeImmunivax reads this ID even without our activation callbacks.
        // Keep inspection, pricing and manufacturer actions out of the dose's medical state.
        private static void SyncNativeCondition(GameItem dose)
        {
            const string id = ItemFeatureList.CATEGORY_GENUINE_INJECTOR;
            string state = IsEffective(dose) ? "genuineInjector" : "unusableInjector";
            var feature = dose.FindItemFeatureByID(id);
            if (feature == null)
            {
                feature = new ItemFeature(id) { identifier = id };
                dose.AddItemFeature(feature);
            }
            ItemCondition Condition() => new ItemCondition {
                category = id, identifier = state, hiddenAsPublic = true
            };
            feature.SetConditions(Condition(), Condition());
            feature.isFeatureMatch = true;
            feature.isExposable = false;
        }

        private static void BindPour(GameItem dose)
        {
            dose.maySelectSlotItemFunc -= SelectForPour;
            dose.maySelectSlotItemFunc += SelectForPour;
            dose.canSelectSlotItemFunc -= SelectForPour;
            dose.canSelectSlotItemFunc += SelectForPour;
            dose.mayThisTargetItemFunc -= CanPour;
            dose.mayThisTargetItemFunc += CanPour;
            dose.canThisTargetItemFunc -= CanPour;
            dose.canThisTargetItemFunc += CanPour;
            dose.onThisTargetItemFunc -= Pour;
            dose.onThisTargetItemFunc += Pour;
        }

        private static bool IsGenuineStock(GameItem dose)
        {
            // Expired and recalled stock also has original provenance. Never trust the printed label.
            if (!BrandCertification.Original(dose) || dose.IsTag(InsInjectorHelper.ISSUE_BODY) ||
                dose.IsTag(InsInjectorHelper.ISSUE_INDICATOR) || dose.IsTag(InsInjectorHelper.ISSUE_COLOR) ||
                dose.IsTag(InsInjectorHelper.ISSUE_LABEL) || dose.IsTag(InsInjectorHelper.ISSUE_SERIAL)) return false;
            var inspection = dose.FindItemFeatureByCategory(ItemFeatureList.CATEGORY_GENUINE_INJECTOR);
            if (inspection != null && inspection.realCondition?.identifier != "genuineInjector") return false;

            // DirectoryMaster.Item can supply a genuine dose without an inspection feature.
            // Match SetGenuine and GenerateCorrectSerial, including the recalled-prefix exclusion.
            bool Has(string key, int value) => dose.state.IsTag(key) && dose.state.GetTag(key).GetInt() == value;
            string serial = MedicineItemAdapter.Field(dose, InsInjectorHelper.INJECTOR_SERIAL);
            return serial?.Length == 7 && int.TryParse(serial, out int number) &&
                number / 10000 is >= 125 and <= 455 && number % 10000 >= 1000 &&
                Array.IndexOf(InsInjectorHelper.RECALLED_PREFIX, number / 10000) < 0 &&
                Has(InsInjectorHelper.INJECTOR_BODY, 0) && Has(InsInjectorHelper.INJECTOR_INDICATOR, 0) &&
                Has(InsInjectorHelper.INJECTOR_LABEL, 0) && Has(InsInjectorHelper.INJECTOR_COLOR, -1) &&
                MedicineItemAdapter.Field(dose, InsInjectorHelper.INJECTOR_COMPANY) == InsInjectorHelper.CORRECT_COMPANY &&
                MedicineItemAdapter.Field(dose, InsInjectorHelper.INJECTOR_MODEL) == InsInjectorHelper.CORRECT_MODEL;
        }

        private static bool SelectForPour(GameItem dose, GameInventory inventory, SlotMarker slot) =>
            CanReturnDose(dose);

        private static bool CanReturnDose(GameItem dose) =>
            Entry.Enabled && dose?.identifier == MedicineCatalog.Immunivax && dose.unitCount > 0 &&
            (dose.unitCount == 1 || !StorePatches.SplitFailed) && GeneralHelper.IsItemOwned(dose) &&
            ChemistryRegistry.CanUseDose(dose) && ChemicalHelper.GetTotalVolume(dose) > 0 &&
            (IsCrafted(dose) || IsGenuineStock(dose));

        private static bool CanPour(GameItem dose, GameItem bottle) =>
            !ReferenceEquals(dose, bottle) && CanReturnDose(dose) && DoseComposition.CanDissolve(dose, bottle) &&
            ChemistryRegistry.CanReadContents(bottle);

        private static void Pour(GameItem dose, GameItem bottle)
        {
            if (!CanPour(dose, bottle) || dose is GameItemElement view && view.IsDestroyed()) return;
            // DissolveInto destroys its source. A saved or modded stack supplies one physical dose.
            var single = dose.unitCount == 1 ? dose : dose.GetSplitItem(1);
            if (!ReferenceEquals(single, dose)) MedicineStacking.EnsurePourContents(dose, single);
            ChemicalHelper.DissolveInto(single, bottle);
        }

        private static bool IsEffective(GameItem item) =>
            DoseComposition.Matches(item, Liquids.Immunivax) && DoseComposition.Reaches(item, MinimumPurity);

        private static bool CanUse(GameItem item)
        {
            if (!Entry.Enabled || !PlayerStore.HasInstance || !IsCrafted(item)) return false;
            var player = PlayerStore.Instance;
            if (player.healthData == null || player.startingPerks == null) return false;
            if (item.parentInventory == null || item.unitCount < 1 || !GeneralHelper.IsItemEffectivelyOwned(item))
                return false;
            return HealthData.CanUseImmunivax() && IsEffective(item);
        }

        private static void Activate(GameItem item)
        {
            if (!CanUse(item)) return;
            var health = PlayerStore.Instance.healthData;
            string feedback = health.daysSinceSentinelInjection switch
            {
                >= 10 => "health_immunivax_feel_much_better",
                >= 7 => "health_immunivax_feel_better",
                >= 2 => "health_immunivax_feel_slightly",
                _ => "health_immunivax_feel_none"
            };
            health.daysSinceSentinelInjection = 0;
            DoseComposition.ConsumeOne(item);
            StoreUIManager.Instance?.Notify(LocHelper.GetLocalizedMechanic("health_immunivax_smooth") + LocHelper.GetLocalizedMechanic(feedback));
        }
    }

    internal static class ImmunivaxInspection
    {
        private static bool Prefix(GameItem gameItem, ref bool __result)
        {
            if (!Entry.Enabled || !Immunivax.IsCrafted(gameItem))
            {
                return true;
            }
            __result = false;
            return false;
        }
    }
}
