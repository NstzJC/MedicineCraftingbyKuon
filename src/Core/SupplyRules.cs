using System;
using System.Collections.Generic;

namespace MedicineCraftingbyKuon
{
    internal static class SupplyRules
    {
        internal const int GuideTier = 2, SynaprestTier = 4, SynaprestPerVisit = 5;

        internal static bool OfferMachine(int day, bool owned, int slotId, int machineSeed)
        {
            int seed = unchecked((slotId + 1) * 73856093 ^ day * 19349663 ^ machineSeed);
            return !owned || new Random(seed).Next(100) < 10;
        }

        internal static bool OfferMondayChip(int day, int lastOfferedDay) => day % 7 == 1 && day != lastOfferedDay;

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
