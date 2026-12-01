using System;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MedicineCraftingbyKuon
{
    internal static partial class SupplySave
    {
        static partial void CheckPendingMigration(ref bool pending) => pending = LegacySupplierReceipts.Pending;
        static partial void ResetMigration() => LegacySupplierReceipts.Reset();
    }

    internal static class LegacySupplierReceipts
    {
        internal const string OldKey = "chemist_progress_2026_11_06";
        private static PlayerStore ready;
        internal static bool Pending => PlayerStore.HasInstance && !ReferenceEquals(ready, PlayerStore.Instance) &&
            ModHelper.HasModData(Entry.Id, OldKey);
        internal static void Reset() { ready = null; NovemberSlot.ResetNotes(); }

        internal static void Restore() => RestoreWithBlocked(null);
        internal static void RestoreWithBlocked(System.Collections.Generic.ISet<string> blocked)
        {
            string old = ModHelper.GetModData(Entry.Id, OldKey);
            if (old == null) { ready = PlayerStore.Instance; return; }
            ready = null;
            string raw = ModHelper.GetModData(Entry.Id, SaveKeys.SupplierReceipts);
            var previous = Upgrade(ReceiptData.Parse(old), blocked);
            var current = ReceiptData.Parse(raw);
            var restored = raw == null ? ReceiptData.Recover(previous, null, false, out bool conflict) :
                ReceiptData.Recover(current, previous, true, out conflict);
            if (conflict)
            {
                ReceiptData.Archive("legacy_supplier_receipt_old", old);
                if (raw != null) ReceiptData.Archive("supplier_receipt_before_recovery", raw);
                Entry.Warn("供货回执部分无法核实，原文已隔离。当前来访只兑现可确认的货品。");
            }
            if (current == null || !JToken.DeepEquals(current, restored))
                ReceiptData.Write(SaveKeys.SupplierReceipts, restored.ToString(Formatting.None));
            if (!ModHelper.RemoveModData(Entry.Id, OldKey) && ModHelper.HasModData(Entry.Id, OldKey))
                throw new InvalidOperationException("旧供货回执仍存在");
            ready = PlayerStore.Instance;
        }

        private static JObject Upgrade(JObject old, System.Collections.Generic.ISet<string> blocked)
        {
            if (old == null || !old.Properties().Any(p => ReceiptData.Known(p.Name) ||
                p.Name == "BooksDelivered" || p.Name == "BooksUnlocked")) return null;
            // The guide replaced separately delivered notes. Owning no guide receipt still permits the first gift.
            foreach (string key in new[] { "BooksDelivered", "BooksUnlocked" })
            {
                if (!(old[key] is JArray flags) || !flags.All(x => x.Type == JTokenType.Boolean)) continue;
                if (old["CertificationGuideDelivered"] == null) old["CertificationGuideDelivered"] = false;
                old.Remove(key);
            }
            if (!ReceiptData.ValidVisit(old)) return old;
            // A container's new physical SKU does not change the identity of the ordered product.
            string MapOffer(string id) => id == PublishedItems.OldMaster && blocked?.Contains(id) != true ? PublishedItems.Canonical(id) : id;
            var plan = old["StockItemIds"].Values<string>().ToList();
            var offered = old["StockOfferedIds"].Values<string>().ToList();
            var cancelled = old["StockCancelledIds"]?.Values<string>().ToList() ?? new System.Collections.Generic.List<string>();
            foreach (string id in SupplyRules.Remaining(plan, offered.Concat(cancelled)))
                if ((bool)old["StockDone"] || PublishedItems.IsBottle(id) ||
                    !(MapOffer(id) == MedicineCatalog.CarmichealPlate || id == MedicineCatalog.PastelPlate ||
                    id == MedicineCatalog.GuideItem || id == MedicineCatalog.Black)) cancelled.Add(id);
            old["StockItemIds"] = new JArray(plan.Select(MapOffer));
            old["StockOfferedIds"] = new JArray(offered.Select(MapOffer));
            if (cancelled.Count > 0) old["StockCancelledIds"] = new JArray(cancelled.Select(MapOffer));
            if (plan.Count == offered.Count + cancelled.Count && (int)old["StockDay"] >= 0) old["StockDone"] = true;
            return old;
        }

    }
}
