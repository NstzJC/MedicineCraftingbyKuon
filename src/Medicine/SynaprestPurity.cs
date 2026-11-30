using System;
using System.Runtime.CompilerServices;
using DoseCheck = System.Func<GameItem, GameInventory, SlotMarker, bool>;
using DoseAction = System.Action<GameItem, GameInventory, SlotMarker>;

namespace MedicineCraftingbyKuon
{
    internal static class SynaprestPurity
    {
        private sealed class DoseControls
        {
            private DoseCheck can, may;
            private DoseAction activate;

            // Each replacement closes over the delegate it found. If another mod chains our
            // older delegate, that chain still reaches its original end after a later rebind.
            private static T Install<T>(T current, ref T installed, Func<T, T> wrap) where T : Delegate
            {
                if (installed == null || current != installed)
                    installed = wrap(current);
                return installed;
            }

            internal void Attach(GameItem item)
            {
                item.canActivateSlotItemFunc = Install(item.canActivateSlotItemFunc, ref can, GuardCheck);
                item.mayActivateSlotItemFunc = Install(item.mayActivateSlotItemFunc, ref may, GuardCheck);
                item.onActivateSlotItemFunc = Install(item.onActivateSlotItemFunc, ref activate, GuardAction);
            }

            private static DoseCheck GuardCheck(DoseCheck previous) =>
                (item, inventory, slot) => IsBlackInjector(item) ? CanUse(item) : previous?.Invoke(item, inventory, slot) == true;

            private static DoseAction GuardAction(DoseAction previous) => (item, inventory, slot) =>
            {
                if (IsBlackInjector(item)) UseDose(item);
                else previous?.Invoke(item, inventory, slot);
            };
        }

        private static void UseDose(GameItem item)
        {
            var reason = DisabledReason(item);
            if (reason != null)
            {
                StoreUIManager.Instance?.Notify(L.T("synaprest_cannot_use", "无法使用黑针：{0}", reason), "sec");
                return;
            }
            PlayerStore.Instance.healthData.RemoveOneRandomAddiction();
            DoseComposition.ConsumeOne(item);
        }

        private const string ItemId = MedicineCatalog.Black;

        private static double MinimumPurity => Settings.Current.Drugs[Drug.Synaprest].MinimumPurity;

        private static readonly ConditionalWeakTable<GameItem, DoseControls> bindings = new ConditionalWeakTable<GameItem, DoseControls>();

        private static void Postfix(GameItem gameItem)
        {
            if (Entry.Enabled && !TradeAdapter.CreatingReference && gameItem != null)
            {
                Bind(gameItem);
            }
        }

        private static bool IsBlackInjector(GameItem item)
        {
            return item?.identifier == MedicineCatalog.Black;
        }

        internal static void Bind(GameItem item) => bindings.GetOrCreateValue(item).Attach(item);

        private static bool HasPlayer()
        {
            if (!PlayerStore.HasInstance) return false;
            var player = PlayerStore.Instance;
            return player.healthData != null && player.startingPerks != null;
        }

        private static bool CanUse(GameItem item)
        {
            return CheckUse(item) == UseIssue.None;
        }

        internal static bool HasRecipeComposition(GameItem item) =>
            item?.IsTag(DoseComposition.ActiveIngredientTag) == true &&
            DoseComposition.Matches(item, RecipeSpec.Find(ItemId)?.Ingredient);

        internal static bool HasEffectivePurity(GameItem item) =>
            HasRecipeComposition(item) && DoseComposition.Reaches(item, MinimumPurity);

        private enum UseIssue { None, OtherItem, Disabled, MissingPlayer, NotInInventory, NotOwned, MissingIngredient, LowPurity, NoAddiction }

        private static UseIssue CheckUse(GameItem item)
        {
            if (!IsBlackInjector(item)) return UseIssue.OtherItem;
            if (!Entry.Enabled) return UseIssue.Disabled;
            if (!HasPlayer()) return UseIssue.MissingPlayer;
            if (item.unitCount <= 0 || item.parentInventory == null) return UseIssue.NotInInventory;
            if (!GeneralHelper.IsItemOwned(item)) return UseIssue.NotOwned;
            if (!HasRecipeComposition(item)) return UseIssue.MissingIngredient;
            if (!DoseComposition.Reaches(item, MinimumPurity)) return UseIssue.LowPurity;
            if (!HealthData.CanUseSynaprest()) return UseIssue.NoAddiction;
            return UseIssue.None;
        }

        private static string DisabledReason(GameItem item) => CheckUse(item) switch
        {
            UseIssue.OtherItem => L.T("synaprest_err_not_black", "不是黑针。"),
            UseIssue.Disabled => L.T("synaprest_err_disabled", "专利药制作与认证已停用，请重启游戏后再使用黑针。"),
            UseIssue.MissingPlayer => L.T("synaprest_err_no_save", "尚未进入有效存档。"),
            UseIssue.NotInInventory => L.T("synaprest_err_not_in_inv", "药品不在可用库存中。"),
            UseIssue.NotOwned => L.T("synaprest_err_not_owned", "需要先拥有这份药品。"),
            UseIssue.MissingIngredient => L.T("synaprest_err_no_comp", "缺少塞纳普斯成分或纯度记录。"),
            UseIssue.LowPurity => L.T("synaprest_err_low_purity", "纯度不足{0}%。", MinimumPurity.ToString("g", L.NumberCulture)),
            UseIssue.NoAddiction => L.T("synaprest_err_no_addiction", "当前没有可治疗的成瘾。"),
            _ => null
        };

        internal static void Tooltip(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || !IsBlackInjector(item) || (!Entry.Enabled && !bindings.TryGetValue(item, out var _)))
            {
                return;
            }
            builder.AddLine(L.T("synaprest_tip_effect", "纯度至少{0}%时，可随机解除一项现有成瘾；每次消耗1份。", MinimumPurity.ToString("g", L.NumberCulture)));
            if (HasRecipeComposition(item))
            {
                double purity = ChemicalProductHelper.GetPurity(item);
                if (!double.IsNaN(purity) && !double.IsInfinity(purity))
                {
                    builder.AddLine(L.T("synaprest_tip_purity", "当前纯度：{0}%", purity.ToString("0.##", L.NumberCulture)));
                }
            }
            string text = DisabledReason(item);
            if (text != null)
            {
                builder.AddLine(L.T("synaprest_tip_blocked", "无法使用：{0}", text));
            }
        }
    }
}
