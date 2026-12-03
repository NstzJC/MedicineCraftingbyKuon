using System;
using System.Runtime.CompilerServices;

namespace MedicineCraftingbyKuon
{
    internal static class PurityFeatureOwner
    {
        // The same setter creates or replaces the feature when grading, splitting or restoring a dose.
        private static void Postfix(GameItem __0) => MedicinePurityPricing.Track(__0);
    }

    internal static class MedicinePurityPricing
    {
        // ItemCondition instances can be shared by unrelated medicines. The feature attached
        // to the individual dose identifies the owner without a shop-wide inventory search.
        private static ConditionalWeakTable<ItemFeature, GameItem> owners = new ConditionalWeakTable<ItemFeature, GameItem>();
        internal static void Reset() => owners = new ConditionalWeakTable<ItemFeature, GameItem>();

        internal static void Track(GameItem item)
        {
            if (!Entry.Enabled || !MedicineCatalog.TryGetItem(item?.identifier, out var recipe) ||
                item.uniqueId <= 0 || !DoseComposition.Matches(item, recipe.Ingredient)) return;
            var grade = ChemicalProductHelper.GetChemicalFeature(item);
            if (grade?.identifier != "chemical_purity" || grade.parentItemUniqueId != item.uniqueId) return;
            if (owners.TryGetValue(grade, out var previous))
            {
                if (ReferenceEquals(previous, item)) return;
                owners.Remove(grade);
            }
            owners.Add(grade, item);
        }

        internal static bool IsManaged(ItemFeature grade) =>
            Entry.Enabled &&
            grade?.identifier == "chemical_purity" && grade.useCondition && owners.TryGetValue(grade, out var item) &&
            grade.parentItemUniqueId == item.uniqueId && MedicineCatalog.TryGetItem(item.identifier, out var recipe) &&
            DoseComposition.Matches(item, recipe.Ingredient) && !Oxymo.HasOtherContents(item) &&
            ReferenceEquals(ChemicalProductHelper.GetChemicalFeature(item), grade);

        internal static int Adjust(ItemFeature feature, ItemCondition condition, int nativePercent)
        {
            if (MedicinePuritySettings.Baseline == MedicinePuritySettings.Street ||
                condition?.category != "CATEGORY_CHEMICAL_PURITY" || !IsManaged(feature) ||
                ChemicalProductHelper.GetGradeNumber(condition.identifier) < 0) return nativePercent;

            ItemCondition anchor = null, original = null;
            foreach (var grade in ItemConditionList.conditionChemicalPurity)
            {
                if (grade.identifier == MedicinePuritySettings.Baseline) anchor = grade;
                if (grade.identifier == condition.identifier) original = grade;
            }
            if (original == null || anchor == null || anchor.modValue <= -100) return nativePercent;
            // Replace just the published grade's contribution. An independent modifier
            // on this instance or from an earlier price hook survives the adjustment.
            double relative = Math.Round(100d * (100d + original.modValue) / (100d + anchor.modValue) - 100d);
            return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, nativePercent + relative - original.modValue));
        }

        private static void Postfix(ItemFeature __instance, ref int __result)
        {
            if (__instance.identifier == "chemical_purity")
                __result = Adjust(__instance, __instance.GetCurrentItemCondition(), __result);
        }
    }
}
