using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace MedicineCraftingbyKuon
{
    // Native Apply always reads the slider. The text field edits the same unsaved value.
    internal static class EditableSlider
    {
        private static readonly ConditionalWeakTable<CustomUIElement, Action> readouts = new ConditionalWeakTable<CustomUIElement, Action>();

        internal static Action Bind(CustomUIWindow window, CustomUIElement slider, Func<decimal, decimal> normalize,
            bool percentage = false, Action<bool> changed = null)
        {
            var update = readouts.GetValue(slider, control => {
                var field = NumberField(window, control);
                decimal confirmed = 0;
                void Refresh()
                {
                    confirmed = normalize((decimal)control.GetFloat());
                    field.SetString(confirmed.ToString(percentage ? "0" : "0.0#", L.NumberCulture), false);
                }
                void Type(string text)
                {
                    // Preserve the caret and unfinished text until the edit is committed.
                    string number = text?.Trim();
                    if (percentage && (number?.EndsWith("%") == true || number?.EndsWith("％") == true))
                        number = number.Substring(0, number.Length - 1).TrimEnd();
                    bool valid = decimal.TryParse(number?.Replace(',', '.'), NumberStyles.AllowDecimalPoint |
                        NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out decimal value);
                    decimal next = valid ? normalize(value) : confirmed;
                    control.SetFloat((float)next, false);
                    changed?.Invoke(valid && next != confirmed);
                }
                field.OnInputChanged(Type);
                field.OnInput(text => { Type(text); Refresh(); });
                control.OnSlider(value => {
                    if (float.IsNaN(value)) return;
                    control.SetFloat((float)normalize((decimal)value), false);
                    Refresh();
                    changed?.Invoke(true);
                });
                window.Get("reset")?.OnClick(Refresh);
                return Refresh;
            });
            update();
            return update;
        }

        private static CustomUIElement NumberField(CustomUIWindow window, CustomUIElement control)
        {
            if (control.input != null) return control;
            var rect = control.Rect;
            var row = new CustomUIBuilder(CustomUIManager.Instance, window, (RectTransform)rect.parent);
            var field = row.AddInput("", "", id: control.id + "_number").Last.SetFixedWidth(64);
            field.Rect.SetSiblingIndex(rect.GetSiblingIndex());
            if (control.text != null) control.text.enabled = false;
            return field;
        }
    }
}
