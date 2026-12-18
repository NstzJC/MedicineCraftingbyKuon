namespace MedicineCraftingbyKuon
{
    internal static class CertificationSettings
    {
        private const string Standard = "standard", Waived = "waived";
        private static ConfigEntry<string> setting;
        internal static bool WaiveCertification { get; private set; }

        internal static void Configure()
        {
            setting = ModHelper.GetConfig(Entry.Id).Define("certification_mode", Standard, MedicinePuritySettings.Section,
                () => L.T("cert_mode_label", "认证模式"), new[] { Standard, Waived },
                () => L.T("cert_mode_tip", "无需认证时，所有自制专利药（含库存）暂按完整认证处理。切回常规认证后，按实际办理的手续判定。"));
            Read();
        }

        internal static void Read() => WaiveCertification = setting?.Value == Waived;

        internal static void Applied(string modId)
        {
            if (modId != Entry.Id) return;
            bool previous = WaiveCertification;
            Read();
            if (previous == WaiveCertification) return;
            SessionItems.RefreshCertification();
            IsotopeHighlights.Invalidate();
            MachineWindowLanguage.RefreshOpen();
            NegociationUIManager.Instance?.RefreshUI();
            PharmaGuide.RefreshOpen();
        }

        internal static void LocalizeWindow(CustomUIWindow window)
        {
            if (setting == null) return;
            var labels = new[] { L.T("cert_mode_standard", "常规认证"), L.T("cert_mode_waived", "无需认证") };
            window.Get(setting.Key)?.SetOptions(labels).SetIndex(WaiveCertification ? 1 : 0, false);
        }
    }
}
