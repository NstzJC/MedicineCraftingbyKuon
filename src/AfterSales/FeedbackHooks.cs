using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    internal static class CertificationSale
    {
        private static void Prefix(GameItem __0, StoreClient __1, int __2) => AfterSaleAdapter.RecordSale(__0, __1);
    }

    internal static class CertificateFeedbackSelection
    {
        [ThreadStatic] internal static bool Selecting;
        private static void Prefix() => Selecting = true;
        private static void Finalizer() => Selecting = false;
    }
    internal static class CertificateFeedbackWeight
    {
        private static void Postfix(GameItem __0, ref int __result)
        {
            if (Entry.Enabled && CertificateFeedbackSelection.Selecting && AfterSaleAdapter.Pending(__0))
                __result = Math.Max(1, __result);
        }
    }

    internal static class CertificateFeedback
    {
        private static void Finalizer() => AfterSaleAdapter.EndFeedback();

        // Join vanilla after it has evaluated the actual medicine, just before it selects note/return/visit.
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var locals = original?.GetMethodBody()?.LocalVariables;
            if (locals == null || locals.Count <= 6 ||
                locals[0].LocalType != typeof(List<string>) ||
                locals[3].LocalType != typeof(bool) || locals[4].LocalType != typeof(bool) ||
                locals[5].LocalType != typeof(bool) || locals[6].LocalType != typeof(int))
                throw new InvalidOperationException("原版药物售后局部变量布局已变化");
            var code = instructions.ToList();
            int branch = code.FindIndex(i => i.LoadsField(AccessTools.Field(typeof(SoldItem), nameof(SoldItem.CanReturnAsBuyer)))) - 3;
            if (branch < 0 || !code[branch].IsLdloc() || code[branch + 2].opcode != OpCodes.Ldarg_1)
                throw new InvalidOperationException("未找到原版药物售后分流");
            var visit = AccessTools.Method(typeof(ChemicalFeedbackHelper), nameof(ChemicalFeedbackHelper.QueueFeedbackClient));
            var note = AccessTools.Method(typeof(ChemicalFeedbackHelper), nameof(ChemicalFeedbackHelper.QueueHandnoteFeedback));
            if (!code.Any(i => i.Calls(visit)) || !code.Any(i => i.Calls(note)))
                throw new InvalidOperationException("未找到原版药物售后来访或纸条回调");
            for (int n = 0; n < code.Count; n++)
            {
                var i = code[n];
                if (n == branch)
                {
                    var first = new CodeInstruction(OpCodes.Ldarg_0);
                    i.MoveLabelsTo(first);
                    yield return first;
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Ldloc_0);
                    for (byte index = 3; index <= 6; index++) yield return new CodeInstruction(OpCodes.Ldloca_S, index);
                    yield return CodeInstruction.Call(typeof(AfterSaleAdapter), nameof(AfterSaleAdapter.Merge));
                }
                if (i.Calls(visit)) i.operand = AccessTools.Method(typeof(CertificationClaims), nameof(CertificationClaims.Queue));
                if (i.Calls(note)) i.operand = AccessTools.Method(typeof(AfterSaleAdapter), nameof(AfterSaleAdapter.Note));
                yield return i;
            }
        }
    }

    internal static class CertificationRefundAmount
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            // The dialog, affordability check and cash transfer all read this captured amount.
            var setEndAction = AccessTools.Method(typeof(Dialogue), nameof(Dialogue.SetEndAction));
            string lastDialogueKey = null;
            int guarded = 0, refundWrites = 0;
            foreach (var i in instructions)
            {
                if (i.opcode == OpCodes.Ldstr && i.operand is string key) lastDialogueKey = key;
                if (i.Calls(setEndAction) &&
                    (lastDialogueKey == "dialog_chem_feedback_goodbye" || lastDialogueKey == "dialog_chem_feedback_refuse_client"))
                {
                    guarded++;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return CodeInstruction.Call(typeof(CertificationClaims), nameof(CertificationClaims.GuardDecision));
                }
                if (i.opcode == OpCodes.Stfld && i.operand is FieldInfo field && field.Name == "refundAmount" && field.FieldType == typeof(int))
                {
                    refundWrites++;
                    var sale = new CodeInstruction(OpCodes.Ldarg_0);
                    i.MoveLabelsTo(sale);
                    yield return sale;
                    yield return CodeInstruction.Call(typeof(AfterSaleAdapter), nameof(AfterSaleAdapter.RefundAmount));
                }
                yield return i;
            }
            if (refundWrites == 0) throw new InvalidOperationException("原版药物售后退款金额写入点已变化");
            if (guarded != 2) throw new InvalidOperationException("未找到原版药物售后退款决策回调");
        }
    }
}
