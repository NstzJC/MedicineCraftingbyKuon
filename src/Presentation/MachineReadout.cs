using System;
using System.Collections.Generic;
using System.Text;

namespace MedicineCraftingbyKuon
{
    internal static class MachineReadout
    {
        internal static string Value(string text) => "<color=#9DC8B8>" + text + "</color>";
        internal static string Accent(string text) => "<color=#DDC291>" + text + "</color>";
        internal static string Change(decimal basis, decimal adjusted) => basis == adjusted
            ? adjusted.ToString("0.###", L.NumberCulture)
            : string.Format(L.NumberCulture, "{0:0.###}→{1:0.###}", basis, adjusted);
        internal static string Signed(decimal value) => value.ToString("+0.##;−0.##;0", L.NumberCulture);
        internal static string PercentChange(int basis, int adjusted) => Signed(100m * (adjusted - basis) / basis);

        // MachineryText sizes itself to the longest line. Wrap between names so a complex
        // mixture grows vertically instead of pushing the other panels off screen.
        internal static string Names(IEnumerable<string> names, int firstLineLength, int maxLineLength = 25, Func<int, string, string> formatName = null)
        {
            var result = new StringBuilder();
            string sep = L.T("list_sep", "、");
            int length = firstLineLength;
            int index = 0;
            foreach (string name in names)
            {
                if (length > 0 && length + (index == 0 ? 0 : sep.Length) + name.Length > maxLineLength)
                {
                    result.Append('\n');
                    length = 0;
                }
                else if (index > 0)
                {
                    result.Append(sep);
                    length += sep.Length;
                }
                result.Append(formatName == null ? name : formatName(index, name));
                index++;
                length += name.Length;
            }
            return result.Length == 0 ? L.T("none", "无") : result.ToString();
        }

        internal static string Next(decimal gap, string verb, IEnumerable<string> names, int maxLineLength = 25)
        {
            string prefix = L.T("machine_need_quality", "还差 {0}% 质量即可{1}", gap, verb);
            return "\n" + Accent(prefix + Names(names, prefix.Length, maxLineLength));
        }
    }
}
