using System;
using System.Collections.Generic;

namespace MedicineCraftingbyKuon
{
    internal static class AfterSaleAdapter
    {
        internal const string Sale = SaveKeys.Sale;
        internal const string Done = SaveKeys.Settled;
        internal const string NoEvidence = SaveKeys.NoEvidence;
        internal static void RecordSale(GameItem item, StoreClient client)
        {
            if (!Entry.Enabled || !BrandCertification.CanLoad(item) || client == null) return;
            var grade = BrandCertification.Status(item);
            var verdict = TradeAdapter.Inspect(client, grade);
            if (!verdict.CanDetect) return;
            // The sold bag serializes this exact item. SoldItem stores its ID, buyer, faction and actual price.
            item.ModifyTag(Sale, t => t.Enable().SetInt(item.unitCount).SetString(grade.ToString()));
            item.DisableTag(Done, true);
            if (verdict.AfterSale.NoEvidence) item.EnableTag(NoEvidence, true);
            else item.DisableTag(NoEvidence, true);
        }
        internal static bool Pending(GameItem item) => item != null && item.IsTag(Sale) && !item.IsTag(Done);

        [ThreadStatic] internal static SoldItem RefundSale;
        [ThreadStatic] private static bool reportable;
        internal static void EndFeedback() { RefundSale = null; reportable = false; }

        internal static void Merge(GameItem item, SoldItem sale, List<string> lines, ref bool mayVisit,
            ref bool compensation, ref bool returnsToBuy, ref int reputation)
        {
            if (!Entry.Enabled || !Pending(item)) return;
            reportable = !item.IsTag(NoEvidence) && ChemicalFeedbackHelper.CanReport(item, sale);
            var record = item.GetTagReadonly(Sale);
            var verdict = TradeRules.Evaluate(DrugSnapshot.FromSale(record.GetString()), default, Settings.Current.Trade);
            var grade = verdict.Status;
            string defect = grade == Certification.Wrong ? L.T("sale_defect_wrong", "厂标与专利企业不符")
                : grade == Certification.WrongIsotope ? L.T("sale_defect_wrong_iso", "同位素与专利厂牌不符")
                : grade == Certification.Poor ? L.T("sale_defect_poor", "包装仅有仿印厂标，缺乏有效认证")
                : L.T("sale_defect_flawed", "企业认证记录不全");
            lines.Add(L.T("sale_feedback_line", "{0}（{1}件）{2}。", sale.itemName, record.GetInt(), defect));
            item.EnableTag(Done);
            BrandCertification.RemovePrint(item);
            RefundSale = sale;
            mayVisit = sale.CanReturn;
            compensation = false;
            returnsToBuy = false;
            reputation = verdict.AfterSale.Reputation(reputation);
        }

        internal static void Note(List<string> lines, SoldItem sale, int reputation)
        {
            ChemicalFeedbackHelper.QueueHandnoteFeedback(lines, sale, reputation);
            if (!ReferenceEquals(sale, RefundSale) || !reportable) return;
            var sec = PlayerStore.Instance.secData;
            var category = sale.GetGameItem().IsGameItemType("SUBSTANCE") ? "DRUG_TRAFFICKING" : "CONTRABAND_TRAFFICKING";
            sec.CommitCrime(category, sec.ApplyCrimeModifier(sale.factionId, sale.soldPrice));
        }

        internal static int RefundAmount(int normal, SoldItem sale) => ReferenceEquals(RefundSale, sale)
            ? new AfterSaleTerms(Settings.Current.Trade, false).Refund(sale.soldPrice) : normal;

    }
}
