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

        internal int SeparationUL(int amount, int freeCapacity) => Math.Min(freeCapacity, Math.Min(amount, Limit));

        internal static int CompareComponents(int leftSize, int leftAmount, string leftId, int rightSize, int rightAmount, string rightId)
        {
            int size = rightSize.CompareTo(leftSize);
            if (size != 0) return size;
            int amount = rightAmount.CompareTo(leftAmount);
            return amount != 0 ? amount : string.CompareOrdinal(leftId, rightId);
        }

        internal long QualityNeeded(int size)
        {
            long target = (long)tuning.QualityPerParticle * (tuning.ParticleThreshold - (long)size);
            if (target <= 0) target -= tuning.QualityPerParticle - 1;
            return target - Quality;
        }
    }

    [Flags]
    internal enum CertificationMode { Print = 0, Isotope = 1, Network = 2, Full = Isotope | Network }

    internal readonly struct CertificateWork
    {
        internal readonly bool Print, Irradiate, Register;
        internal bool Required => Print || Irradiate || Register;
        internal CertificateWork(in DrugSnapshot drug, string issuer, CertificationMode mode)
        {
            Print = CertificationRules.Credential(drug.Id, drug.HasOrigin, drug.Stamp) != issuer;
            Irradiate = (mode & CertificationMode.Isotope) != 0 && CertificationRules.Credential(drug.Id, drug.HasOrigin, drug.Isotope) != issuer;
            Register = (mode & CertificationMode.Network) != 0 && string.IsNullOrEmpty(CertificationRules.Credential(drug.Id, drug.HasOrigin, drug.Network));
        }
    }

    internal enum CertifierIssue { None, Machine, Plate, Quality, NoDrugs, Isotope, Chip, Power, SmartYield, Performance, NoDonors, StockFull }

    internal static class CertifierBatchRules
    {
        internal static CertifierIssue Materials(long units, long belowGate, long isotopeCost, long stock, int chipCost, long charges)
        {
            if (units == 0) return belowGate > 0 ? CertifierIssue.Quality : CertifierIssue.NoDrugs;
            if (stock < isotopeCost) return CertifierIssue.Isotope;
            return charges < chipCost ? CertifierIssue.Chip : CertifierIssue.None;
        }
    }

    internal static class CertifierTray
    {
        internal const int IngotsPerExpansion = 4, MaxIngots = 8;
        internal const int TrayRows = 6, ColumnsPerSection = 4;
        internal static int TraySections(int ingots) => 1 + ingots / IngotsPerExpansion;
    }

    internal static class ChipProgress
    {
        internal const int PointsPerCharge = 100;
        internal static (long Charges, int Points) Advance(long charges, int points, int gain)
        {
            long total = (long)points + gain;
            return (checked(charges + total / PointsPerCharge), (int)(total % PointsPerCharge));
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
            NightGain = (int)Math.Min(int.MaxValue, Math.Max(0L, c.BaseNightGain + (long)c.NightGainPerPerformance * performance));
            IrradiationUL = c.IrradiationUL - Math.Min(c.EfficiencyCap, Math.Max(0, efficiency)) / c.EfficiencyStep;
            ExtractionUL = c.ExtractionUL;
            SmartExtractionUL = ExtractionUL - IrradiationUL;
        }

        internal int QualityGate(MedicineIdentity item) => tuning.Drugs[item.Drug].CertificationQuality;
        internal int ExtractionGate(Issuer issuer) => tuning.ExtractionPerformance[issuer.Id];
        internal bool CanCertify(MedicineIdentity item) => Quality >= QualityGate(item);
        internal bool CanExtract(Issuer issuer) => Performance >= ExtractionGate(issuer);
        internal MedicineIdentity NextMedicine => MedicineCatalog.CertifiableMedicines.OrderBy(QualityGate).FirstOrDefault(AboveQuality);
        internal Issuer NextIssuer => MedicineCatalog.Issuers.OrderBy(ExtractionGate).FirstOrDefault(AbovePerformance);
        private bool AboveQuality(MedicineIdentity item) => !CanCertify(item);
        private bool AbovePerformance(Issuer issuer) => !CanExtract(issuer);
    }
}
