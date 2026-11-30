using UnityEngine.UI;

namespace MedicineCraftingbyKuon
{
    internal static class ProductionGuards
    {
        internal static bool CanSelect(string id) =>
            RecipeSpec.Find(id) == null || (Entry.Enabled && ChemistUpgrades.IsRecipeUnlocked(id));

        internal static void RefreshChoices(ChemFinisherUIManager manager)
        {
            if (manager == null || manager.LayoutGroup == null) return;
            foreach (var row in manager.LayoutGroup.GetComponentsInChildren<ChemFinishElement>(includeInactive: true))
            {
                if (RecipeSpec.Find(row.identifier) == null) continue;
                if (row.identifier == MedicineCatalog.LicensedPill)
                {
                    row.gameObject.SetActive(false);
                    continue;
                }

                bool unlocked = CanSelect(row.identifier);
                foreach (var button in row.GetComponentsInChildren<Button>(includeInactive: true)) button.interactable = unlocked;
                if (!unlocked && row.dryTMP != null)
                    row.dryTMP.text = Entry.Enabled ? ChemistUpgrades.LockedReason(row.identifier)
                        : L.T("mod_disabled_restart", "专利药制作与认证已停用，请重启游戏。");
            }
        }
    }

    internal static class FinisherOptionsGuard
    {
        private static void Postfix(ChemFinisherUIManager __instance)
        {
            ProductionGuards.RefreshChoices(__instance);
        }
    }

    internal static class FinisherSelectionGuard
    {
        private static bool Prefix(string identifier)
        {
            return ProductionGuards.CanSelect(identifier);
        }
    }

    internal static class FinisherElementGuard
    {
        private static bool Prefix(ChemFinishElement __instance)
        {
            return ProductionGuards.CanSelect(__instance.identifier);
        }
    }

    internal static class FinisherOutputMarking
    {
        private static void Postfix(GameItem chem)
        {
            if (!Entry.Enabled || RecipeSpec.Find(chem?.identifier) is not RecipeSpec recipe) return;
            ChemicalProductHelper.InitChemicalProduct(chem, recipe.Ingredient);
            BrandCertification.MarkOutput(chem);
        }
    }

    internal static class FinisherRecipeGuard
    {
        private static bool Prefix(ChemFinisherRecipe __instance, GameItem container, ref bool __result)
        {
            if (!Entry.Enabled || ProductionGuards.CanSelect(__instance.identifier)) return true;
            __result = false;
            return false;
        }
    }
}
