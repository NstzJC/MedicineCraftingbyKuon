using System;

namespace MedicineCraftingbyKuon
{
    internal static class MedicineRefusal
    {
        private static bool Prefix(StoreClient __instance, GameItem gameItem, ref bool __result)
        {
            if (!TradeAdapter.IsOfferedMedicine(gameItem)) return true;
            if (StorePatches.TradeBlocked(gameItem))
            {
                __result = true;
                return false;
            }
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
            if (StorePatches.TradeBlocked(gameItem))
            {
                __result = false;
                return false;
            }
            if (___willAcceptItemPreference == null || !TradeAdapter.IsOfferedMedicine(gameItem)) return true;
            // 原版命中列名订单会直接接受，兜底分支才询问偏好。外部偏好还可在回调中修改订单。
            // 若在 Postfix 里根据修改后的订单补问，同一件药可能触发两次回调。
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
