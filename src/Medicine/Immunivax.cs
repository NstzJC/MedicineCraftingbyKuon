using System;

namespace MedicineCraftingbyKuon
{
    internal static class Immunivax
    {
        private static double MinimumPurity => Settings.Current.Drugs[Drug.Immunivax].MinimumPurity;

        private static void Postfix(GameItem __result)
        {
            if (!Entry.Enabled || __result == null) return;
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

        // Retail and recalled injectors retain the callbacks installed by the native factory.
        internal static void BindCrafted(GameItem dose)
        {
            DoseActivationBindings.Bind(dose, IsCrafted, CanUse, Activate, nameof(ConsumableHelper.InitImmunivax));
            // InitChemItem would empty the finished dose. Bind only its bottle interaction here.
            dose.EnableTag("SOLUBLE_TAG");
            dose.maySelectSlotItemFunc ??= SelectCrafted;
            dose.canSelectSlotItemFunc ??= SelectCrafted;
            dose.mayThisTargetItemFunc -= CanPour;
            dose.mayThisTargetItemFunc += CanPour;
            dose.canThisTargetItemFunc -= CanPour;
            dose.canThisTargetItemFunc += CanPour;
            dose.onThisTargetItemFunc -= Pour;
            dose.onThisTargetItemFunc += Pour;
        }

        private static bool SelectCrafted(GameItem dose, GameInventory inventory, SlotMarker slot) =>
            Entry.Enabled && IsCrafted(dose);

        private static bool CanPour(GameItem dose, GameItem bottle) =>
            Entry.Enabled && IsCrafted(dose) && dose.unitCount > 0 && DoseComposition.CanDissolve(dose, bottle) &&
            ChemistryRegistry.CanUseDose(dose) && ChemistryRegistry.CanReadContents(bottle) &&
            ChemicalHelper.GetTotalVolume(dose) > 0;

        private static void Pour(GameItem dose, GameItem bottle)
        {
            if (!CanPour(dose, bottle) || dose is GameItemElement view && view.IsDestroyed()) return;
            // DissolveInto destroys its source. A saved or modded stack supplies one physical dose.
            var single = dose.unitCount == 1 ? dose : dose.GetSplitItem(1);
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
