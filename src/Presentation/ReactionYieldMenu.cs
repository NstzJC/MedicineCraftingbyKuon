using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using static MedicineCraftingbyKuon.ReactionYieldSettings;

namespace MedicineCraftingbyKuon
{
    internal static class ReactionYieldMenu
    {
        private static readonly ConditionalWeakTable<CustomUIElement, Action> bindings = new ConditionalWeakTable<CustomUIElement, Action>();

        internal static void LocalizeWindow(CustomUIWindow window)
        {
            window.Get("section_" + Section)?.SetText(L.T("yield_section", "反应产率"));
            var total = window.Get(Key);
            if (total != null) bindings.GetValue(total, slider => Bind(window, slider))();
        }

        private static decimal Percent(decimal value) => Math.Round(Math.Max(ReactionYield.Minimum,
            Math.Min(ReactionYield.Maximum, value)), MidpointRounding.AwayFromZero);

        private static Action Bind(CustomUIWindow window, CustomUIElement total)
        {
            var rows = new List<CustomUIElement>();
            Action sync = () => { };
            EditableSlider.Bind(window, total, Percent, percentage: true, changed: _ => sync());
            foreach (var entry in Rows)
            {
                var slider = window.Get(entry.Rate.Key);
                var follow = window.Get(entry.Follow.Key);
                if (slider == null || follow == null) continue;
                rows.Add(slider);
                var refresh = EditableSlider.Bind(window, slider, Percent, percentage: true,
                    changed: edited => { if (edited) follow.SetBool(false, false); });
                void Sync()
                {
                    if (!follow.GetBool()) return;
                    slider.SetFloat(total.GetFloat(), false);
                    refresh();
                }
                follow.OnToggle(on => { if (on) Sync(); });
                sync += Sync;
                JoinRow(window, entry.Follow.Key, slider, follow);
            }
            window.Get("reset")?.OnClick(sync);
            if (rows.Count > 0)
            {
                bool expanded = false;
                CustomUIElement button = null;
                void Display()
                {
                    button.SetText(expanded ? L.T("yield_collapse", "收起各成分产率") : L.T("yield_expand", "展开各成分产率"));
                    foreach (var row in rows) ShowRow(row, expanded);
                }
                button = AddDisclosure(window, total, () => { expanded = !expanded; Display(); });
                Display();
            }
            return sync;
        }

        // Keep the native widgets registered, even while collapsed, so Apply and Reset
        // still process every entry. Each BuildEntry creates one horizontal row.
        private static void JoinRow(CustomUIWindow window, string labelKey, CustomUIElement slider, CustomUIElement follow)
        {
            var label = window.Get("label_" + labelKey);
            if (label == null) return;
            var row = slider.Rect.parent;
            var old = follow.Rect.parent;
            slider.SetFixedWidth(148);
            label.Rect.SetParent(row, false);
            follow.Rect.SetParent(row, false);
            old.gameObject.SetActive(false);
        }

        private static CustomUIElement AddDisclosure(CustomUIWindow window, CustomUIElement total, Action click)
        {
            var row = total.Rect.parent;
            var builder = new CustomUIBuilder(CustomUIManager.Instance, window, (RectTransform)row.parent);
            var button = builder.AddButton(L.T("yield_expand", "展开各成分产率"), click, id: Key + "_expand").Last;
            button.Rect.SetSiblingIndex(row.GetSiblingIndex() + 1);
            return button;
        }

        private static void ShowRow(CustomUIElement slider, bool show) => slider.Rect.parent.gameObject.SetActive(show);
    }
}
