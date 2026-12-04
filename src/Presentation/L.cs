using System;
using System.Globalization;

namespace MedicineCraftingbyKuon
{
    internal static class L
    {
        internal static string LocaleCode
        {
            get
            {
                try
                {
                    string code = ModHelper.GetCurrentLocale()?.Identifier.Code;
                    if (string.IsNullOrEmpty(code)) code = LocHelper.GetCurrentLocaleCode();
                    return string.IsNullOrEmpty(code) ? "zh" : code;
                }
                catch
                {
                    return "zh";
                }
            }
        }

        internal static bool IsChinese => LocaleCode.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        internal static bool UsesCjkLayout => IsChinese || LocaleCode == "ja";
        internal static CultureInfo NumberCulture => LocaleCode switch
        {
            "de" => CultureInfo.GetCultureInfo("de-DE"),
            "es" => CultureInfo.GetCultureInfo("es-ES"),
            "fr" => CultureInfo.GetCultureInfo("fr-FR"),
            "pl" => CultureInfo.GetCultureInfo("pl-PL"),
            "ru" => CultureInfo.GetCultureInfo("ru-RU"),
            _ => CultureInfo.InvariantCulture
        };

        internal static string PercentSuffix => LocaleCode is "de" or "es" or "fr" ? "\u00a0%" : "%";

        internal static string QuoteFraction(int percent)
        {
            if (IsChinese)
            {
                if (percent >= 10 && percent < 100 && percent % 5 == 0)
                    return "零一二三四五六七八九"[percent / 10] + "成" + (percent % 10 == 5 ? "半" : "");
            }
            return percent.ToString(NumberCulture) + PercentSuffix;
        }

        internal static string Millilitres(int microlitres) =>
            T("volume_ml", "{0} mL", (microlitres / 1000m).ToString("0.###", NumberCulture));

        internal static string T(string key, string fallbackZh, params object[] args)
        {
            string resolved = null;
            try
            {
                if (ModLoader.Mods != null && ModLoader.Mods.Count > 0)
                {
                    string raw = ModHelper.GetLocalized(Entry.Id, key);
                    if (!string.IsNullOrEmpty(raw) && raw != key)
                        resolved = args != null && args.Length > 0 ? string.Format(NumberCulture, raw, args) : raw;
                }
            }
            catch
            {
            }
            if (resolved != null) return resolved;
            return args != null && args.Length > 0
                ? string.Format(CultureInfo.InvariantCulture, fallbackZh, args)
                : fallbackZh;
        }
    }
}
