using System;
using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal static class SupplyCounterAdapter
    {
        internal static bool Active => Entry.Enabled && PlayerStore.HasInstance;
        internal static int Day => StoreStation.Instance != null ? StoreStation.Instance.dayCounter : 0;
        internal static StoreClient Current => PlayerStore.HasInstance ? PlayerStore.Instance.currentClientInstance?.GetClientBlueprint() : null;
        internal static int VisitCount
        {
            get
            {
                var tracker = PlayerStore.HasInstance ? PlayerStore.Instance.storeClientManager?.permanentClientTracker : null;
                return tracker != null && tracker.TryGetValue("retired_chemist", out int visit) ? visit : 0;
            }
        }


        internal static IEnumerable<GameItem> OwnedItems()
        {
            if (EmporiumEntry.Instance == null)
            {
                return Enumerable.Empty<GameItem>();
            }
            return from item in EmporiumEntry.Instance.GetAllItems()
                where item != null && GeneralHelper.IsItemEffectivelyOwned(item)
                select item;
        }

        internal static bool HasGuide(IEnumerable<GameItem> items) => items.Any(item => item?.identifier == MedicineCatalog.GuideItem);

        internal static IEnumerable<GameItem> OwnedStockItems(List<GameItem> playerItems = null)
        {
            var shop = EmporiumEntry.Instance;
            if (shop == null) return Enumerable.Empty<GameItem>();
            // The doctor's inventory query includes the temporary back counter used during travel.
            // Hireling, recoverable trash and cassette inventories are separate host roots.
            return (playerItems ?? shop.GetAllOwnedItems(false, true))
                .Concat(GraphUtils.FindAllChildrenType<GameItem>(shop.hirelingInv))
                .Concat(GraphUtils.FindAllChildrenType<GameItem>(shop.trashcanInvElement))
                .Concat(GraphUtils.FindAllChildrenType<GameItem>(shop.cassettePlayerElement))
                .Where(item => item != null && item.unitCount > 0 && !GeneralHelper.IsDisplayOnly(item) &&
                    GeneralHelper.IsItemEffectivelyOwned(item));
        }

        internal static bool GuideAvailable() => ModHelper.GetPaperBookIds(Entry.Id).Contains(MedicineCatalog.GuideBook);
        internal static bool IsReadableGuide(GameItem item) =>
            item?.identifier == MedicineCatalog.GuideItem && item.unitCount > 0 && item.IsTag("GUIDE_PAPER_TAG") &&
            item.IsTag("MOD_ID_TAG") && item.GetTagReadonly("MOD_ID_TAG").GetString() == Entry.Id &&
            item.onActivateSlotItemFunc != null && GuideAvailable();

        internal static bool ShouldStockGuide(int tier, IEnumerable<GameItem> owned, IEnumerable<GameItem> counter) =>
            tier >= SupplyRules.GuideTier && !HasGuide(owned) && !HasGuide(counter);

        internal static bool TryPlaceGift(GameGridInventory inventory, GameItem gift, ref bool blocked)
        {
            if (inventory == null) return false;
            var slot = SelectGiftSlot(inventory, gift, inventory.TryFindOneValidInventorySlot(gift));
            if (slot == null) { blocked = true; return false; }
            try
            {
                slot.TryAcceptOnce(1);
            }
            catch (Exception ex)
            {
                Entry.Warn("交付赠品时出错：" + ex.Message);
            }
            return gift.parentInventory != null;
        }

        private static SlotMarker SelectGiftSlot(GameGridInventory inventory, GameItem gift, SlotMarker preferred)
        {
            bool IsDirect(SlotMarker slot) => slot?.inventory == inventory && slot.targetItem == null;
            if (preferred == null) return null;
            if (IsDirect(preferred)) return preferred.numTransfer > 0 ? preferred : null;
            foreach (var position in GiftPlacements(inventory.inventoryShape, gift.modifiedShape))
            {
                var slot = inventory.TryInventorySlot(gift, 1, position);
                if (IsDirect(slot) && slot.numTransfer > 0) return slot;
            }
            return null;
        }

        private static IEnumerable<GridShape> GiftPlacements(GridShape grid, GridShape footprint)
        {
            // Rotation takes precedence over row and column when several direct slots fit.
            var placement = new GridShapeBuilder(footprint);
            for (int rotation = 0; rotation < 4; rotation++)
            {
                placement.SetTransform(0, 0, flipped: false, rotation);
                for (int row = 0; row < grid.height; row++)
                    for (int column = 0; column < grid.width; column++)
                        yield return placement.SetPosition(column, row).Build();
            }
        }

        internal static bool TryOfferItem(string id, out bool blocked)
        {
            blocked = false;
            var item = DirectoryMaster.Item(id);
            if (item == null) return false;
            GeneralHelper.SetItemOwned(item, own: false);
            if (!GraphUtils.CanAccept(EmporiumEntry.Instance.frontInvinvElement, item))
            {
                blocked = true;
                item.Destroy();
                return false;
            }
            if (id == MedicineCatalog.Black) ChemistOfferPrice.Mark(item);
            bool placed = PlayerStore.Instance.TryAddDirectSellingItemToTable(item);
            if (!placed && item.parentInventory == null) item.Destroy();
            return placed;
        }

        internal static bool TryPlaceMachine(DoctorMachineOffer offer, GameGridInventory counter, string id, int width, int height, out bool blocked)
        {
            blocked = false;
            if (!offer.Offer || offer.Placed) return false;
            if (counter.childItems.Any(i => i.identifier == id && !GeneralHelper.IsItemOwned(i)))
            { offer.Placed = true; return true; }
            if (!HasCounterSpace(counter, width, height)) { blocked = true; return false; }
            if (!PlayerStore.Instance.TryAddDirectSellingItemToTable(id)) return false;
            offer.Placed = true;
            return true;
        }

        internal static bool HasCounterSpace(GameGridInventory counter, int width, int height)
        {
            var shape = counter.inventoryShape;
            if (shape == null) return false;
            var blocked = new bool[shape.width,shape.height];
            var items = counter.childItems;
            for (int x=0;x<shape.width;x++)
                for (int y=0;y<shape.height;y++)
                    blocked[x,y] = shape.Get(x,y)!=0 || items.Any(it => it.modifiedShape.Intersects(x,y));
            return Fits(blocked,width,height) || (width != height && Fits(blocked,height,width));
        }
        private static bool Fits(bool[,] blocked,int width,int height)
        {
            for(int x=0;x+width<=blocked.GetLength(0);x++)
                for(int y=0;y+height<=blocked.GetLength(1);y++)
                {
                    bool clear = true;
                    for(int dx=0;clear && dx<width;dx++)
                        for(int dy=0;dy<height;dy++) if(blocked[x+dx,y+dy]) { clear=false; break; }
                    if(clear) return true;
                }
            return false;
        }
    }
}
