namespace MedicineCraftingbyKuon
{
    internal static class SplitCertifiedBatch
    {
        private static void Postfix(GameItem __instance, GameItem __result)
        {
            if (Entry.Enabled) BrandCertification.Split(__instance, __result);
        }
    }
}
