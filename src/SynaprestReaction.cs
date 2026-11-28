using System;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    // This is the first native bottle reaction. Match ingredients before heat or another recipe can consume them.
    [HarmonyPatch(typeof(ChemicalHelper), nameof(ChemicalHelper.HandleMicrobeHeat))]
    internal static class SynaprestReaction
    {
        internal const string Fanta = "fanta";
        internal const string Immunivax = "pe_immunivax";
        internal const string Microbe = "microbe";
        internal const string Extract = "nightmare_extract";
        internal const string Product = "synaprest";

        private static readonly string FantaPart = Part(Fanta);
        private static readonly string ImmunivaxPart = Part(Immunivax);
        private static readonly string MicrobePart = Part(Microbe);
        private static readonly string ExtractPart = Part(Extract);
        private static readonly string ProductPart = Part(Product);
        private static string Part(string id) => "CURRENT_PART_" + id.ToUpperInvariant();

        private static void Prefix(GameItem container, out bool __state)
        {
            __state = false;
            if (!Entry.Enabled || container == null || !container.IsTag("LIQUID_CONTAINER_TAG")) return;
            int fanta = ProportionalBatch.Amount(container, FantaPart);
            if (fanta <= 0) return;

            int immunivax = ProportionalBatch.Amount(container, ImmunivaxPart);
            int microbe = ProportionalBatch.Amount(container, MicrobePart);
            int extract = ProportionalBatch.Amount(container, ExtractPart);
            int matched = Math.Min(Math.Min(fanta, immunivax), Math.Min(microbe, extract));
            if (matched <= 0 || !Progress.IsRecipeUnlocked("black_injector")) return;

            int product = ProportionalBatch.Amount(container, ProductPart);
            int amount = Math.Min(matched, (int.MaxValue - product) / 4);
            if (amount <= 0) return;
            container.ModifyTag(FantaPart, t => t.Enable().SetInt(fanta - amount), skipValidate: true);
            container.ModifyTag(ImmunivaxPart, t => t.Enable().SetInt(immunivax - amount), skipValidate: true);
            container.ModifyTag(MicrobePart, t => t.Enable().SetInt(microbe - amount), skipValidate: true);
            container.ModifyTag(ExtractPart, t => t.Enable().SetInt(extract - amount), skipValidate: true);
            container.ModifyTag(ProductPart, t => t.Enable().SetInt(product + 4 * amount));
            __state = true;
        }

        private static void Postfix(bool __state, ref int __result)
        {
            if (__state) __result = Math.Max(1, __result);
        }
    }
}
