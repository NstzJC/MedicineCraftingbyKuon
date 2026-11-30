using System;

namespace MedicineCraftingbyKuon
{
    internal static class TradeAdapter
    {
        internal static bool IsOfferedMedicine(GameItem item) => Entry.Enabled && item?.state != null &&
            BrandCertification.IsManagedMedicine(item) && GeneralHelper.IsItemOwned(item);

        // Vanilla accepts a matching ID or tag before invoking a buyer's preference.
        // For a medicine order, also check that particular dose against the preference.
        internal static bool WithinOrder(StoreClient client, GameItem item, Func<GameItem, bool> preference)
        {
            var ids = client.clientBuyingIdList;
            var tags = client.clientBuyingTagList;
            if ((ids == null || ids.Count == 0) && (tags == null || tags.Count == 0))
            {
                // These retail orders use SUBSTANCE for ordinary stock. Their vanilla callback
                // treats any item with a chemical grade as a narcotic, including newly graded
                // retail medicine. A replacement buyer callback defines its own assortment.
                bool nativeDrugOrder = client.identifier is "desperateAddict" or "wornOutSpacer" or "upperLevelHedonist" &&
                    preference.Method.Module == typeof(StoreClient).Module;
                return !nativeDrugOrder || item.IsTag("SUBSTANCE");
            }
            if (ids?.Contains(item.identifier) == true) return true;
            if (tags == null) return false;
            foreach (string tag in tags)
                if (tag == "ALL_TYPE" || tag == "ALL_TYPE_EXCEPT_CONTRABAND" && !ContrabandHelper.IsContraband(item) || item.IsTag(tag))
                    return true;
            return false;
        }

        internal static TradeVerdict Inspect(StoreClient client, Certification grade) =>
            Verdict(DrugSnapshot.FromFeature(grade), Buyer(client, inspectSmoke: grade == Certification.Poor));

        internal static BuyerSnapshot Buyer(StoreClient client, bool inspectSmoke = false)
        {
            if (client == null) return default;
            return new BuyerSnapshot(faction: client.clientFaction,
                buying: client.IsClientBuying() || client.clientIntent == StoreClient.ClientIntent.BARTER,
                security: client.isSecurity,
                analyzer: client.CanExposeChem,
                detectsFakeCigarettes: inspectSmoke && client.CanClientExposeThisFeature(ItemFeatureList.CigaretteFakeAuthenticity()),
                excludesContraband: client.noAcceptingContraband || client.clientBlackTagList?.Contains("CONTRABAND") == true ||
                    client.clientBuyingTagList?.Contains("ALL_TYPE_EXCEPT_CONTRABAND") == true);
        }

        internal static TradeVerdict Verdict(DrugSnapshot drug, BuyerSnapshot buyer, bool contraband = false) =>
            TradeRules.Evaluate(drug, buyer, Settings.Current.Trade, contraband);
    }
}
