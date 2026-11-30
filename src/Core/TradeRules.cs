using System;

namespace MedicineCraftingbyKuon
{
    internal enum PurchaseRoute { Vanilla, Refuse, CheckReference, InspectActual }
    internal enum ConfrontationIntent { None, Refuse, AnalyzerPrice, UnlicensedPrice }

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
        internal static TradeVerdict Evaluate(in DrugSnapshot drug, in BuyerSnapshot buyer, in TradeTuning tuning,
            bool offered = false, bool contraband = false)
        {
            var grade = CertificationRules.Status(drug);
            bool pending = grade == Certification.Pending;
            bool managed = MedicineCatalog.TryGetItem(drug.Id, out _);
            bool upper = buyer.Faction == "FACTION_UPPER_LEVEL";
            bool excludes = buyer.RefusesContraband || buyer.BlacklistsContraband || buyer.BuysExceptContraband;
            var route = PurchaseRoute.Vanilla;
            if (managed && offered && buyer.Present)
            {
                if ((pending && upper && buyer.Buying) || (contraband && excludes)) route = PurchaseRoute.Refuse;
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
            return new TradeVerdict(grade, CertificationRules.ContrabandLevel(drug.Id, grade), route, tuning.PendingValueMod,
                quote, detects, intent, new AfterSaleTerms(tuning, buyer.NoEvidence));
        }
    }
}
