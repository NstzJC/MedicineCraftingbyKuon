using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal static class CertificationInspection
    {
        internal static bool Detects(StoreClient client, Certification status) =>
            TradeAdapter.Inspect(client, status).CanDetect;

        private static void Postfix(StoreClient __instance, ItemFeature itemFeature, ref bool __result)
        {
            if (!Entry.Enabled || !BrandCertification.IsDefect(itemFeature)) return;
            var grade = CertificationRules.FeatureGrade(itemFeature.identifier);
            __result = !itemFeature.isDisabled && !itemFeature.IsExposed() && Detects(__instance, grade);
        }
    }

    internal static class CustomerExposedMedicine
    {
        // Vanilla enumerates the feature list while showing the dialog and applying reputation.
        // Removing its feature inside that enumeration would invalidate the enumerator.
        private static void Postfix(GameItem __0)
        {
            if (Entry.Enabled && BrandCertification.CanLoad(__0) &&
                __0.itemFeatures.Any(f => BrandCertification.IsDefect(f) && f.IsExposed()))
            {
                BrandCertification.RemovePrint(__0);
                NegociationUIManager.Instance?.RefreshUI();
            }
        }
    }

    internal static class UnlicensedQuote
    {
        private static void Postfix(ItemFeature __instance, ref int __result)
        {
            if (!Entry.Enabled || __instance.identifier != BrandCertification.PendingFeatureId || !PlayerStore.HasInstance) return;
            var buyer = PlayerStore.Instance.currentClientInstance?.GetClientBlueprint();
            var verdict = TradeAdapter.Verdict(DrugSnapshot.FromFeature(Certification.Pending), TradeAdapter.Buyer(buyer));
            if (verdict.QuoteOverride.HasValue) __result = verdict.QuoteOverride.Value;
        }
    }

    internal static class BrandConfrontation
    {
        internal static bool Prefix(ItemFeature __instance, ref Dialogue __result)
        {
            if (!Entry.Enabled || !BrandCertification.IsDefect(__instance)) return true;
            __result = new Dialogue();
            var buyer = PlayerStore.HasInstance ? PlayerStore.Instance.currentClientInstance?.GetClientBlueprint() : null;
            var verdict = TradeAdapter.Verdict(DrugSnapshot.FromFeature(__instance.identifier), TradeAdapter.Buyer(buyer));
            string defect = verdict.Status switch {
                Certification.Poor => L.T("confront_poor", "只有图案，这批药的认证有问题。"),
                Certification.WrongIsotope => L.T("confront_wrong_iso", "分析仪测出同位素与专利厂牌不符。"),
                Certification.Flawed => L.T("confront_flawed", "分析仪显示认证记录不全。"),
                _ => L.T("confront_wrong", "这家厂不生产这种药。")
            };
            string decision = verdict.Intent switch {
                ConfrontationIntent.Refuse => L.T("confront_dec_upper", "这批药我不收。"),
                ConfrontationIntent.AnalyzerPrice => L.T("confront_dec_chem", "我最多按{0}的无证价收。", L.QuoteFraction(Settings.Current.Trade.AnalyzerPricePercent)),
                ConfrontationIntent.UnlicensedPrice => L.T("confront_dec_lower", "我只出无证药的价。"),
                _ => ""
            };
            __result.SetText("CLIENT", defect + decision);
            return false;
        }
    }

    internal static class UncertifiedPrice
    {
        // Keep the legal status for inspections. Its black-market premium would offset the half-price sale.
        private static bool Prefix(GameItem gameItem) => !Entry.Enabled || BrandCertification.Status(gameItem) != Certification.Pending ||
            (gameItem.identifier == MedicineCatalog.LoosePill && gameItem.GetTagReadonly(BrandCertification.Origin).GetString() != MedicineOrigin.Self);
    }
}
