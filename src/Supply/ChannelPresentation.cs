using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    internal static class ChannelPresentation
    {
        internal const string Group = Entry.Id + ".Chemist";
        private static readonly ConditionalWeakTable<NetworkUpgrade, DisplayChange> changes =
            new ConditionalWeakTable<NetworkUpgrade, DisplayChange>();

        // Definition rebuilds return fresh objects, sometimes before a PlayerStore exists.
        // Keep each observed instance's old values without keeping discarded dictionaries alive.
        private sealed class DisplayChange
        {
            private readonly string previousGroup, previousTab, previousIcon;
            private readonly bool previousRecommended;
            private readonly Func<string> previousTitle, previousSubtitle, appliedTitle, appliedSubtitle;

            internal DisplayChange(NetworkUpgrade upgrade, int tier)
            {
                previousGroup = upgrade.subtitle;
                previousTab = upgrade.tab;
                previousIcon = upgrade.iconKey;
                previousRecommended = upgrade.recommended;
                previousTitle = upgrade.titleProvider;
                previousSubtitle = upgrade.subtitleProvider;
                appliedTitle = () => L.T("channel_chemist_tier", "化学家 {0}", ChemistUpgrades.Numeral(tier));
                appliedSubtitle = () => L.T("channel_chemist", "化学家");
                upgrade.subtitle = Group;
                upgrade.subtitleProvider = appliedSubtitle;
                upgrade.tab = "";
                upgrade.titleProvider = appliedTitle;
                upgrade.iconKey = ChemistUpgrades.NativeUpgrade;
                upgrade.recommended = false;
            }

            internal void Restore(NetworkUpgrade upgrade)
            {
                if (upgrade.subtitle == Group) upgrade.subtitle = previousGroup;
                if (upgrade.tab == "") upgrade.tab = previousTab;
                if (upgrade.iconKey == ChemistUpgrades.NativeUpgrade) upgrade.iconKey = previousIcon;
                if (!upgrade.recommended) upgrade.recommended = previousRecommended;
                if (ReferenceEquals(upgrade.titleProvider, appliedTitle)) upgrade.titleProvider = previousTitle;
                if (ReferenceEquals(upgrade.subtitleProvider, appliedSubtitle)) upgrade.subtitleProvider = previousSubtitle;
            }
        }

        internal static void Apply(NetworkUpgrade upgrade)
        {
            if (!Entry.Enabled || upgrade == null || changes.TryGetValue(upgrade, out _)) return;
            int tier = ChemistUpgrades.LevelOf(upgrade.id);
            if (tier != 0) changes.GetValue(upgrade, current => new DisplayChange(current, tier));
        }

        internal static void Refresh(Dictionary<string, NetworkUpgrade> upgrades)
        {
            if (upgrades == null || !Entry.Enabled) return;
            foreach (var upgrade in upgrades.Values) Apply(upgrade);
        }

        internal static void RestoreNativeRuntime()
        {
            foreach (var pair in changes) pair.Value.Restore(pair.Key);
            changes.Clear();
        }
    }
    [HarmonyPatch(typeof(NetworkUpgrade), "InitUpgradeDict")]
    internal static class ChemistChannelDefinitions
    {
        private static void Postfix(Dictionary<string, NetworkUpgrade> __result) =>
            ChannelPresentation.Refresh(__result);
    }
}
