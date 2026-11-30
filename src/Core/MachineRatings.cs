using System;
using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal static class MachinePower
    {
        internal static int Cost(int basis, int efficiency) =>
            (int)Math.Min(int.MaxValue, Math.Max(1L, basis - (long)basis * efficiency / 100));
    }

    internal readonly struct CentrifugeRatings
    {
        internal readonly int Limit, Threshold, Cost, Quality;
        private readonly CentrifugeTuning tuning;
        internal CentrifugeRatings(in CentrifugeTuning tuning, int performance, int quality, int efficiency)
        {
            this.tuning = tuning;
            Quality = quality;
            Limit = (int)Math.Min(int.MaxValue, Math.Max(0L, tuning.LimitUL + (long)tuning.LimitPerPerformanceUL * performance));
            Threshold = (int)Math.Min(int.MaxValue, Math.Max(0L, (long)tuning.ParticleThreshold - quality / tuning.QualityPerParticle));
            Cost = MachinePower.Cost(tuning.PowerKJ, efficiency);
        }

        internal long QualityNeeded(int size)
        {
            long target = (long)tuning.QualityPerParticle * (tuning.ParticleThreshold - (long)size);
            if (target <= 0) target -= tuning.QualityPerParticle - 1;
            return target - Quality;
        }
    }

    internal readonly struct CertificateWork
    {
        internal readonly bool Print, Irradiate, Register;
        internal CertificateWork(in DrugSnapshot drug, string issuer, int mode)
        {
            Print = CertificationRules.Credential(drug.Id, drug.HasOrigin, drug.Stamp) != issuer;
            Irradiate = (mode & 1) != 0 && CertificationRules.Credential(drug.Id, drug.HasOrigin, drug.Isotope) != issuer;
            Register = (mode & 2) != 0 && string.IsNullOrEmpty(CertificationRules.Credential(drug.Id, drug.HasOrigin, drug.Network));
        }
    }

    internal readonly struct CertifierRatings
    {
        internal readonly int BatchPower, NightPower, NightGain, IrradiationUL, ExtractionUL, SmartExtractionUL;
        private readonly BalanceTuning tuning;
        internal readonly int Performance, Quality;

        internal CertifierRatings(in BalanceTuning tuning, int performance, int quality, int efficiency)
        {
            this.tuning = tuning; Performance = performance; Quality = quality;
            var c = tuning.Certifier;
            BatchPower = MachinePower.Cost(c.BatchPowerKJ, efficiency);
            NightPower = MachinePower.Cost(c.NightPowerKJ, efficiency);
            NightGain = (int)Math.Min(int.MaxValue, Math.Max(0L, c.BaseNightGain + (long)c.BaseNightGain * performance / 100));
            IrradiationUL = c.IrradiationUL - Math.Min(c.EfficiencyCap, Math.Max(0, efficiency)) / c.EfficiencyStep;
            ExtractionUL = c.ExtractionUL;
            SmartExtractionUL = ExtractionUL - IrradiationUL;
        }

        internal int QualityGate(MedicineIdentity item) => tuning.Drugs[item.Drug].CertificationQuality;
        internal int ExtractionGate(Issuer issuer) => tuning.ExtractionPerformance[issuer.Id];
        internal bool CanCertify(MedicineIdentity item) => Quality >= QualityGate(item);
        internal bool CanExtract(Issuer issuer) => Performance >= ExtractionGate(issuer);
        internal MedicineIdentity NextMedicine => MedicineCatalog.Certified.OrderBy(QualityGate).FirstOrDefault(AboveQuality);
        internal Issuer NextIssuer => MedicineCatalog.Issuers.OrderBy(ExtractionGate).FirstOrDefault(AbovePerformance);
        private bool AboveQuality(MedicineIdentity item) => !CanCertify(item);
        private bool AbovePerformance(Issuer issuer) => !CanExtract(issuer);
    }
}
