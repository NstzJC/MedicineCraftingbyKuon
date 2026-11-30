namespace MedicineCraftingbyKuon
{
    internal static class TradeAdapter
    {
        internal static DrugSnapshot Item(GameItem item, bool sale = false)
        {
            if (item?.state == null) return default;
            string Tag(string key) => item.state.IsTag(key) ? item.state.dict[key].GetString() : null;
            return new DrugSnapshot(item.identifier, true, item.state.IsTag(BrandCertification.Origin),
                Tag(BrandCertification.IssuerTag), Tag(BrandCertification.Isotope), Tag(BrandCertification.Network),
                sale && GeneralHelper.IsItemOwned(item), sale && MedicineBuyer.IsReference(item), sale && ContrabandHelper.IsContraband(item));
        }

        internal static BuyerSnapshot Buyer(StoreClient client, string referenceId = null, bool inspectSmoke = false)
        {
            if (client == null) return default;
            return new BuyerSnapshot(client.clientFaction, client.IsClientBuying() || client.clientIntent == StoreClient.ClientIntent.BARTER,
                client.isSecurity, client.CanExposeChem, inspectSmoke && client.CanClientExposeThisFeature(ItemFeatureList.CigaretteFakeAuthenticity()),
                client.noAcceptingContraband, client.clientBlackTagList?.Contains("CONTRABAND") == true,
                client.clientBuyingTagList?.Contains("ALL_TYPE_EXCEPT_CONTRABAND") == true, client.clientBuyingTagList?.Contains("CONTRABAND") == true,
                referenceId != null && client.clientBlackIdList?.Contains(referenceId) == true, client.isNoContributeToEvidence);
        }

        internal static TradeVerdict Verdict(DrugSnapshot drug, BuyerSnapshot buyer = default) =>
            TradeRules.Evaluate(drug, buyer, Settings.Current.Trade);
    }
}
