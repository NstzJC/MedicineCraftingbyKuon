using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace MedicineCraftingbyKuon
{
    // Keep the original PixelWindow, panel order, widgets and their inventory bindings.
    internal sealed class MachineWindowLanguage
    {
        private static readonly ConditionalWeakTable<PixelWindow, Action> windows = new ConditionalWeakTable<PixelWindow, Action>();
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
            windows.Add(item.contentWindow, Apply);
            item.contentWindow.openCallback += Apply;
        }

        internal static void Refresh(GameItem item)
        {
            if (item?.contentWindow != null && windows.TryGetValue(item.contentWindow, out var refresh)) refresh();
        }

        internal static void RefreshOpen()
        {
            var visible = WindowsHandler.current?.visibleWindows;
            if (visible == null) return;
            foreach (var window in visible.ToArray())
                if (window != null && windows.TryGetValue(window, out var refresh)) refresh();
        }
    }
}
