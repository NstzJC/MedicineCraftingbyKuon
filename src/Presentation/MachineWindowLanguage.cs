using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace MedicineCraftingbyKuon
{
    // Keep the original PixelWindow, panel order, widgets and their inventory bindings.
    internal sealed class MachineWindowLanguage
    {
        private static readonly ConditionalWeakTable<GameItem, Action> windows = new ConditionalWeakTable<GameItem, Action>();
        private readonly List<Action> refreshPanels = new List<Action>();

        internal MachineryPanel Panel(Func<string> caption, PixelElement content, string role)
        {
            var panel = MachineHelper.Panel(caption(), content, role);
            refreshPanels.Add(() => panel.SetLabel(caption()));
            return panel;
        }

        internal void Attach(GameItem item, Action refreshControls)
        {
            void Apply()
            {
                foreach (var refresh in refreshPanels) refresh();
                refreshControls();
            }
            windows.Add(item, Apply);
            item.contentWindow.openCallback += Apply;
        }

        internal static void Refresh(GameItem item)
        {
            if (windows.TryGetValue(item, out var refresh)) refresh();
        }
    }
}
