using System;
using System.Globalization;

namespace MedicineCraftingbyKuon
{
    internal static class L
    {
        internal static bool IsChinese
        {
            get
            {
                try
                {
                    string code = ModHelper.GetCurrentLocale()?.Identifier.Code;
                    if (string.IsNullOrEmpty(code)) code = LocHelper.GetCurrentLocaleCode();
                    return string.IsNullOrEmpty(code) || code.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                }
                catch
                {
                    return true;
                }
            }
        }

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
