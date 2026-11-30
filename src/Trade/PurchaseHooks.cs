using System;

namespace MedicineCraftingbyKuon
{
    internal static class MedicineRefusal
    {
        private static bool Prefix(StoreClient __instance, GameItem gameItem, bool ignoreContents, ref bool __result)
        {
            if (!TradeAdapter.RefusesBeforeInspection(__instance, gameItem, ignoreContents)) return true;
            __result = true;
            return false;
        }

        private static void Postfix(GameItem gameItem, Func<GameItem, bool> ___willAcceptItemPreference, ref bool __result)
        {
            if (!__result) __result = TradeAdapter.FailsIndividualPreference(gameItem, ___willAcceptItemPreference);
        }
    }

    internal static class MedicineBuyer
    {
        private static bool Prefix(StoreClient __instance, GameItem gameItem, bool ignoreContents, ref bool __result)
        {
            if (TradeAdapter.ReferenceId(gameItem) == null) return true;
            // MedicineRefusal asks for the vanilla SKU first and then inspects this particular dose.
            __result = !__instance.IsClientRefusingItem(gameItem, ignoreContents);
            return false;
        }
    }

    internal static class MedicineBuyerDialogue
    {
        private static void Postfix(StoreClient __instance, ref Func<GameItem, bool> __result)
        {
            if (!Entry.Enabled || __result == null) return;
            var original = __result;
            __result = item => TradeAdapter.ReferenceId(item) != null ? __instance.IsClientBuyingThisItem(item) : original(item);
        }
    }
}
