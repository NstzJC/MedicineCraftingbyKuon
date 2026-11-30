using System;

namespace MedicineCraftingbyKuon
{
    internal static class SynaprestReaction
    {
        private static void Prefix(GameItem container, out bool __state) => __state = BottleReaction.Tick(container, Drug.Synaprest);
        private static void Postfix(bool __state, ref int __result)
        {
            if (__state) __result = Math.Max(1, __result);
        }
    }
}
