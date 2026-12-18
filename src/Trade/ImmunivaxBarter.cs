using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    internal static class ImmunivaxBarter
    {
        private static bool Applies(ExchangeBarter order) => Entry.Enabled && order.identifier == "immunivax_barter";
        internal static bool Paused(ExchangeBarter order) => Applies(order) && !StorePatches.ExchangeFiltersReady;

        // Both preview and payment select the first unused match for each material. Filter the candidates
        // before selection so a weak dose cannot hide a qualifying one later in the bin.
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var inventory = AccessTools.Method(typeof(GraphUtils), nameof(GraphUtils.FindAllChildrenType))
                .MakeGenericMethod(typeof(GameItem));
            int index = code.FindIndex(op => op.Calls(inventory));
            if (index < 0 || code.FindLastIndex(op => op.Calls(inventory)) != index)
                throw new InvalidOperationException("Expected one item inventory traversal in barter selection");

            code.Insert(index + 1, new CodeInstruction(OpCodes.Ldarg_0));
            code.Insert(index + 2, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ImmunivaxBarter), nameof(FilterCandidates))));
            return code;
        }

        private static List<GameItem> FilterCandidates(List<GameItem> candidates, ExchangeBarter order)
        {
            if (!Applies(order)) return candidates;
            return candidates?.FindAll(IsEligible);
        }

        private static bool IsEligible(GameItem item)
        {
            if (item?.identifier != MedicineCatalog.Pink) return true;
            if (!ChemistryRegistry.CanUseDose(item) ||
                item.GetTagReadonly(DoseComposition.ActiveIngredientTag).GetString() != Liquids.Oxymo) return false;
            return TradeRules.AcceptsOxymoForImmunivax(item.GetTagReadonly(Liquids.OxymoPart).GetInt(),
                ChemicalHelper.GetTotalVolume(item));
        }
    }

    internal static class ImmunivaxPreviewGuard
    {
        private static bool Prefix(ExchangeBarter __instance, ref List<GameItem> __result)
        {
            if (!ImmunivaxBarter.Paused(__instance)) return true;
            __result = new List<GameItem>();
            return false;
        }
    }

    internal static class ImmunivaxPaymentGuard
    {
        // Skipping leaves the native bool result false, and also covers legacy void Accept().
        private static bool Prefix(ExchangeBarter __instance) => !ImmunivaxBarter.Paused(__instance);
    }
}
