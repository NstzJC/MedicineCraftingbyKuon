using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    // These hooks run only while a primary operation is unavailable. Their callers
    // consume the original failure result before changing cash, ownership or counts.
    internal static class InventoryTransferGuard
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var max = (MethodInfo)ModReflect.Target(typeof(GameItem), nameof(GameItem.MaxNumRemove));
            int position = -1;
            for (int i = 0; i + 5 < code.Count; i++)
            {
                // Rev13 stores the clamped amount, then returns zero if it is not positive.
                if (!code[i].Calls(max) || code[i + 1].opcode != OpCodes.Call ||
                    (code[i + 2].opcode != OpCodes.Starg_S && code[i + 2].opcode != OpCodes.Starg) ||
                    code[i + 3].opcode != OpCodes.Ldarg_1 || code[i + 4].opcode != OpCodes.Ldc_I4_0 ||
                    (code[i + 5].opcode != OpCodes.Bgt_S && code[i + 5].opcode != OpCodes.Bgt)) continue;
                if (position >= 0) throw new InvalidOperationException("Ambiguous transfer amount");
                position = i + 2;
            }
            if (position < 0) throw new InvalidOperationException("Missing clamped transfer amount");
            code.InsertRange(position, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, ModReflect.Target(typeof(InventoryTransferGuard), nameof(Limit))) });
            return code;
        }

        private static int Limit(int amount, SlotMarker slot)
        {
            var source = slot.item;
            if (!Entry.Enabled || amount <= 0 || source == null) return amount;
            if (slot.targetItem != null)
                return StorePatches.StackFailed && !MedicineStacking.CanStack(source, slot.targetItem) ? 0 : amount;
            return StorePatches.SplitFailed && amount < source.unitCount &&
                (BrandCertification.IsManagedMedicine(source) || MedicineStacking.HasExtractionMark(source)) ? 0 : amount;
        }
    }

    internal static class FastStackGuard
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var mayStack = (MethodInfo)ModReflect.Target(typeof(GameItem), nameof(GameItem.MayStack));
            int matches = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(mayStack))
                {
                    matches++;
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = ModReflect.Target(typeof(FastStackGuard), nameof(CanMerge));
                }
                yield return instruction;
            }
            if (matches != 1) throw new InvalidOperationException("Missing unique fast-stack comparison");
        }

        private static bool CanMerge(GameItem source, GameItem target) =>
            source.MayStack(target) && (!Entry.Enabled || !StorePatches.StackFailed || MedicineStacking.CanStack(source, target));
    }

    internal static class MachinePermitGuard
    {
        private static bool Prefix(GameItem __0, GameSlotInventory __1, ref bool __result)
        {
            if (!Entry.Enabled || __0 == null ||
                ProductionGuards.CanProduce(__0.GetTagReadonly("SELECTED_CHEM_ID_TAG").GetString(), __1?.childItem)) return true;
            __result = false;
            return false;
        }
    }

    internal static class SaleEligibilityGuard
    {
        private static bool Prefix(GameItem __0, ref bool __result)
        {
            if (!StorePatches.TradeBlocked(__0)) return true;
            __result = false;
            return false;
        }
    }

    internal static class SaleCommitGuard
    {
        private static bool Prefix(GameItem __0) => !StorePatches.TradeBlocked(__0);
    }
}
