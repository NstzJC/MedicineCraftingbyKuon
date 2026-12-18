using System;

namespace MedicineCraftingbyKuon
{
    internal static class MedicinePuritySettings
    {
        internal const string Section = "Medicine / 药品";
        internal const string Street = "street_standard", Near = "near_pharma", Pharma = "pharma_grade";
        private static readonly string[] choices = { Street, Near, Pharma };
        private static ConfigEntry<string> setting;
        internal static string Baseline { get; private set; } = Street;

        internal static void Configure()
        {
            setting = ModHelper.GetConfig(Entry.Id).Define("medicine_purity_baseline", Street, Section,
                () => L.T("purity_baseline_label", "市售可制作专利药品纯度标准（价格基线）"), choices,
                () => L.T("purity_baseline_tip", "默认街头标准。市售标准越高，更高纯度药的利润就越低。只影响本MOD所添加配方药品的价格，不影响原版可制作药品的价格。"));
            Read();
        }

        internal static void Read() => Baseline = setting?.Value switch { Near => Near, Pharma => Pharma, _ => Street };

        internal static void Applied(string modId)
        {
            if (modId != Entry.Id) return;
            string previous = Baseline;
            Read();
            if (previous == Baseline) return;
            NegociationUIManager.Instance?.RefreshUI();
            PurityLabelerDisplay.RefreshOpen();
        }

        internal static void LocalizeWindow(CustomUIWindow window)
        {
            if (setting == null) return;
            window.Get("section_" + setting.Section)?.SetText(L.T("purity_baseline_section", "药品"));
            string[] labels = { L.T("purity_standard_street", "街头标准"), L.T("purity_standard_near", "近药用级"),
                L.T("purity_standard_pharma", "药用级") };
            window.Get(setting.Key)?.SetOptions(labels).SetIndex(Array.IndexOf(choices, Baseline), false);
        }
    }
}
