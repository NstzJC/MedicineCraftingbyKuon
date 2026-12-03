using UnityEngine.UI;

namespace MedicineCraftingbyKuon
{
    internal static class ProductionGuards
    {
        private enum Block { None, Disabled, LicensedPill, MissingStore, Waiting, Marking, Definition }

        private static Block Check(RecipeSpec recipe)
        {
            if (!Entry.Enabled) return Block.Disabled;
            if (recipe.Id == MedicineCatalog.LicensedPill) return Block.LicensedPill;
            if (!PlayerStore.HasInstance) return Block.MissingStore;
            if (!ChemistryRegistry.IngredientsReady) return Block.Waiting;
            if (recipe.Item.Company != null && StorePatches.MarkingFailed) return Block.Marking;
            return ChemistryRegistry.HasProductionDefinition(recipe) ? Block.None : Block.Definition;
        }

        internal static bool TryGetBlockReason(string id, out string reason)
        {
            var recipe = RecipeSpec.Find(id);
            reason = null;
            if (recipe == null) return false;
            reason = Check(recipe) switch {
                Block.Disabled => L.T("mod_disabled_restart", "专利药制作与认证已停用，请重启游戏。"),
                Block.LicensedPill => L.T("locked_licensed_pill", "请先制作无证噬菌霉素片，再用药品认证机办理认证。操作见《专利药制作及认证指南》。"),
                Block.Waiting => Entry.ChemistryFailed ? L.T("locked_chemistry_failed", "化学系统初始化失败，请重启游戏。") : "…",
                Block.MissingStore => L.T("locked_need_save", "载入存档并启用专利药制作与认证后可用。"),
                Block.Marking => L.T("locked_marking_unavailable", "无法记录成品来源，专利药成型暂不可用。"),
                Block.Definition => L.T("locked_definition_conflict", "药品或液体定义冲突，暂不可成型。"),
                _ => null
            };
            return true;
        }

        internal static bool CanSelect(string id) => RecipeSpec.Find(id) is not RecipeSpec recipe || Check(recipe) == Block.None;

        internal static bool CanProduce(string id, GameItem container) =>
            RecipeSpec.Find(id) == null || CanSelect(id) && ChemistryRegistry.CanReadContents(container);

        internal static void RefreshChoices(ChemFinisherUIManager manager)
        {
            if (manager == null || manager.LayoutGroup == null) return;
            foreach (var row in manager.LayoutGroup.GetComponentsInChildren<ChemFinishElement>(includeInactive: true))
            {
                if (!TryGetBlockReason(row.identifier, out var reason)) continue;
                if (row.identifier == MedicineCatalog.LicensedPill)
                {
                    row.gameObject.SetActive(false);
                    continue;
                }

                bool unlocked = reason == null;
                foreach (var button in row.GetComponentsInChildren<Button>(includeInactive: true)) button.interactable = unlocked;
                if (!unlocked && row.dryTMP != null)
                    row.dryTMP.text = reason;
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
