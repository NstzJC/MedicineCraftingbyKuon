namespace MedicineCraftingbyKuon
{
    internal static class IsotopeDonors
    {
        internal const int BrandedItemUL = 3;

        internal static string Company(GameItem item)
        {
            if (item?.state == null || item.modifiedState == null || item.unitCount <= 0 ||
                GeneralHelper.IsDisplayOnly(item) || item.state.IsTag(SaveKeys.Extracted) || item.IsTag(SaveKeys.Extracted)) return null;

            if (CompanyPlates.Company(item) != null) return null;
            if (BrandCertification.IsManagedMedicine(item))
                return BrandCertification.CanExtract(item) ? BrandCertification.NativeCompany(item.identifier) : null;

            string issuer = item.IsTag("manufacturer") ? item.GetTagReadonly("manufacturer").GetString() : null;
            if (string.IsNullOrWhiteSpace(issuer)) return null;
            if (item.IsTag("SEED_ITEM_TAG") || HasType("SEED") || HasType("MODIFIED_SEED") || item.IsTag("CHEMICAL_PRODUCT_TAG") ||
                item.IsTag("injector") || HasType("NARCOTIC")) return null;
            // ZeroChew also carries medical tags; Nutrifruit is sold as fresh produce.
            if (item.identifier is "zerochew" or "nutrifruit") return issuer;
            if ((HasType("MEDICAL") || item.IsTag("ITEM_MEDICAL_TAG")) && !HasType("MEDICAL_TOOL") && !HasType("TOOL") &&
                item.identifier is not ("bandage_item" or "hemostatic_bandage_item" or "topical_bandage_item" or "tilapia_skin_graft" or "chem_scanner")) return null;

            // The host has a canned-food flag but no general wrapper flag. Several native
            // packaged products only set ordinary food types, and a seed packet is itself packaging.
            if (item.IsTag("CANNED_FOOD_TAG") || PackagedProduct(item.identifier)) return issuer;
            if (HasType("FOOD") || HasType("FRESH_FOOD") || HasType("PROCESSED_FOOD") || HasType("BREVAGE") || HasType("TREAT") ||
                HasType("ALCOHOL") || HasType("WATER") || HasType("WATER_RATION") || item.IsTag("CALORIE_VALUE_TAG") ||
                item.IsTag("PLANT_EDIBLE_PRODUCE_TAG")) return ContainerHelper.IsStorablePackage(item) ? issuer : null;

            // The composition spectrometer's native factory assigns no item type.
            return item.identifier == "chem_scanner" || item.IsTag("CONTAINER_TAG") ||
                item.GetGameItemType().Count > 0 ? issuer : null;

            bool HasType(string type) => item.IsTag(type) || item.IsGameItemType(type);
        }

        private static bool PackagedProduct(string id) => id is
            "galaxy_blend" or "processed_milk" or "processed_juice" or "beis_icecream" or
            "soda_red" or "energy_drink" or "bottle_hot_sauce" or "red_beer" or "nudka" or
            "cat_bar" or "li_eat_snackbar" or "cup_noodle" or "water_ration" or "water_ration_small" or
            "bottled_water" or "small_bottled_water" or "large_bottled_water" or "bottled_water_premium";
    }
}
