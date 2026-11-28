using System;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal sealed class DoctorMachineOffer
    {
        public int Day = -1;
        public bool Offer;
        public bool Placed;

        internal DoctorMachineOffer Clone() => new DoctorMachineOffer { Day = Day, Offer = Offer, Placed = Placed };

        internal void Prepare(int day, bool owned, int slotId, int machineSeed)
        {
            if (Day == day) return;
            // Reopening a save from just before the visit must yield the same stock, too.
            int seed = unchecked((slotId + 1) * 73856093 ^ day * 19349663 ^ machineSeed);
            Offer = !owned || new Random(seed).Next(100) < 10;
            Placed = false;
            Day = day;
        }
        internal bool TryPlace(GameGridInventory counter, string id, int width, int height)
        {
            if (!Offer || Placed) return false;
            if (counter.childItems.Any(i => i.identifier == id && !GeneralHelper.IsItemOwned(i)))
            { Placed = true; return true; }
            if (!HasCounterSpace(counter, width, height)) return false;
            if (!PlayerStore.Instance.TryAddDirectSellingItemToTable(id)) return false;
            Placed = true;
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