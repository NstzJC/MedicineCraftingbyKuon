using System;
using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal sealed class ModuleInfluence
    {
        internal readonly decimal Performance, Efficiency, Quality;
        internal static readonly ModuleInfluence Normal = new ModuleInfluence(1m, 1m, 1m);

        internal ModuleInfluence(decimal performance, decimal efficiency, decimal quality)
        {
            Performance = performance;
            Efficiency = efficiency;
            Quality = quality;
        }

        // Installed bonuses are whole percentage points. Round the requirement up
        // so the displayed gate is exactly the first bonus that passes.
        internal static long Required(int gate, decimal factor) => (long)decimal.Ceiling(gate / factor);
    }

    internal static class MachinePower
    {
        internal static int Cost(int basis, decimal efficiency) =>
            (int)Math.Min(int.MaxValue, Math.Max(1m, basis - decimal.Truncate(basis * efficiency / 100m)));
    }

    internal readonly struct CentrifugeRatings
    {
        internal readonly int Limit, Threshold, Cost, Quality;
        private readonly CentrifugeTuning tuning;
        private readonly decimal qualityFactor;
        internal CentrifugeRatings(in CentrifugeTuning tuning, int performance, int quality, int efficiency, ModuleInfluence influence)
        {
            this.tuning = tuning;
            Quality = quality;
            qualityFactor = influence.Quality;
            Limit = (int)Math.Min(int.MaxValue, Math.Max(0m, tuning.LimitUL + decimal.Truncate((decimal)tuning.LimitPerPerformanceUL * performance * influence.Performance)));
            Threshold = (int)Math.Min(int.MaxValue, Math.Max(0m, tuning.ParticleThreshold - decimal.Truncate(quality * qualityFactor / tuning.QualityPerParticle)));
            Cost = MachinePower.Cost(tuning.PowerKJ, efficiency * influence.Efficiency);
        }

        internal int SeparationUL(int amount, int freeCapacity) => Math.Min(freeCapacity, Math.Min(amount, Limit));

        internal static int CompareComponents(int leftSize, int leftAmount, string leftId, int rightSize, int rightAmount, string rightId)
        {
            int size = rightSize.CompareTo(leftSize);
            if (size != 0) return size;
            int amount = rightAmount.CompareTo(leftAmount);
            return amount != 0 ? amount : string.CompareOrdinal(leftId, rightId);
        }

        internal decimal QualityNeeded(int size)
        {
            decimal target = (decimal)tuning.QualityPerParticle * (tuning.ParticleThreshold - (long)size);
            // For a nonpositive threshold, truncation towards zero makes the lower bound exclusive.
            decimal required = target > 0 ? decimal.Ceiling(target / qualityFactor)
                : decimal.Floor((target - tuning.QualityPerParticle) / qualityFactor) + 1;
            return required - Quality;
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
            if (CertificationRules.StampSuffices(drug.Id))
            {
                Irradiate = Register = false;
                return;
            }
            Irradiate = (mode & CertificationMode.Isotope) != 0 && CertificationRules.CanCarryIsotope(drug.Id) &&
                CertificationRules.Credential(drug.Id, drug.HasOrigin, drug.Isotope) != issuer;
            Register = (mode & CertificationMode.Network) != 0 && CertificationRules.UsesOnlineRegistry(issuer) &&
                !CertificationRules.HasRegistration(drug.Id, issuer, CertificationRules.Credential(drug.Id, drug.HasOrigin, drug.Network));
        }
    }

    internal enum CertifierIssue { None, Machine, Plate, OfflinePlate, Quality, NoDrugs, Isotope, Chip, Power, SmartYield, Performance, NoDonors, StockFull, BatchTooLarge }

    internal static class CertifierBatchRules
    {
        internal static CertifierIssue Materials(long units, long belowGate, decimal isotopeCost, long stock, int chipCost, long charges)
        {
            if (units == 0) return belowGate > 0 ? CertifierIssue.Quality : CertifierIssue.NoDrugs;
            if (isotopeCost > long.MaxValue) return CertifierIssue.BatchTooLarge;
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
        internal static bool TryAdvance(long charges, int points, int gain, out (long Charges, int Points) next)
        {
            long total = (long)points + gain;
            long earned = total / PointsPerCharge;
            // Refuse the whole night before payment if the saved counter cannot represent the result.
            if (total < 0 || charges > long.MaxValue - earned)
            {
                next = default;
                return false;
            }
            next = (charges + earned, (int)(total % PointsPerCharge));
            return true;
        }
    }

    internal readonly struct CertifierRatings
    {
        internal readonly int BatchPower, NightPower, NightGain, IrradiationUL, ExtractionUL, SmartExtractionUL;
        private readonly BalanceTuning tuning;
        private readonly ModuleInfluence influence;
        internal readonly int Performance, Quality;

        internal CertifierRatings(in BalanceTuning tuning, int performance, int quality, int efficiency, ModuleInfluence influence)
        {
            this.tuning = tuning; Performance = performance; Quality = quality;
            this.influence = influence;
            var c = tuning.Certifier;
            decimal effectiveEfficiency = efficiency * influence.Efficiency;
            BatchPower = MachinePower.Cost(c.BatchPowerKJ, effectiveEfficiency);
            NightPower = MachinePower.Cost(c.NightPowerKJ, effectiveEfficiency);
            NightGain = (int)Math.Min(int.MaxValue, Math.Max(0m, c.BaseNightGain + decimal.Truncate((decimal)c.NightGainPerPerformance * performance * influence.Performance)));
            IrradiationUL = c.IrradiationUL - (int)(Math.Min(c.EfficiencyCap, Math.Max(0m, effectiveEfficiency)) / c.EfficiencyStep);
            ExtractionUL = c.ExtractionUL;
            SmartExtractionUL = ExtractionUL - IrradiationUL;
        }

        internal long QualityGate(MedicineIdentity item) => ModuleInfluence.Required(tuning.Drugs[item.Drug].CertificationQuality, influence.Quality);
        internal int MedicineYieldUL(bool smart) => smart ? SmartExtractionUL : ExtractionUL;
        internal long ExtractionGate(Issuer issuer) => ModuleInfluence.Required(tuning.ExtractionPerformance[issuer.Id], influence.Performance);
        internal bool CanCertify(MedicineIdentity item) => Quality >= QualityGate(item);
        internal bool CanExtract(Issuer issuer) => Performance >= ExtractionGate(issuer);
        internal MedicineIdentity NextMedicine => MedicineCatalog.CertifiableMedicines.OrderBy(QualityGate).FirstOrDefault(AboveQuality);
        internal Issuer NextIssuer => MedicineCatalog.Issuers.OrderBy(ExtractionGate).FirstOrDefault(AbovePerformance);
        private bool AboveQuality(MedicineIdentity item) => !CanCertify(item);
        private bool AbovePerformance(Issuer issuer) => !CanExtract(issuer);
    }
}
