using System;
using System.Collections.Generic;

namespace MedicineCraftingbyKuon
{
    internal static class SupplyRules
    {
        internal const int GuideTier = 2, SynaprestTier = 4, SynaprestPerVisit = 5;

        internal static bool OfferMachine(int day, bool owned, int slotId, int machineSeed)
        {
            return !owned || DailyRestock(day, slotId, machineSeed);
        }

        // All retries in one save slot and day must see the same offer, including after a reload.
        private static bool DailyRestock(int day, int slotId, int seed)
        {
            int visitSeed = unchecked((slotId + 1) * 73856093 ^ day * 19349663 ^ seed);
            return new Random(visitSeed).Next(100) < 10;
        }

        internal static bool OfferChip(int day, int lastOfferedDay, int slotId) =>
            day > 0 && day != lastOfferedDay && (day % 7 == 1 || DailyRestock(day, slotId, 0x43484950));

        internal static bool PlateUnlocked(string id, int tier) =>
            tier >= GuideTier && (id == MedicineCatalog.CarmichealPlate || id == MedicineCatalog.PastelPlate && tier >= SynaprestTier);

        internal static List<string> Remaining(IEnumerable<string> planned, IEnumerable<string> offered)
        {
            var remaining = new List<string>(planned);
            foreach (string receipt in offered) remaining.Remove(receipt);
            return remaining;
        }
    }
}
