using System;
using System.Globalization;

namespace MedicineCraftingbyKuon
{
    internal static class L
    {
        private static string LocaleCode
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
        internal static CultureInfo NumberCulture => LocaleCode == "ru"
            ? CultureInfo.GetCultureInfo("ru-RU") : CultureInfo.InvariantCulture;

        internal static string Millilitres(int microlitres) =>
            T("volume_ml", "{0} mL", (microlitres / 1000m).ToString("0.###", NumberCulture));

        internal static string T(string key, string fallbackZh, params object[] args)
        {
            string resolved = null;
            try
            {
                if (ModLoader.Mods != null && ModLoader.Mods.Count > 0)
                {
                    string raw = args != null && args.Length > 0
                        ? ModHelper.GetLocalized(Entry.Id, key, args)
                        : ModHelper.GetLocalized(Entry.Id, key);
                    if (!string.IsNullOrEmpty(raw) && raw != key)
                        resolved = raw;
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
