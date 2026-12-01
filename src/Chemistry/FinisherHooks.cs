using UnityEngine.UI;

namespace MedicineCraftingbyKuon
{
    internal static class ProductionGuards
    {
        internal static bool CanSelect(string id)
        {
            var recipe = RecipeSpec.Find(id);
            return recipe == null || Entry.Enabled && ChemistUpgrades.IsRecipeUnlocked(id) &&
                (recipe.Item.Company == null || !StorePatches.MarkingFailed) && ChemistryRegistry.HasProductionDefinition(recipe);
        }

        internal static bool CanProduce(string id, GameItem container) =>
            RecipeSpec.Find(id) == null || CanSelect(id) && ChemistryRegistry.CanReadContents(container);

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
                    row.dryTMP.text = !Entry.Enabled ? L.T("mod_disabled_restart", "专利药制作与认证已停用，请重启游戏。")
                        : ChemistUpgrades.LockedReason(row.identifier) ??
                            (StorePatches.MarkingFailed && RecipeSpec.Find(row.identifier).Item.Company != null
                                ? L.T("locked_marking_unavailable", "无法记录成品来源，专利药成型暂不可用。")
                                : L.T("locked_definition_conflict", "药品或液体定义冲突，暂不可成型。"));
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
        // Rev13 的成型按钮在转移成分后、首次投递前调用 IntroduceImpurity。若改挂投递处，
        // 要复验其他 MOD 包装投递的情况。成品只标记一次，也可能尝试投递两次（AuditScopedFinisher）。
        private static void Postfix(GameItem chem)
        {
            if (!Entry.Enabled || RecipeSpec.Find(chem?.identifier) is not RecipeSpec recipe) return;
            // A foreign hook may replace registration after the button has already spent
            // its inputs. The provenance of this output does not depend on the current registry.
            if (ChemistryRegistry.HasProductionDefinition(recipe) && ChemistryRegistry.CanUseDose(chem))
                ChemicalProductHelper.InitChemicalProduct(chem, recipe.Ingredient);
            BrandCertification.MarkOutput(chem);
        }
    }

    internal static class FinisherRecipeGuard
    {
        private static bool Prefix(ChemFinisherRecipe __instance, GameItem container, ref bool __result)
        {
            var spec = RecipeSpec.Find(__instance.identifier);
            if (!Entry.Enabled || spec == null || ChemistryRegistry.MatchesRecipe(__instance, spec) &&
                ProductionGuards.CanProduce(__instance.identifier, container)) return true;
            __result = false;
            return false;
        }
    }
}
