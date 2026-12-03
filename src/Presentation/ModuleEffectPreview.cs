using System;
using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal static class ModuleEffectPreview
    {
        private const int Bonus = 50;

        internal static string Performance(decimal factor)
        {
            var tuning = Settings.Current;
            var influence = new ModuleInfluence(factor, 1m, 1m);
            var centrifuge = new CentrifugeRatings(tuning.Centrifuge, Bonus, 0, 0, influence);
            var certifier = new CertifierRatings(tuning, Bonus, 0, 0, influence);
            string text = L.T("module_performance_example", "当前：+{0}% 性能时，离心机每次最多可分离 {1} 物质，认证机每晚可积攒 {2} 点破解点数。",
                Bonus, L.Millilitres(centrifuge.Limit), certifier.NightGain);
            var gates = Thresholds(MedicineCatalog.Issuers.Select(i => (CompanyPlates.CompanyName(i.Id), certifier.ExtractionGate(i))));
            if (gates.Next.Length == 0)
                return text + "\n" + L.T("module_extract_all", "认证机可提取所有公司的标志性同位素。");
            if (gates.Ready.Length > 0)
                text += "\n" + L.T("module_extract_ready", "认证机已可提取{0}的标志性同位素。", gates.Ready);
            return text + "\n" + L.T("module_extract_next", "还差 {0}% 性能即可提取{1}的标志性同位素。", gates.Gap, gates.Next);
        }

        internal static string Efficiency(decimal factor)
        {
            var tuning = Settings.Current;
            var influence = new ModuleInfluence(1m, factor, 1m);
            var centrifuge = new CentrifugeRatings(tuning.Centrifuge, 0, 0, Bonus, influence);
            var certifier = new CertifierRatings(tuning, 0, 0, Bonus, influence);
            return L.T("module_efficiency_example", "当前：+{0}% 效率时，离心机每次耗电 {1} kJ；认证机每批耗电 {2} kJ，每晚破解耗电 {3} kJ。", Bonus, centrifuge.Cost, certifier.BatchPower, certifier.NightPower)
                + "\n" + L.T("module_efficiency_isotope", "每件药辐照消耗 {0} µL 同位素，智能提取每件药可回收 {1} µL。", certifier.IrradiationUL, certifier.SmartExtractionUL);
        }

        internal static string Quality(decimal factor)
        {
            var tuning = Settings.Current;
            var influence = new ModuleInfluence(1m, 1m, factor);
            var centrifuge = new CentrifugeRatings(tuning.Centrifuge, 0, Bonus, 0, influence);
            var certifier = new CertifierRatings(tuning, 0, Bonus, 0, influence);
            string text = L.T("module_quality_example", "当前：+{0}% 质量时，离心机能分离粒径至少为 {1} 的物质。", Bonus, centrifuge.Threshold);
            var gates = Thresholds(MedicineCatalog.CertifiableMedicines.Select(d => (CertificateMachine.DrugName(d), certifier.QualityGate(d))));
            if (gates.Next.Length == 0)
                return text + "\n" + L.T("module_certify_all", "认证机已达到所有可认证药品的质量要求。");
            if (gates.Ready.Length > 0)
                text += "\n" + L.T("module_certify_ready", "认证机已可认证{0}。", gates.Ready);
            return text + "\n" + L.T("module_certify_next", "还差 {0}% 质量即可认证{1}。", gates.Gap, gates.Next);
        }

        private static (string Ready, string Next, long Gap) Thresholds(IEnumerable<(string Name, long Gate)> targets)
        {
            var ordered = targets.OrderBy(t => t.Gate).ToArray();
            var locked = ordered.Where(t => t.Gate > Bonus).ToArray();
            string separator = L.T("list_sep", "、");
            string ready = string.Join(separator, ordered.Where(t => t.Gate <= Bonus).Select(t => t.Name));
            if (locked.Length == 0) return (ready, "", 0);
            long next = locked[0].Gate;
            return (ready, string.Join(separator, locked.TakeWhile(t => t.Gate == next).Select(t => t.Name)), next - Bonus);
        }
    }
}
