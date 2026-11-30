using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    internal static class SmugglerChipStock
    {
        private static readonly FieldInfo pool = AccessTools.Field(typeof(StoreClientListSupplier), "HYPERTECH_SMUGGLER_STOCK");

        // The supplier factory binds its stock and report actions. Follow only its own
        // delegates and identify the stock action by the vanilla pool it reads.
        internal static MethodBase TargetMethod()
        {
            var factory = AccessTools.Method(typeof(StoreClientListSupplier), nameof(StoreClientListSupplier.CreateHypertechSmuggler));
            return PatchProcessor.GetOriginalInstructions(factory)
                .Where(i => i.opcode == OpCodes.Ldftn)
                .Select(i => i.operand).OfType<MethodInfo>().Distinct()
                .Single(method => PatchProcessor.GetOriginalInstructions(method).Any(i => i.LoadsField(pool)));
        }

        private static string[] Stock(string[] normal) => Entry.Enabled && !normal.Contains(CertificationSupplies.ChipId)
            ? normal.Concat(new[] { CertificationSupplies.ChipId }).ToArray() : normal;
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var i in instructions)
            {
                yield return i;
                if (i.LoadsField(pool))
                    yield return CodeInstruction.Call(typeof(SmugglerChipStock), nameof(Stock));
            }
        }
    }
}
