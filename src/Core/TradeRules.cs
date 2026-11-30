using System;

namespace MedicineCraftingbyKuon
{
    // The grade names are persisted verbatim on sold items.
    internal enum Certification { Outside, Pending, Poor, Flawed, WrongIsotope, Wrong, Correct }
    internal enum PurchaseRoute { Vanilla, Refuse, CheckReference, InspectActual }
    internal enum ConfrontationIntent { None, Refuse, AnalyzerPrice, UnlicensedPrice }

    internal readonly struct DrugSnapshot
    {
        internal readonly string Id, Stamp, Isotope, Network;
        internal readonly bool HasState, HasOrigin, Owned, Reference, Contraband;
        internal readonly Certification? RecordedGrade;

        internal DrugSnapshot(string id, bool hasState, bool hasOrigin, string stamp, string isotope, string network,
            bool owned = false, bool reference = false, bool contraband = false)
        {
            Id = id; HasState = hasState; HasOrigin = hasOrigin; Stamp = stamp; Isotope = isotope; Network = network;
            Owned = owned; Reference = reference; Contraband = contraband; RecordedGrade = null;
        }

        private DrugSnapshot(Certification grade) : this() { RecordedGrade = grade; }
        internal static DrugSnapshot FromFeature(string id) => FromFeature(TradeRules.FeatureGrade(id));
        internal static DrugSnapshot FromFeature(Certification grade) => new DrugSnapshot(grade);
        internal static DrugSnapshot FromSale(string grade) =>
            new DrugSnapshot(Enum.TryParse(grade, out Certification saved) ? saved : Certification.Flawed);
    }

    internal readonly struct BuyerSnapshot
    {
        internal readonly string Faction;
        internal readonly bool Present, Buying, Security, Analyzer, DetectsFakeCigarettes, RefusesContraband,
            BlacklistsContraband, BuysExceptContraband, BuysContraband, BlacklistsReference, NoEvidence;
        internal BuyerSnapshot(string faction, bool buying, bool security, bool analyzer, bool detectsFakeCigarettes,
            bool refusesContraband, bool blacklistsContraband, bool buysExceptContraband, bool buysContraband,
            bool blacklistsReference, bool noEvidence)
        {
            Present = true; Faction = faction; Buying = buying; Security = security; Analyzer = analyzer;
            DetectsFakeCigarettes = detectsFakeCigarettes; RefusesContraband = refusesContraband;
            BlacklistsContraband = blacklistsContraband; BuysExceptContraband = buysExceptContraband;
            BuysContraband = buysContraband; BlacklistsReference = blacklistsReference; NoEvidence = noEvidence;
        }
    }

    internal readonly struct AfterSaleTerms
    {
        internal readonly bool NoEvidence;
        private readonly TradeTuning tuning;
        internal AfterSaleTerms(in TradeTuning tuning, bool noEvidence) { this.tuning = tuning; NoEvidence = noEvidence; }
        internal int Reputation(int current) => Math.Min(current, tuning.ReputationLimit);
        internal int Refund(int paid) => (int)Math.Round(paid * (double)tuning.RefundPercent / 100, MidpointRounding.ToEven);
    }

    internal readonly struct TradeVerdict
    {
        internal readonly Certification Status;
        internal readonly int ContrabandLevel, BaseValueMod;
        internal readonly int? QuoteOverride;
        internal readonly PurchaseRoute Route;
        internal readonly bool CanDetect;
        internal readonly ConfrontationIntent Intent;
        internal readonly AfterSaleTerms AfterSale;
        internal TradeVerdict(Certification status, int level, PurchaseRoute route, int baseValueMod, int? quote,
            bool detects, ConfrontationIntent intent, AfterSaleTerms afterSale)
        {
            Status = status; ContrabandLevel = level; Route = route; BaseValueMod = baseValueMod; QuoteOverride = quote;
            CanDetect = detects; Intent = intent; AfterSale = afterSale;
        }
    }

    internal static class TradeRules
    {
        // Indexed by Certification. Names and identifiers are both part of the item save format.
        private static readonly string[] featureIds = { null, SaveKeys.PendingFeature, SaveKeys.PoorFeature,
            SaveKeys.FlawedFeature, SaveKeys.WrongIsotopeFeature, SaveKeys.WrongFeature, SaveKeys.CertifiedFeature };
        internal static string FeatureId(Certification grade) => featureIds[(int)grade];
        internal static Certification FeatureGrade(string id)
        {
            int index = Array.IndexOf(featureIds, id);
            return index < 0 ? Certification.Outside : (Certification)index;
        }

        internal static string Credential(string id, bool hasOrigin, string recorded)
        {
            if (id == MedicineCatalog.LoosePill) return null;
            return hasOrigin ? recorded : MedicineCatalog.TryGetItem(id, out var item) ? item.Company : null;
        }

        internal static Certification Status(in DrugSnapshot drug)
        {
            if (drug.RecordedGrade.HasValue) return drug.RecordedGrade.Value;
            if (!drug.HasState || !MedicineCatalog.TryGetItem(drug.Id, out var item) || item.Company == null) return Certification.Outside;
            string stamp = Credential(drug.Id, drug.HasOrigin, drug.Stamp);
            if (string.IsNullOrEmpty(stamp)) return Certification.Pending;
            if (stamp != item.Company) return Certification.Wrong;
            string isotope = Credential(drug.Id, drug.HasOrigin, drug.Isotope);
            bool irradiated = !string.IsNullOrEmpty(isotope);
            if (irradiated && isotope != item.Company) return Certification.WrongIsotope;
            bool network = !string.IsNullOrEmpty(Credential(drug.Id, drug.HasOrigin, drug.Network));
            if (network && irradiated) return Certification.Correct;
            return network || irradiated ? Certification.Flawed : Certification.Poor;
        }

        internal static TradeVerdict Evaluate(in DrugSnapshot drug, in BuyerSnapshot buyer, in TradeTuning tuning)
        {
            var grade = Status(drug);
            bool pending = grade == Certification.Pending;
            bool managed = MedicineCatalog.TryGetItem(drug.Id, out var item);
            bool upper = buyer.Faction == "FACTION_UPPER_LEVEL";
            bool excludes = buyer.RefusesContraband || buyer.BlacklistsContraband || buyer.BuysExceptContraband;
            var route = PurchaseRoute.Vanilla;
            if (managed && drug.Owned && !drug.Reference && buyer.Present)
            {
                if ((pending && upper && buyer.Buying) || (drug.Contraband && excludes)) route = PurchaseRoute.Refuse;
                else if (pending && buyer.BuysContraband && !buyer.BlacklistsReference) route = PurchaseRoute.InspectActual;
                else route = PurchaseRoute.CheckReference;
            }
            bool analyzerPrice = buyer.Present && !buyer.Security && buyer.Analyzer;
            bool detects = buyer.Present && (grade == Certification.Wrong ||
                ((grade == Certification.Flawed || grade == Certification.WrongIsotope) && buyer.Analyzer) ||
                (grade == Certification.Poor && buyer.DetectsFakeCigarettes));
            var intent = upper || excludes ? ConfrontationIntent.Refuse : analyzerPrice ? ConfrontationIntent.AnalyzerPrice :
                !buyer.Security && buyer.Faction == "FACTION_LOWER_LEVEL" ? ConfrontationIntent.UnlicensedPrice : ConfrontationIntent.None;
            int? quote = pending && analyzerPrice && !upper && buyer.Buying ? tuning.AnalyzerPricePercent - 100 : (int?)null;
            return new TradeVerdict(grade, pending ? item.PendingLevel : 0, route, tuning.PendingPricePercent - 100,
                quote, detects, intent, new AfterSaleTerms(tuning, buyer.NoEvidence));
        }
    }
}
