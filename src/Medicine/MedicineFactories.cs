using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    internal static class NativeDrugFactories
    {
        internal static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(MedsItemDirectory), "UnlicensedPhagimycinPill");
            yield return AccessTools.Method(typeof(MedsItemDirectory), "PhagimycinPill");
            yield return AccessTools.Method(typeof(MedsItemDirectory), "HealingSalve");
            yield return AccessTools.Method(typeof(MedsItemDirectory), "SynaprestInjector");
        }

        private static void Postfix(GameItem __result)
        {
            if (Entry.Enabled && __result != null)
            {
                RecipeSpec recipeSpec = RecipeSpec.Find(__result.identifier);
                DoseComposition.InitializeComposition(__result, recipeSpec);
            }
        }
    }

    internal static class OriginalMedicineFactory
    {
        private static void Postfix(GameItem __result) { if (Entry.Enabled) BrandCertification.Factory(__result); }
    }

    // The vanilla factory applies the counterfeit variant after DirectoryMaster.Item has initialized the dose.
    internal static class CounterfeitImmunivaxOrigin
    {
        private static void Postfix(GameItem gameItem)
        {
            if (Entry.Enabled && gameItem?.identifier == Immunivax.ItemId &&
                !Immunivax.IsCrafted(gameItem) && BrandCertification.IsCounterfeitImmunivax(gameItem))
                MedicineItemAdapter.Set(gameItem, BrandCertification.Origin, MedicineOrigin.Unlicensed);
        }
    }
}
