using System;

namespace MedicineCraftingbyKuon
{
    internal static class MachineModuleSettings
    {
        private const string Section = "Module effects / 机身模组加成";
        private static ConfigEntry<float> performance, efficiency, quality;
        internal static ModuleInfluence Current { get; private set; } = ModuleInfluence.Normal;

        internal static void Configure()
        {
            var config = ModHelper.GetConfig(Entry.Id);
            ConfigEntry<float> Factor(string key, string label, Func<decimal, string> example)
            {
                ConfigEntry<float> entry = null;
                string Tooltip()
                {
                    var control = CustomUIManager.Instance?.GetElement("mod_config:" + Entry.Id, key);
                    decimal draft = FactorValue(control?.GetFloat() ?? entry?.Value ?? 1f);
                    return L.T("module_factor_tip", "倍率越高，达到同一效果所需的模组加成就越低。") + "\n\n" + example(draft);
                }
                entry = config.Define(key, 1f, Section, () => L.T(key, label), min: 0.2f, max: 2f, tooltip: Tooltip);
                return entry;
            }
            performance = Factor("module_performance_factor", "性能影响（倍）", ModuleEffectPreview.Performance);
            efficiency = Factor("module_efficiency_factor", "效率影响（倍）", ModuleEffectPreview.Efficiency);
            quality = Factor("module_quality_factor", "质量影响（倍）", ModuleEffectPreview.Quality);
            Read();
        }

        // Keep gameplay and threshold hints on the same decimal value as the slider readout.
        private static decimal FactorValue(float value) => float.IsNaN(value) ? 1m :
            Normalize((decimal)Math.Max(0.2f, Math.Min(2f, value)));

        private static decimal Normalize(decimal value) =>
            Math.Round(Math.Max(0.2m, Math.Min(2m, value)), 2, MidpointRounding.AwayFromZero);

        internal static bool Read()
        {
            if (performance == null) return false;
            decimal p = FactorValue(performance.Value), e = FactorValue(efficiency.Value), q = FactorValue(quality.Value);
            if (p == Current.Performance && e == Current.Efficiency && q == Current.Quality) return false;
            Current = new ModuleInfluence(p, e, q);
            return true;
        }

        internal static void Applied(string modId)
        {
            if (modId != Entry.Id || !Read()) return;
            MachineWindowLanguage.RefreshOpen();
            IsotopeHighlights.Invalidate();
            PharmaGuide.RefreshOpen();
        }

        internal static void LocalizeWindow(CustomUIWindow window)
        {
            window.Get("section_" + Section)?.SetText(L.T("module_factor_section", "机身模组加成"));
            Bind(performance);
            Bind(efficiency);
            Bind(quality);

            void Bind(ConfigEntry<float> entry)
            {
                if (entry != null && window.Get(entry.Key) is CustomUIElement slider)
                    EditableSlider.Bind(window, slider, Normalize);
            }
        }
    }
}
