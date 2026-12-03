using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal static class SmugglerChipInventory
    {
        internal static bool PlayerHasChip() => SupplyCounterAdapter.OwnedStockItems()
            .Any(item => item.identifier == MedicineCatalog.Chip);
    }
}
