using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace MedicineCraftingbyKuon
{
    internal static partial class SessionItems
    {
        static partial void MigrateLegacySlot(EmporiumEntry store, GameItem[] items) =>
            NovemberSlot.Restore(store, items, unreadable);
        internal static IEnumerable<GameItem> LegacyInventory(EmporiumEntry store) => StoreItems(store);
    }

    internal static class NovemberSlot
    {
        internal static readonly string[] RetiredMedicineTags =
            { "PE_PHARMA_BASE_NAME", "PE_PHARMA_CERTIFIED", "PE_PHARMA_UNCERTIFIED" };
        private const string Exchanged = "PE_RETIRED_NOTE_EXCHANGED";
        private static ConditionalWeakTable<EmporiumEntry, List<GameItem>> pendingNotes =
            new ConditionalWeakTable<EmporiumEntry, List<GameItem>>();
        internal static void ResetNotes() => pendingNotes = new ConditionalWeakTable<EmporiumEntry, List<GameItem>>();

        internal static void Restore(EmporiumEntry store, GameItem[] items, HashSet<GameItem> unreadable)
        {
            if (!PlayerStore.HasInstance) return;
            var player = PlayerStore.Instance;
            var byId = items.Where(i => i.uniqueId > 0).ToLookup(i => i.uniqueId);
            var duplicate = new HashSet<int>(byId.Where(g => g.Skip(1).Any()).Select(g => g.Key));
            bool confirmed = ModHelper.HasModData(Entry.Id, LegacySupplierReceipts.OldKey) || items.Any(PublishedItems.IsOwned);
            const string checkedBlack = "legacy_black_classification_checked_v1";
            if (confirmed && !ModHelper.GetModDataBool(Entry.Id, checkedBlack))
            {
                foreach (var item in items.Where(i => !duplicate.Contains(i.uniqueId) && i.identifier == MedicineCatalog.Black && i.state.IsTag(SaveKeys.Origin) &&
                    RetiredMedicineTags.Skip(1).Any(i.state.dict.ContainsKey)))
                    if (item.IsTag("NARCOTIC") || item.IsGameItemType("NARCOTIC")) item.RemoveGameItemType("NARCOTIC");
                ModHelper.SetModDataBool(Entry.Id, checkedBlack, true);
            }
            foreach (var item in items.Where(i => duplicate.Contains(i.uniqueId) && PublishedItems.IsAlias(i.identifier)))
                unreadable.Add(item);
            bool Safe(GameItem i) => !unreadable.Contains(i) && PublishedItems.IsOwned(i) && CanNormalize(i) &&
                PublishedItems.Canonical(i.identifier) != i.identifier;
            var blocked = new HashSet<string>(items.Where(i => PublishedItems.IsAlias(i.identifier) && !Safe(i))
                .Select(i => i.identifier), StringComparer.Ordinal);
            try { LegacySupplierReceipts.RestoreWithBlocked(blocked); }
            catch (Exception error) { Entry.Warn("供货回执迁移未完成，保留原账：" + error.Message); }
            try { LegacyClaims.Retire(items, duplicate); }
            catch (Exception error) { Entry.Warn("旧索赔迁移未完成：" + error.Message); }
            string Map(string id) => id == null || blocked.Contains(id) ? id : PublishedItems.Canonical(id);
            // A sale may outlive its physical item. Only rewrite proven SKU fields, never buyer names or printed text.
            if (player.soldItemsTracker != null)
                foreach (var row in player.soldItemsTracker)
                {
                    if (row == null || !PublishedItems.IsAlias(row.itemId) || duplicate.Contains(row.itemUniqueId)) continue;
                    var physical = byId[row.itemUniqueId].FirstOrDefault();
                    if (physical == null) row.itemId = Map(row.itemId);
                    else if ((physical.identifier == row.itemId && Safe(physical)) || physical.identifier == PublishedItems.Canonical(row.itemId))
                        row.itemId = PublishedItems.Canonical(row.itemId);
                }
            if (player.storeRequests != null)
                foreach (var request in player.storeRequests)
                    if (request != null) request.requiredItem = Map(request.requiredItem);
            var bought = player.storeClientData?.louBoughtItemIds;
            if (bought != null)
                for (int i = 0; i < bought.Count; ++i) bought[i] = Map(bought[i]);
            if (player.commissaryData?.commissaryItemDatas != null)
                foreach (var row in player.commissaryData.commissaryItemDatas)
                    if (row != null) row.identifier = Map(row.identifier);
            var cache = player.itemDisplayNameCache;
            if (cache != null)
                foreach (var old in cache.Keys.Where(k => Map(k) != k).ToArray()) cache.Remove(old);
            var notes = items.Where(i => PublishedItems.IsNote(i.identifier) && Safe(i)).ToList();
            if (store == null) return;
            pendingNotes.Remove(store);
            if (notes.Count == 0) return;
            pendingNotes.Add(store, notes);
            ExchangeNotes(store, SupplySave.Read());
        }

        private static bool CanNormalize(GameItem item)
        {
            if (item.identifier != November2026Save.CraftedInjector || !item.state.IsTag(SaveKeys.Origin)) return true;
            var source = MedicineItemAdapter.Field(item, SaveKeys.Origin);
            return source == MedicineOrigin.Self || source == MedicineOrigin.Original || source == MedicineOrigin.Unlicensed;
        }

        internal static bool ExchangeNotes(EmporiumEntry store, SupplyReceipt receipt)
        {
            if (store == null || !pendingNotes.TryGetValue(store, out var notes)) return false;
            var sold = new HashSet<GameItem>(GraphUtils.FindAllChildrenType<GameItem>(store.soldElement));
            var inventory = new HashSet<GameItem>(SessionItems.LegacyInventory(store));
            foreach (var note in notes.ToArray())
            {
                if (!inventory.Contains(note) || !PublishedItems.IsNote(note.identifier)) { notes.Remove(note); continue; }
                if (!sold.Contains(note) && GeneralHelper.IsItemEffectivelyOwned(note)) continue;
                PublishedItems.Rename(note, PublishedItems.Note);
                PublishedItems.ClearTag(note, "PE_RECIPE_BOOK_TIER");
                PublishedItems.ClearTag(note, "PE_OXYMO_FORMULA");
                PublishedItems.ClearTag(note, Exchanged);
                notes.Remove(note);
            }
            if (notes.Count == 0) { pendingNotes.Remove(store); return false; }
            if (receipt == null) return true;
            bool needGuide = notes.Any(n => !n.state.IsTag(Exchanged)) &&
                !inventory.Any(i => i.identifier == MedicineCatalog.GuideItem && !sold.Contains(i) && GeneralHelper.IsItemEffectivelyOwned(i));
            if (needGuide && !Progress.TryDeliverGuide(store, Progress.Opened)) return true;
            receipt.CertificationGuideDelivered = true;
            receipt.GuideDeliveryUnverified = false;
            ReceiptData.Write(SaveKeys.SupplierReceipts, Newtonsoft.Json.JsonConvert.SerializeObject(receipt));
            foreach (var note in notes) note.EnableTag(Exchanged);
            foreach (var note in notes.ToArray())
            {
                note.Destroy();
                notes.Remove(note);
            }
            pendingNotes.Remove(store);
            return true;
        }
    }

    internal static partial class Progress
    {
        static partial void ExchangePendingNotes(SupplyReceipt receipt, ref bool handled) =>
            handled = NovemberSlot.ExchangeNotes(EmporiumEntry.Instance, receipt);
    }
}
