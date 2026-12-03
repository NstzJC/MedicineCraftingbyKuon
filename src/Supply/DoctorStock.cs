using System.Collections.Generic;
using System.Linq;
using static MedicineCraftingbyKuon.SupplyCounterAdapter;
using static MedicineCraftingbyKuon.SupplySave;
using static MedicineCraftingbyKuon.SupplyRetry;

namespace MedicineCraftingbyKuon
{
    internal static class DoctorStock
    {
        // Other after-hours shops can reuse the inventor's trading mode and stock hooks.
        internal static bool AtDoctor => Active && PlayerStore.Instance.playerLocation == PlayerStore.PlayerLocation.INVENTOR
            && ModHelper.GetCurrentAfterhourLocationId() == AfterhourLocation.DR_JACKSON;

        internal static void PlaceMachines(List<GameItem> playerItems)
        {
            if (!AtDoctor) return;
            SupplyReceipt state = Read();
            if (state == null || EmporiumEntry.Instance?.frontInvinvElement == null) return;
            StockMachines(state, playerItems);
            StockChip(state);
            StockPlates(playerItems);
        }

        internal static void Arrived(string location)
        {
            if (location == AfterhourLocation.DR_JACKSON) ResumeDoctorStock();
        }

        internal static void PlaceStock(List<GameItem> playerItems)
        {
            if (!AtDoctor || EmporiumEntry.Instance?.frontInvinvElement == null) return;
            var state = Read();
            if (state == null) return;
            DoctorGuidePending = state.CertificationGuideDelivered &&
                ShouldStockGuide(ChemistUpgrades.Tier, playerItems ?? OwnedItems(), EmporiumEntry.Instance.frontInvinvElement.childItems);
            RestockDoctor(state, playerItems);
        }

        private static void ResumeDoctorStock()
        {
            if (!AtDoctor || EmporiumEntry.Instance?.frontInvinvElement == null) return;
            var state = Read();
            if (state != null) RestockDoctor(state);
        }

        private static void StockMachines(SupplyReceipt state, List<GameItem> playerItems)
        {
            var counter = EmporiumEntry.Instance?.frontInvinvElement;
            if (counter == null) return;
            int day = Day;
            HashSet<string> owned = null;
            bool Stock(DoctorMachineOffer offer, string id, int width, int height, int seed)
            {
                if (offer.DeferredDay == day) return false;
                bool newDay = offer.Day != day;
                if (newDay)
                {
                    owned ??= new HashSet<string>(OwnedItems().Concat(playerItems ?? Enumerable.Empty<GameItem>())
                        .Where(i => i != null).Select(i => i.identifier));
                    offer.Prepare(day, owned.Contains(id), PlayerStore.Instance.saveSlotId, seed);
                }
                bool placed = TryPlaceMachine(offer, counter, id, width, height, out bool blocked);
                if (blocked) RetryWhenSpaceOpens(ResumeDoctorStock);
                return placed || newDay;
            }
            bool changed = Stock(state.CentrifugeSale ??= new DoctorMachineOffer(), MedicineCatalog.Centrifuge, Centrifuge.GridWidth, Centrifuge.GridHeight, 0x435446);
            changed |= Stock(state.CertifierSale ??= new DoctorMachineOffer(), MedicineCatalog.Certifier, CertificateMachine.GridWidth, CertificateMachine.GridHeight, 0x434552);
            if (changed) Save(state);
        }

        private static void RestockDoctor(SupplyReceipt state, List<GameItem> playerItems = null)
        {
            bool guidePending = DoctorGuidePending;
            CancelRetry();
            StockMachines(state, null);
            StockChip(state);
            var counter = EmporiumEntry.Instance.frontInvinvElement;
            if (guidePending && ShouldStockGuide(ChemistUpgrades.Tier, OwnedItems(), counter.childItems))
            {
                TryOfferItem(MedicineCatalog.GuideItem, out DoctorGuidePending);
                if (DoctorGuidePending) RetryWhenSpaceOpens(ResumeDoctorStock);
            }
            StockPlates(playerItems);
        }

        private static void StockPlates(List<GameItem> playerItems)
        {
            int tier = ChemistUpgrades.Tier;
            if (!MedicineCatalog.Issuers.Any(issuer => issuer.ChemistTier <= tier)) return;
            var counter = EmporiumEntry.Instance.frontInvinvElement;
            var present = new HashSet<string>(OwnedStockItems(playerItems).Select(CompanyPlates.Company));
            foreach (var item in counter.childItems)
                if (item != null && !GeneralHelper.IsDisplayOnly(item)) present.Add(CompanyPlates.Company(item));

            foreach (var issuer in MedicineCatalog.Issuers)
            {
                if (tier < issuer.ChemistTier || present.Contains(issuer.Id)) continue;
                if (!HasCounterSpace(counter, CompanyPlates.PlateCells, CompanyPlates.PlateCells))
                {
                    RetryWhenSpaceOpens(ResumeDoctorStock);
                    return;
                }
                PlayerStore.Instance.TryAddDirectSellingItemToTable(issuer.Plate);
            }
        }

        private static void StockChip(SupplyReceipt state)
        {
            var counter = EmporiumEntry.Instance.frontInvinvElement;
            if (state.ChipDeferredDay == Day || !SupplyRules.OfferChip(Day, state.ChipOfferedDay, PlayerStore.Instance.saveSlotId)) return;
            if (!HasCounterSpace(counter, CertificationSupplies.ChipCells, CertificationSupplies.ChipCells))
            {
                RetryWhenSpaceOpens(ResumeDoctorStock);
                return;
            }
            var chip = CertificationSupplies.CreateChip();
            GeneralHelper.SetItemOwned(chip, false);
            if (PlayerStore.Instance.TryAddDirectSellingItemToTable(chip))
            {
                state.ChipOfferedDay = Day;
                Save(state);
            }
            else if (chip.parentInventory == null) chip.Destroy();
        }

    }
}
