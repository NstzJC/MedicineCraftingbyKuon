using System.Collections.Generic;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    internal static class ChannelPresentation
    {
        internal const string Group = Entry.Id + ".Chemist";

        internal static void Apply(NetworkUpgrade upgrade)
        {
            if (!Entry.Enabled || upgrade == null)
            {
                return;
            }
            int tier = ChemistUpgrades.LevelOf(upgrade.id);
            if (tier != 0)
            {
                upgrade.subtitle = Group;
                upgrade.subtitleProvider = () => L.T("channel_chemist", "化学家");
                upgrade.tab = "";
                upgrade.titleProvider = () => L.T("channel_chemist_tier", "化学家 {0}", ChemistUpgrades.Numeral(tier));
                upgrade.iconKey = ChemistUpgrades.NativeUpgrade;
                upgrade.recommended = false;
            }
        }

        internal static void Refresh(Dictionary<string, NetworkUpgrade> upgrades)
        {
            if (upgrades == null || !Entry.Enabled) return;
            foreach (var upgrade in upgrades.Values) Apply(upgrade);
        }

        internal static void RestoreNativeRuntime()
        {
            if (PlayerStore.HasInstance && PlayerStore.Instance.networkUpgrade != null && PlayerStore.Instance.networkUpgrade.TryGetValue(ChemistUpgrades.NativeUpgrade, out var value) && value.subtitle == Group)
            {
                value.subtitle = "Referral";
                value.subtitleProvider = null;
                value.titleProvider = null;
                value.tab = "";
                value.iconKey = null;
            }
        }
    }
    [HarmonyPatch(typeof(NetworkUpgrade), "InitUpgradeDict")]
    internal static class ChemistChannelDefinitions
    {
        private static void Postfix(Dictionary<string, NetworkUpgrade> __result) =>
            ChannelPresentation.Refresh(__result);
    }
}
