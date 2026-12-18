using System;

namespace MedicineCraftingbyKuon
{
    internal static class ChemicalTypeLabel
    {
        private static bool Prefix(string typeConst, ref string __result)
        {
            if (!Entry.Enabled || typeConst != "CHEMICAL")
            {
                return true;
            }
            __result = L.T("type_chemical", "化学试剂");
            return false;
        }
    }

    internal static class OxymoReaction
    {
        private static void Postfix(GameItem container, ref int __result)
        {
            if (BottleReaction.Tick(container, Drug.Naloxgone)) __result = Math.Max(1, __result);
            if (BottleReaction.Tick(container, Drug.Oxymo)) __result = Math.Max(1, __result);
        }
    }

    internal static class PhagimycinReaction
    {
        private static void Postfix(GameItem container, ref int __result)
        {
            if (BottleReaction.Tick(container, Drug.Phagimycin)) __result = Math.Max(1, __result);
        }
    }

    internal static class ReactionBatchContentsChanged
    {
        internal static void Postfix(GameItem __0)
        {
            if (!Entry.Enabled || __0?.state == null) return;
            var tracked = ReactionRules.TrackedRecipes;
            for (int i = 0; i < tracked.Count; i++)
                BottleReaction.LiquidChanged(__0, tracked[i]);
            GelProcessing.LiquidChanged(__0);
        }
    }

    internal static class ImmunivaxReaction
    {
        private static void Postfix(GameItem container, ref int __result)
        {
            if (BottleReaction.Tick(container, Drug.Immunivax)) __result = Math.Max(1, __result);
        }
    }

    internal static class SalveReaction
    {
        private static void Postfix(GameItem container, ref int __result)
        {
            if (GelProcessing.Separate(container) || BottleReaction.Tick(container, Drug.BlueBlood)) __result = Math.Max(1, __result);
            if (BottleReaction.Tick(container, Drug.Salve)) __result = Math.Max(1, __result);
        }
    }

    internal static class SynaprestReaction
    {
        private static void Prefix(GameItem container, out bool __state) => __state = BottleReaction.Tick(container, Drug.Synaprest);
        private static void Postfix(bool __state, ref int __result)
        {
            if (__state) __result = Math.Max(1, __result);
        }
    }
}
