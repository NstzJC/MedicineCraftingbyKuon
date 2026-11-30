using System;

namespace MedicineCraftingbyKuon
{
    internal static class MedicineRefusal
    {
        private static bool Prefix(StoreClient __instance, GameItem gameItem, ref bool __result)
        {
            if (!TradeAdapter.IsOfferedMedicine(gameItem)) return true;
            var verdict = TradeAdapter.Verdict(MedicineItemAdapter.ReadCredentials(gameItem), TradeAdapter.Buyer(__instance),
                ContrabandHelper.IsContraband(gameItem));
            // Vanilla dereferences the purity feature while checking the grade. A dose awaiting
            // projection can be inspected again when the feature has been restored.
            if (!verdict.RefusesOffer && (!ChemicalProductHelper.HasChemicalPurity(gameItem) ||
                ChemicalProductHelper.GetChemicalFeature(gameItem)?.GetCurrentItemCondition() != null)) return true;
            __result = true;
            return false;
        }
    }

    internal static class MedicineBuyer
    {
        private static bool Prefix(StoreClient __instance, GameItem gameItem, bool ignoreContents,
            Func<GameItem, bool> ___willAcceptItemPreference, ref bool __result)
        {
            if (___willAcceptItemPreference == null || !TradeAdapter.IsOfferedMedicine(gameItem)) return true;
            __result = TradeAdapter.WithinOrder(__instance, gameItem, ___willAcceptItemPreference) && !__instance.IsClientRefusingItem(gameItem, ignoreContents) &&
                ___willAcceptItemPreference(gameItem);
            return false;
        }
    }

    internal static class MedicineBuyerDialogue
    {
        private static void Postfix(StoreClient __instance, ref Func<GameItem, bool> __result)
        {
            if (!Entry.Enabled || __result == null) return;
            var original = __result;
            __result = item => TradeAdapter.IsOfferedMedicine(item) ? __instance.IsClientBuyingThisItem(item) : original(item);
        }
    }
}
