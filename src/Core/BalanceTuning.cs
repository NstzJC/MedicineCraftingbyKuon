using System.Collections.Generic;

namespace MedicineCraftingbyKuon
{
    internal readonly struct BalanceTuning
    {
        internal readonly PricesTuning Prices;
        internal readonly TradeTuning Trade;
        internal readonly CertifierTuning Certifier;
        internal readonly CentrifugeTuning Centrifuge;
        internal readonly IReadOnlyList<int> UpgradeCosts;
        internal readonly IReadOnlyDictionary<Drug, DrugTuning> Drugs;
        internal readonly IReadOnlyDictionary<Drug, ReactionTuning> Reactions;
        internal readonly IReadOnlyDictionary<string, int> ExtractionPerformance;

        internal BalanceTuning(PricesTuning prices, TradeTuning trade, CertifierTuning certifier, CentrifugeTuning centrifuge,
            IReadOnlyList<int> costs, IReadOnlyDictionary<Drug, DrugTuning> drugs,
            IReadOnlyDictionary<Drug, ReactionTuning> reactions, IReadOnlyDictionary<string, int> extractionPerformance)
        {
            Prices = prices;
            Trade = trade;
            Certifier = certifier;
            Centrifuge = centrifuge;
            UpgradeCosts = costs;
            Drugs = drugs;
            Reactions = reactions;
            ExtractionPerformance = extractionPerformance;
        }
    }

    internal readonly struct PricesTuning
    {
        internal readonly int CertificateMachinePrice, CentrifugePrice, ChipPrice,
            CarmichealPlatePrice, PastelPlatePrice, LicensedPillValue;
        internal PricesTuning(int certificateMachinePrice,
            int centrifugePrice, int chipPrice, int carmichealPlatePrice, int pastelPlatePrice, int licensedPillValue)
        {
            CertificateMachinePrice = certificateMachinePrice;
            CentrifugePrice = centrifugePrice;
            ChipPrice = chipPrice;
            CarmichealPlatePrice = carmichealPlatePrice;
            PastelPlatePrice = pastelPlatePrice;
            LicensedPillValue = licensedPillValue;
        }
    }

    internal readonly struct TradeTuning
    {
        internal readonly int PendingPricePercent, AnalyzerPricePercent, ReputationLimit, RefundPercent;
        internal int PendingValueMod => PendingPricePercent - 100;

        internal TradeTuning(int pendingPricePercent, int analyzerPricePercent, int reputationLimit, int refundPercent)
        {
            PendingPricePercent = pendingPricePercent;
            AnalyzerPricePercent = analyzerPricePercent;
            ReputationLimit = reputationLimit;
            RefundPercent = refundPercent;
        }
    }

    internal readonly struct CertifierTuning
    {
        internal readonly int BatchPowerKJ, NightPowerKJ, BaseNightGain, ExtractionUL, IrradiationUL, EfficiencyStep, EfficiencyCap;
        internal CertifierTuning(int batchPowerKJ, int nightPowerKJ, int baseNightGain, int extractionUL,
            int irradiationUL, int efficiencyStep, int efficiencyCap)
        {
            BatchPowerKJ = batchPowerKJ;
            NightPowerKJ = nightPowerKJ;
            BaseNightGain = baseNightGain;
            ExtractionUL = extractionUL;
            IrradiationUL = irradiationUL;
            EfficiencyStep = efficiencyStep;
            EfficiencyCap = efficiencyCap;
        }
    }

    internal readonly struct CentrifugeTuning
    {
        internal readonly int LimitUL, LimitPerPerformanceUL, ParticleThreshold, QualityPerParticle, PowerKJ;
        internal CentrifugeTuning(int limitUL, int limitPerPerformanceUL, int particleThreshold, int qualityPerParticle, int powerKJ)
        {
            LimitUL = limitUL;
            LimitPerPerformanceUL = limitPerPerformanceUL;
            ParticleThreshold = particleThreshold;
            QualityPerParticle = qualityPerParticle;
            PowerKJ = powerKJ;
        }
    }

    internal readonly struct DrugTuning
    {
        internal readonly int DoseUL, Value, CertificationQuality;
        internal readonly double MinimumPurity;
        internal DrugTuning(int doseUL, int value,
            int certificationQuality, double minimumPurity)
        {
            DoseUL = doseUL;
            Value = value;
            CertificationQuality = certificationQuality;
            MinimumPurity = minimumPurity;
        }
    }

    internal readonly struct ReactionTuning
    {
        internal readonly int PercentPerTick, FastPercent, MinimumStepUL, StartUL, CatalystPermille;
        internal readonly double MinTemperature, MaxTemperature, FastTemperature;
        internal ReactionTuning(double minTemperature, double maxTemperature, double fastTemperature,
            int percentPerTick, int fastPercent, int minimumStepUL, int startUL, int catalystPermille)
        {
            MinTemperature = minTemperature;
            MaxTemperature = maxTemperature;
            FastTemperature = fastTemperature;
            PercentPerTick = percentPerTick;
            FastPercent = fastPercent;
            MinimumStepUL = minimumStepUL;
            StartUL = startUL;
            CatalystPermille = catalystPermille;
        }
    }
}
