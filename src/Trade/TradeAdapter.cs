using System;
using System.Collections.Generic;

namespace MedicineCraftingbyKuon
{
    internal static class TradeAdapter
    {
        private static readonly Dictionary<string, GameItem> references = new Dictionary<string, GameItem>();
        [ThreadStatic] internal static bool CreatingReference;

        private static bool IsReference(GameItem item) => item?.identifier != null &&
            references.TryGetValue(item.identifier, out var sample) && ReferenceEquals(item, sample);

        internal static string ReferenceId(GameItem item)
        {
            if (!Entry.Enabled || !MedicineCatalog.TryGetItem(item?.identifier, out var medicine) ||
                !GeneralHelper.IsItemOwned(item) || IsReference(item)) return null;
            return medicine.ReferenceId;
        }

        private static GameItem Reference(string id)
        {
            if (references.TryGetValue(id, out var sample) && !(sample is GameItemElement old && old.IsDestroyed()))
                return sample;
            bool previous = CreatingReference;
            CreatingReference = true;
            try { sample = DirectoryMaster.Create<GameItem>(id); }
            finally { CreatingReference = previous; }
            if (sample == null) return null;
            references[id] = sample;
            GeneralHelper.SetItemOwned(sample);
            if (sample is GameItemElement view) view.handler.gameObject.SetActive(false);
            return sample;
        }

        internal static void ClearReferences()
        {
            foreach (var sample in references.Values)
                if (!(sample is GameItemElement view && view.IsDestroyed())) sample.Destroy();
            references.Clear();
        }

        // Match the customer's requested product using the original specimen, then let
        // their normal refusal and individual purity checks inspect the offered dose.
        internal static bool RefusesBeforeInspection(StoreClient buyer, GameItem item, bool ignoreContents)
        {
            string id = ReferenceId(item);
            if (id == null || item.state == null) return false;
            var route = TradeRules.Evaluate(MedicineItemAdapter.ReadCredentials(item), Buyer(buyer, id), Settings.Current.Trade,
                offered: true, contraband: ContrabandHelper.IsContraband(item)).Route;
            if (route == PurchaseRoute.Refuse) return true;
            if (route != PurchaseRoute.CheckReference) return false;
            var sample = Reference(id);
            return sample == null || !buyer.IsClientBuyingThisItem(sample, ignoreContents);
        }

        internal static bool FailsIndividualPreference(GameItem item, Func<GameItem, bool> preference) =>
            preference?.Method.DeclaringType?.DeclaringType == typeof(StoreClientListTierSubstance) &&
            ReferenceId(item) != null && ChemicalProductHelper.HasChemicalPurity(item) && !preference(item);

        internal static TradeVerdict Inspect(StoreClient client, Certification grade) =>
            Verdict(DrugSnapshot.FromFeature(grade), Buyer(client, inspectSmoke: grade == Certification.Poor));

        internal static BuyerSnapshot Buyer(StoreClient client, string referenceId = null, bool inspectSmoke = false)
        {
            if (client == null) return default;
            return new BuyerSnapshot(client.clientFaction, client.IsClientBuying() || client.clientIntent == StoreClient.ClientIntent.BARTER,
                client.isSecurity, client.CanExposeChem, inspectSmoke && client.CanClientExposeThisFeature(ItemFeatureList.CigaretteFakeAuthenticity()),
                client.noAcceptingContraband, client.clientBlackTagList?.Contains("CONTRABAND") == true,
                client.clientBuyingTagList?.Contains("ALL_TYPE_EXCEPT_CONTRABAND") == true, client.clientBuyingTagList?.Contains("CONTRABAND") == true,
                referenceId != null && client.clientBlackIdList?.Contains(referenceId) == true, client.isNoContributeToEvidence);
        }

        internal static TradeVerdict Verdict(DrugSnapshot drug, BuyerSnapshot buyer) =>
            TradeRules.Evaluate(drug, buyer, Settings.Current.Trade);
    }
}
