using System;

namespace MedicineCraftingbyKuon
{
    internal static class ChemistOfferPrice
    {
        private const string OfferId = "PE_CHEMIST_SYNAPREST_OFFER";
        internal const int Percent = 85;

        internal static void Mark(GameItem item)
        {
            // Native purchase removes TemporaryBuying after it records and debits the quoted price.
            // The marker has zero price modifier; rounding the final quote gives exactly one discount.
            var marker = ItemFeatureList.Discount(0);
            marker.identifier = marker.category = OfferId;
            string text = L.T("chemist_visit_discount", "化学家来访特价 · {0}%", Percent);
            marker.SetPublicDisplay(text).SetActualDisplay(text);
            item.AddItemFeature(marker);
        }

        private static void Postfix(GameItem __instance, ref long __result)
        {
            if (!Entry.Enabled || __instance.identifier != MedicineCatalog.Black ||
                __instance.FindItemFeatureByID(OfferId) == null || GeneralHelper.IsItemOwned(__instance) ||
                SupplyCounterAdapter.Current?.identifier != "retired_chemist") return;
            __result = (long)Math.Round((decimal)__result * Percent / 100, MidpointRounding.ToEven);
        }
    }
}
