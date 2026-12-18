using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using static MedicineCraftingbyKuon.SupplyCounterAdapter;
using static MedicineCraftingbyKuon.SupplySave;
using static MedicineCraftingbyKuon.SupplyRetry;

namespace MedicineCraftingbyKuon
{
    internal static partial class Progress
    {
        private sealed class Visit
        {
            public int Session = -1;
        }

        private static readonly ConditionalWeakTable<StoreClient, Visit> visits = new ConditionalWeakTable<StoreClient, Visit>();
        private static bool stocking;
        private static int sessionNumber;

        internal static void ResetSession()
        {
            CancelRetry();
            sessionNumber++;
            SupplySave.ResetWarnings();
        }

        internal static void Loaded()
        {
            if (!Active) return;
            ChemistUpgrades.Restore();
            StoreClient current = Current;
            if (current?.identifier == "retired_chemist")
            {
                ConfigureClient(current);
                SupplyReceipt state = Read();
                if (state != null && (current.isIntroduced || current.mainDialogue?.isEndActionExecuted == true || (state.StockDay == Day && state.StockVisit == VisitCount)))
                {
                    BeginStock(visits.GetValue(current, (StoreClient _) => new Visit()));
                }
            }
            if (DoctorStock.AtDoctor) DoctorStock.PlaceStock(null);
            else Opened();
        }

        internal static void Upgraded(string id)
        {
            if (Active && ChemistUpgrades.IsAddedUpgrade(id))
            {
                PharmaGuide.RefreshOpen();
                Opened();
            }
        }

        internal static void Opened()
        {
            if (!Active || stocking || EmporiumEntry.Instance?.frontInvinvElement == null || PlayerStore.Instance.playerLocation != PlayerStore.PlayerLocation.IN_STORE)
            {
                return;
            }
            CancelRetry();
            stocking = true;
            try
            {
                SupplyReceipt state = Read();
                if (state == null) return;
                bool exchanged = false;
                ExchangePendingNotes(state, ref exchanged);
                int tier = ChemistUpgrades.Tier;
                if (!exchanged) DeliverGuide(state, tier);
                if (PlayerStore.Instance.storeState == PlayerStore.StoreState.OPEN)
                {
                    StoreClient current = Current;
                    if (current?.identifier == "retired_chemist" && visits.TryGetValue(current, out var value) && value.Session == sessionNumber)
                    {
                        OfferStock(current, state);
                    }
                }
            }
            finally
            {
                stocking = false;
            }
        }

        static partial void ExchangePendingNotes(SupplyReceipt receipt, ref bool handled);

        private static void DeliverGuide(SupplyReceipt state, int tier)
        {
            if (tier < SupplyRules.GuideTier || state.CertificationGuideDelivered) return;
            bool needsGift = !OwnedItems().Any(IsReadableGuide);
            if (needsGift && state.GuideDeliveryUnverified) return;
            if (needsGift && !TryDeliverGuide(EmporiumEntry.Instance, Opened)) return;
            state.CertificationGuideDelivered = true;
            state.GuideDeliveryUnverified = false;
            Save(state);
            if (needsGift) StoreUIManager.Instance?.Notify(L.T("notify_guide_delivered", "《专利药制作及认证指南》已送达，请查看后柜或随身库存。"), "sec");
        }

        internal static bool TryDeliverGuide(EmporiumEntry store, Action retry)
        {
            if (!GuideAvailable()) return false;
            var guide = DirectoryMaster.Create<GameItem>(MedicineCatalog.GuideItem);
            // A matching SKU alone can be a shell from an unavailable or replaced book factory.
            if (!IsReadableGuide(guide))
            {
                if (guide != null && guide.parentInventory == null) guide.Destroy();
                return false;
            }
            GeneralHelper.SetItemOwned(guide);
            bool blocked = false;
            if (TryPlaceGift(store.backInvinvElement, guide, ref blocked) || TryPlaceGift(store.invElement, guide, ref blocked))
                return true;
            if (guide.parentInventory == null) guide.Destroy();
            if (blocked && retry != null) RetryWhenSpaceOpens(retry);
            return false;
        }

        internal static void ConfigureClient(StoreClient client)
        {
            if (!Active || client == null || client.identifier != "retired_chemist" || visits.TryGetValue(client, out var _))
            {
                return;
            }
            Visit visit = new Visit();
            visits.Add(client, visit);
            client.clientIntent = StoreClient.ClientIntent.SELLNBUY;
            client.OnDismiss += () =>
            {
                visit.Session = -1;
                if (Current == client) { CancelRetry(); Opened(); }
            };
            Dialogue dialogue = client.mainDialogue;
            if (dialogue == null) return;
            // Vanilla places its equipment in the first line's end action; reserve the plate slots first.
            var usualStock = dialogue.endAction;
            dialogue.endAction = () =>
            {
                try
                {
                    if (!stocking && Active && Current == client && EmporiumEntry.Instance?.frontInvinvElement != null)
                    {
                        // Placing a plate can fire Opened before its receipt is saved.
                        stocking = true;
                        try
                        {
                            var receipt = BeginStock(visit);
                            OfferStock(client, receipt, platesOnly: true);
                        }
                        finally { stocking = false; }
                    }
                }
                catch (Exception ex) { Entry.Warn("化学家优先供货失败：" + ex.Message); }
                usualStock?.Invoke();
            };
            while (dialogue.nextDialogue != null)
            {
                dialogue = dialogue.nextDialogue;
            }
            dialogue.endAction += () =>
            {
                if (!stocking && Active && Current == client)
                {
                    if (visit.Session != sessionNumber) BeginStock(visit);
                    Opened();
                }
            };
        }

        private const string SynaprestInjector = MedicineCatalog.Black;
        private static readonly string[] ChemistStock = MedicineCatalog.Issuers.Select(i => i.Plate).Append(MedicineCatalog.GuideItem).ToArray();

        private static bool ShouldStockItem(string id, int tier)
        {
            if (tier < SupplyRules.GuideTier) return false;
            if (id == SynaprestInjector) return tier >= SupplyRules.SynaprestTier;
            if (id == MedicineCatalog.GuideItem)
                return ShouldStockGuide(tier, OwnedItems(), EmporiumEntry.Instance.frontInvinvElement.childItems);
            return SupplyRules.PlateUnlocked(id, tier) && !OwnedItems().Any(item => item.identifier == id);
        }

        private static SupplyReceipt BeginStock(Visit visit)
        {
            SupplyReceipt state = Read();
            if (state == null) return null;
            visit.Session = sessionNumber;
            if (state.DeferredStockDay == Day && state.DeferredStockVisit == VisitCount) return state;
            bool changed = state.StockDay != Day || state.StockVisit != VisitCount;
            if (changed)
            {
                state.StockDay = Day;
                state.StockVisit = VisitCount;
                state.DeferredStockDay = state.DeferredStockVisit = -1;
                state.StockTier = ChemistUpgrades.Tier;
                state.StockItemIds = NewVisitPlan(state.StockTier, ShouldStockItem);
                state.StockOfferedIds = new List<string>();
                state.StockCancelledIds = new List<string>();
                state.StockDone = state.StockItemIds.Count == 0;
            }
            if (changed) Save(state);
            return state;
        }

        private static List<string> NewVisitPlan(int tier, Func<string, int, bool> eligible)
        {
            var plan = ChemistStock.Where(id => eligible(id, tier)).ToList();
            if (tier >= SupplyRules.SynaprestTier)
                plan.AddRange(Enumerable.Repeat(SynaprestInjector, SupplyRules.SynaprestPerVisit));
            return plan;
        }

        private static void OfferStock(StoreClient client, SupplyReceipt state, bool platesOnly = false)
        {
            if (!Active || Current != client || PlayerStore.Instance.storeState != PlayerStore.StoreState.OPEN)
            {
                return;
            }
            if (state == null || state.StockDone || state.StockTier < 2 || state.StockDay != Day || state.StockVisit != VisitCount ||
                state.DeferredStockDay == Day && state.DeferredStockVisit == VisitCount)
            {
                return;
            }
            FillChemistCounter(state, (id, tier) =>
            {
                bool placed = TryOfferItem(id, out bool blocked);
                if (blocked) RetryWhenSpaceOpens(Opened);
                return placed;
            }, platesOnly, ShouldStockItem);
        }

        private static void FillChemistCounter(SupplyReceipt state, Func<string, int, bool> offer, bool platesOnly,
            Func<string, int, bool> eligible)
        {
            var remaining = SupplyRules.Remaining(state.StockItemIds, state.StockOfferedIds.Concat(state.StockCancelledIds));
            var blocked = new HashSet<string>();
            foreach (string stockItemId in remaining)
            {
                if (platesOnly && !SupplyRules.PlateUnlocked(stockItemId, state.StockTier)) continue;
                if (blocked.Contains(stockItemId)) continue;
                if (eligible != null && !eligible(stockItemId, state.StockTier))
                {
                    state.StockCancelledIds.Add(stockItemId);
                    Save(state);
                    continue;
                }
                if (!offer(stockItemId, state.StockTier))
                {
                    blocked.Add(stockItemId);
                    continue;
                }
                state.StockOfferedIds.Add(stockItemId);
                Save(state);
            }
            if (platesOnly || blocked.Count > 0) return;
            state.StockDone = true;
            Save(state);
        }
    }

    internal static class RetiredChemistExpansion
    {
        private static void Postfix(StoreClient __result)
        {
            if (Entry.Enabled && __result != null)
            {
                Progress.ConfigureClient(__result);
            }
        }
    }
}
