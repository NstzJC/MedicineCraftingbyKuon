namespace MedicineCraftingbyKuon
{
    internal enum ConfrontationIntent { None, Refuse, AnalyzerPrice, UnlicensedPrice }

    internal readonly struct BuyerSnapshot
    {
        internal readonly string Faction;
        internal readonly bool Present, Buying, Security, Analyzer, DetectsFakeCigarettes, ExcludesContraband;
        internal BuyerSnapshot(string faction, bool buying, bool security, bool analyzer, bool detectsFakeCigarettes, bool excludesContraband)
        {
            Present = true;
            Faction = faction;
            Buying = buying;
            Security = security;
            Analyzer = analyzer;
            DetectsFakeCigarettes = detectsFakeCigarettes;
            ExcludesContraband = excludesContraband;
        }
    }

    internal readonly struct TradeVerdict
    {
        internal readonly Certification Status;
        internal readonly bool RefusesOffer, CanDetect;
        internal readonly int? QuoteOverride;
        internal readonly ConfrontationIntent Intent;

        internal TradeVerdict(Certification status, bool refuses, bool detects, int? quote, ConfrontationIntent intent)
        {
            Status = status;
            RefusesOffer = refuses;
            CanDetect = detects;
            QuoteOverride = quote;
            Intent = intent;
        }
    }

    internal static class TradeRules
    {
        internal static bool AcceptsOxymoForImmunivax(int oxymoUL, int totalUL) =>
            totalUL > 0 && oxymoUL <= totalUL && 100L * oxymoUL >= 60L * totalUL;

        internal static TradeVerdict Evaluate(in DrugSnapshot drug, in BuyerSnapshot buyer, in TradeTuning tuning,
            bool contraband = false)
        {
            var grade = CertificationRules.Status(drug);
            bool pending = grade == Certification.Pending;
            bool upper = buyer.Faction == "FACTION_UPPER_LEVEL";
            bool refuses = buyer.Present && ((pending && upper && buyer.Buying) || (contraband && buyer.ExcludesContraband));
            bool analyzerPrice = buyer.Present && !buyer.Security && buyer.Analyzer;
            bool detects = buyer.Present && (grade == Certification.Wrong ||
                ((grade == Certification.Flawed || grade == Certification.WrongIsotope) && buyer.Analyzer) ||
                (grade == Certification.Poor && buyer.DetectsFakeCigarettes));
            var intent = upper || buyer.ExcludesContraband ? ConfrontationIntent.Refuse : analyzerPrice ? ConfrontationIntent.AnalyzerPrice :
                !buyer.Security && buyer.Faction == "FACTION_LOWER_LEVEL" ? ConfrontationIntent.UnlicensedPrice : ConfrontationIntent.None;
            int? quote = pending && analyzerPrice && !upper && buyer.Buying ? tuning.AnalyzerPricePercent - 100 : (int?)null;
            return new TradeVerdict(grade, refuses, detects, quote, intent);
        }
    }
}
