using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace MedicineCraftingbyKuon
{
    // The vanilla feedback queue holds live dialogues and is excluded from ES3 serialization.
    // Only outstanding certification claims are stored; the callbacks are reconstructed on load.
    internal static class CertificationClaims
    {
        private const string Prefix = SaveKeys.RefundPrefix;
        private sealed class Claim
        {
            public SoldItem Sale;
            public int Units, Reputation;
            public List<string> Lines;
            internal string Key => Prefix + Sale.itemUniqueId;
        }
        private static readonly ConditionalWeakTable<StoreClient, Claim> live = new ConditionalWeakTable<StoreClient, Claim>();

        internal static void Queue(SoldItem sale, List<SoldItem> related, List<string> lines, bool compensation, int reputation)
        {
            if (!ReferenceEquals(AfterSaleAdapter.RefundSale, sale))
            {
                ChemicalFeedbackHelper.QueueFeedbackClient(sale, related, lines, compensation, reputation);
                return;
            }
            var claim = new Claim { Sale = sale, Units = sale.GetGameItem().unitCount, Reputation = reputation, Lines = lines };
            if (ModHelper.HasModData(Entry.Id, claim.Key)) return;
            var client = Create(claim);
            ModHelper.SetModData(Entry.Id, claim.Key, JsonConvert.SerializeObject(claim));
            PlayerStore.Instance.storeClientManager.chemicalFeedbackStack.Add(client);
        }

        private static StoreClient Create(Claim claim)
        {
            var prior = AfterSaleAdapter.RefundSale;
            try
            {
                AfterSaleAdapter.RefundSale = claim.Sale;
                var client = StoreClientListSpec.CreateChemicalFeedbackClient(claim.Sale, new List<SoldItem>(), claim.Lines, false, claim.Reputation);
                live.Add(client, claim);
                client.OnDismiss += () => ModHelper.RemoveModData(Entry.Id, claim.Key);
                return client;
            }
            finally { AfterSaleAdapter.RefundSale = prior; }
        }

        internal static Action GuardDecision(Action original, SoldItem sale)
        {
            if (original == null || !ReferenceEquals(AfterSaleAdapter.RefundSale, sale)) return original;
            string key = Prefix + sale.itemUniqueId;
            return () => { if (ModHelper.RemoveModData(Entry.Id, key)) original(); };
        }

        internal static void Restore()
        {
            if (!PlayerStore.HasInstance) return;
            var store = PlayerStore.Instance;
            var manager = store.storeClientManager;
            if (manager?.clientStack == null || manager.chemicalFeedbackStack == null) return;
            var existing = new HashSet<string>();
            foreach (var client in manager.clientStack.Concat(manager.chemicalFeedbackStack)
                .Concat(new[] { store.currentClientInstance?.GetClientBlueprint() }))
                if (client != null && live.TryGetValue(client, out var record)) existing.Add(record.Key);
            foreach (string key in ModHelper.GetModDataKeys(Entry.Id).Where(k => k.StartsWith(Prefix, StringComparison.Ordinal)))
            {
                if (existing.Contains(key)) continue;
                Claim claim;
                try { claim = JsonConvert.DeserializeObject<Claim>(ModHelper.GetModData(Entry.Id, key)); }
                catch (JsonException ex)
                {
                    Entry.Warn("无法读取售后记录 " + key + "：" + ex.Message);
                    continue;
                }
                if (claim?.Sale == null || claim.Lines == null || claim.Key != key) continue;
                var client = Create(claim);
                if (store.storeState == PlayerStore.StoreState.OPEN) manager.AddClient(client);
                else manager.chemicalFeedbackStack.Add(client);
            }
        }
    }
}
