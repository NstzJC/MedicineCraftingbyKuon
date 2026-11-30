using System;
using System.Collections.Generic;
using System.Linq;
using static MedicineCraftingbyKuon.SupplyCounterAdapter;

namespace MedicineCraftingbyKuon
{
    internal static class ChemistUpgrades
    {
        internal const string NativeUpgrade = "RETIRED_CHEMIST";

        private static readonly string[] UpgradeIds = { NativeUpgrade, MedicineCatalog.UpgradeII, MedicineCatalog.UpgradeIII, MedicineCatalog.UpgradeIV };

        private static readonly string[] Roman = new[] { "", "I", "II", "III", "IV" };

        internal static int LevelOf(string id) => Array.IndexOf(UpgradeIds, id) + 1;
        internal static string Numeral(int tier) => Roman[tier];
        internal static bool IsAddedUpgrade(string id) => id != NativeUpgrade && UpgradeIds.Contains(id);

        internal static int Tier
        {
            get
            {
                if (!Active) return 0;
                int unlocked = 0;
                foreach (var upgrade in UpgradeIds)
                {
                    if (!HasUpgrade(upgrade)) break;
                    unlocked++;
                }
                return unlocked;
            }
        }

        private static bool HasUpgrade(string id)
        {
            if (PlayerStore.HasInstance && PlayerStore.Instance.networkUpgrade != null && PlayerStore.Instance.networkUpgrade.TryGetValue(id, out var value) && value != null)
            {
                return value.IsUnlocked();
            }
            return false;
        }

        internal static void RegisterUpgrades()
        {
            // Rev13's registration API creates PlayerStore if called before a game exists.
            if (!PlayerStore.HasInstance) return;
            for (int i = 2; i <= UpgradeIds.Length; i++)
            {
                int level = i;
                string[] prerequisites = { UpgradeIds[i - 2] };
                ModHelper.AddNetworkUpgrade(Entry.Id, UpgradeIds[i - 1], Settings.Current.UpgradeCosts[i - 2], ChannelPresentation.Group, () => L.T("channel_chemist_tier", "化学家 {0}", Roman[level]), () => UpgradeDescription(level), null, "", NativeUpgrade, prerequisites, 0, () => L.T("channel_chemist", "化学家"));
            }
        }

        internal static void Restore()
        {
            if (!Active) return;
            for (int i = 2; i <= UpgradeIds.Length; i++)
            {
                NetworkUpgrade networkUpgrade = ModHelper.GetNetworkUpgrade(UpgradeIds[i - 1]);
                if (networkUpgrade != null)
                {
                    networkUpgrade.cost = Settings.Current.UpgradeCosts[i - 2];
                    networkUpgrade.prerequisite = new List<string> { UpgradeIds[i - 2] };
                    networkUpgrade.isRepeatable = false;
                    networkUpgrade.cooldownCurrent = (networkUpgrade.cooldownDuration = 0);
                }
            }
            ChannelPresentation.Refresh(PlayerStore.Instance.networkUpgrade);
        }

        private static string UpgradeDescription(int tier)
        {
            return tier switch
            {
                2 => L.T("upgrade_chemist_2", "获赠《专利药制作及认证指南》，解锁噬菌霉素片和奥克西莫配方。化学家出售卡迈克尔母版。指南丢失后可向化学家或博士补购。"),
                3 => L.T("upgrade_chemist_3", "指南新增南丁格尔软膏和免疫宁配方。药品认证机可向博士购买。可使用通用模组提高机器质量。"),
                _ => L.T("upgrade_chemist_4", "指南新增塞纳普斯配方。化学家开始出售帕斯泰尔母版，每次来访另售 {0} 支原厂塞纳普斯注射器。", SupplyRules.SynaprestPerVisit),
            };
        }

        internal static bool IsRecipeUnlocked(string id)
        {
            if (id == MedicineCatalog.LicensedPill) return false;
            var recipe = RecipeSpec.Find(id);
            return recipe == null || Tier >= recipe.Tier;
        }

        internal static string LockedReason(string id)
        {
            if (id == MedicineCatalog.LicensedPill)
            {
                return L.T("locked_licensed_pill", "请先制作无证噬菌霉素片，再用药品认证机办理认证。操作见《专利药制作及认证指南》。");
            }
            if (IsRecipeUnlocked(id))
            {
                return null;
            }
            if (!Active)
            {
                return L.T("locked_need_save", "载入存档并启用专利药制作与认证后可用。");
            }
            var recipe = RecipeSpec.Find(id);
            return L.T("locked_need_tier", "先升至退休化学家 {0}。", Roman[recipe.Tier]);
        }

    }
}
