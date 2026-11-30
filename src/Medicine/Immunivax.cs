using System;

namespace MedicineCraftingbyKuon
{
    internal static class Immunivax
    {
        internal const string ItemId = MedicineCatalog.Immunivax;

        internal const string Ingredient = Liquids.Immunivax;

        private static double MinimumPurity => Settings.Current.Drugs[Drug.Immunivax].MinimumPurity;

        private static void Postfix(GameItem __result)
        {
            if (!Entry.Enabled || __result == null) return;
            if (!SaveManager.IsDecoding) EnsureNativeComposition(__result);
        }

        internal static void EnsureNativeComposition(GameItem item)
        {
            if (!Entry.Enabled) return;
            var recipe = RecipeSpec.Find(ItemId);
            ChemistryRegistry.PrepareDoseIngredient(recipe);
            if (!item.IsTag("CHEM_ITEM_TAG")) item.EnableTag("CHEM_ITEM_TAG");
            if (ChemicalHelper.GetTotalVolume(item) <= 0)
                DoseComposition.FillMissingDose(item, recipe);
            DoseComposition.RestoreProductGrade(item, Ingredient);
        }

        internal static bool IsCrafted(GameItem dose) => dose?.identifier == ItemId &&
            MedicineItemAdapter.Field(dose, SaveKeys.Origin) == MedicineOrigin.Self;

        internal static void MarkCrafted(GameItem dose)
        {
            dose.unitValue = RecipeSpec.Find(ItemId).Value;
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
            dose.canActivateSlotItemFunc = (item, _, __) => CanUse(item);
            dose.mayActivateSlotItemFunc = (item, _, __) => CanUse(item);
            dose.onActivateSlotItemFunc = (item, _, __) => Activate(item);
        }

        private static bool IsEffective(GameItem item) =>
            DoseComposition.Matches(item, Ingredient) && DoseComposition.Reaches(item, MinimumPurity);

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
