using System;
using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal static partial class MedicineStacking
    {
        static partial void RegisterLegacyBatchTags(HashSet<string> tags) => tags.Add(CertificationContraband.InjectorChecked);
    }

    internal static partial class CertificationContraband
    {
        internal const string InjectorChecked = "PE_NOVEMBER_INJECTOR_RESTRICTION_CHECKED_V1";
        internal static void MigrateNovemberInjector(GameItem item)
        {
            // Only the retired PE_immunivax factory called SetSource on this vanilla SKU.
            // The public source tag survives the first transition release's ID normalization.
            if (item.identifier != MedicineCatalog.Immunivax || item.state.IsTag(InjectorChecked) ||
                MedicineItemAdapter.Field(item, "MOD_ID_TAG") != Entry.Id) return;

            if (MedicineItemAdapter.Field(item, SaveKeys.Origin) == MedicineOrigin.Self &&
                MedicineItemAdapter.Field(item, DoseComposition.ActiveIngredientTag) == Liquids.Immunivax &&
                IsNovemberMedium(item))
            {
                // The November factory applied this medium restriction to an unstamped dose
                // and removed its contraband price feature. Normal certification owns its release.
                item.ModifyTag(Key, t => t.Enable().SetString(ranks[0]).SetInt(0).SetLong(2), true);
            }
            // Also close negative cases: a restriction introduced later belongs to its own writer.
            item.EnableTag(InjectorChecked, true);
        }

        private static bool IsNovemberMedium(GameItem item)
        {
            if (item.state.dict.ContainsKey(Key) || item.modifiedState.dict.ContainsKey(Key) ||
                !HasNativeShape(item) || !item.IsTag(Type) || !item.IsTag(ItemTag) || !item.IsTag(Level))
                return false;
            var native = item.state.dict[Level];
            var effective = item.GetTagReadonly(Level);
            if (native.GetString() != ranks[2] || native.GetInt() != 2 ||
                effective.GetString() != ranks[2] || effective.GetInt() != 2) return false;

            bool AdditionalRestriction(string key) => key != Type && key != ItemTag && key != Level &&
                key.IndexOf("contraband", StringComparison.OrdinalIgnoreCase) >= 0;
            return !item.itemTypes.Any(t => t != "MEDICAL" && t != Type) &&
                !item.state.dict.Keys.Concat(item.modifiedState.dict.Keys).Any(AdditionalRestriction) &&
                !item.itemFeatures.Any(f => f != null && f.category != SaveKeys.FeatureCategory &&
                    !(f.category == "CATEGORY_CHEMICAL_PURITY" && f.identifier == "chemical_purity"));
        }
    }
}
