using System;
using System.Collections.Generic;
using System.Linq;
using MedicineCraftingbyKuon;

internal static class Program
{
    private static readonly TradeTuning trade = new TradeTuning(50, 75, -4, 50);
    private static int checks;

    private static void Check(bool ok, string scenario)
    {
        if (!ok) throw new Exception(scenario);
        checks++;
    }

    private static void Main()
    {
        TradeMatrix();
        Supply();
        MachineLimits();
        Chemistry();
        Check(DoseRules.SavedActiveUL(5, 50) == 3 && DoseRules.SavedActiveUL(4000, 0) == 0 &&
            DoseRules.SavedActiveUL(4000, double.NaN) == null && DoseRules.SavedActiveUL(4000, 101) == null,
            "An old numeric purity restores whole microlitres, including a real zero dose");
        Check(DoseRules.ReachesMinimum(60, 60) && !DoseRules.ReachesMinimum(59.99, 60) &&
            !DoseRules.ReachesMinimum(double.PositiveInfinity, 30) && !DoseRules.ReachesMinimum(double.NaN, 30),
            "Self-use accepts the inclusive purity gate and rejects invalid measurements");
        Console.WriteLine($"OK  {checks} independent core assertions");
    }

    private static void TradeMatrix()
    {
        var cases = new[] {
            ((string)null, (string)null, (string)null, Certification.Pending),
            ("native", null, null, Certification.Poor),
            ("native", "native", null, Certification.Flawed),
            ("native", null, "other", Certification.Flawed),
            ("native", "other", "native", Certification.WrongIsotope),
            ("other", "other", "native", Certification.Wrong),
            ("native", "native", "other", Certification.Correct)
        };
        foreach (var id in new[] { "unlicensed_phagimycin_pill", "phagimycin_pill", "pink_injector", "salve",
            "PE_immunivax", "large_purple_injector", "black_injector", "pink_alt_injector" })
        {
            bool known = MedicineCatalog.TryGetItem(id, out var identity);
            bool patent = known && id != "salve";
            string issuer = id == "black_injector" ? "pastel" : "carmicheal";
            string Brand(string name) => name == "native" ? issuer : name;
            Check(!known || identity.ReferenceId == (id == "PE_immunivax" ? "large_purple_injector" : id), "Reference identity " + id);
            var stock = new DrugSnapshot(id, true, false, null, null, null);
            Check(CertificationRules.Status(stock) == (!patent ? Certification.Outside : id == "unlicensed_phagimycin_pill"
                ? Certification.Pending : Certification.Correct), "Legacy credentials " + id);
            foreach (var (stamp, isotope, net, expected) in cases)
            {
                var grade = !patent ? Certification.Outside : id == "unlicensed_phagimycin_pill" ? Certification.Pending : expected;
                bool pending = grade == Certification.Pending;
                var drug = new DrugSnapshot(id, true, true, Brand(stamp), Brand(isotope), Brand(net));
                foreach (var faction in new[] { "FACTION_UPPER_LEVEL", "FACTION_MID_LEVEL", "FACTION_LOWER_LEVEL" })
                for (int flags = 0; flags < 256; flags++)
                {
                    bool Flag(int bit) => (flags & bit) != 0;
                    bool buying = Flag(1), analyzer = Flag(2), security = Flag(4), smoke = Flag(8);
                    bool veto = Flag(16), contrabandBuyer = Flag(32), blackId = Flag(64), noEvidence = Flag(128);
                    var buyer = new BuyerSnapshot(faction, buying, security, analyzer, smoke, veto, false, false, contrabandBuyer, blackId, noEvidence);
                    var verdict = TradeRules.Evaluate(drug, buyer, trade, offered: true, contraband: pending);
                    bool upper = faction == "FACTION_UPPER_LEVEL";
                    var route = !known ? PurchaseRoute.Vanilla : pending && (veto || upper && buying) ? PurchaseRoute.Refuse :
                        pending && contrabandBuyer && !blackId ? PurchaseRoute.InspectActual : PurchaseRoute.CheckReference;
                    int? quote = pending && !upper && buying && analyzer && !security ? -25 : (int?)null;
                    var detects = grade switch {
                        Certification.Wrong => true, Certification.Poor => smoke,
                        Certification.Flawed or Certification.WrongIsotope => analyzer, _ => false
                    };
                    var intent = upper || veto ? ConfrontationIntent.Refuse : analyzer && !security ? ConfrontationIntent.AnalyzerPrice :
                        !security && faction == "FACTION_LOWER_LEVEL" ? ConfrontationIntent.UnlicensedPrice : ConfrontationIntent.None;
                    Check(verdict.Status == grade && verdict.Route == route && verdict.QuoteOverride == quote &&
                        verdict.BaseValueMod == -50 && verdict.CanDetect == detects && verdict.Intent == intent &&
                        verdict.AfterSale.NoEvidence == noEvidence && verdict.ContrabandLevel == (pending ? id == "black_injector" ? 3 : 2 : 0),
                        $"{id}/{grade}/{faction}/{flags}");
                }
            }
        }
        var after = TradeRules.Evaluate(DrugSnapshot.FromSale("WrongIsotope"), default, trade);
        Check(after.Status == Certification.WrongIsotope && !after.CanDetect && after.Intent == ConfrontationIntent.None, "Recorded grade without current buyer");
        Check(after.AfterSale.Reputation(2) == -4 && after.AfterSale.Reputation(-7) == -7, "After-sale reputation cap");
        Check(after.AfterSale.Refund(5) == 2 && after.AfterSale.Refund(7) == 4, "Half refund, ties to even");
        foreach (int veto in new[] { 1, 2, 4 })
        {
            var buyer = new BuyerSnapshot("FACTION_MID_LEVEL", true, false, true, false, veto == 1, veto == 2, veto == 4, true, false, false);
            var stripped = new DrugSnapshot("PE_immunivax", true, true, null, "carmicheal", "pastel");
            var result = TradeRules.Evaluate(stripped, buyer, trade, offered: true, contraband: true);
            Check(result.Route == PurchaseRoute.Refuse && result.QuoteOverride == -25 && result.Status == Certification.Pending, "Veto after exposure " + veto);
            var sample = new DrugSnapshot("PE_immunivax", true, true, null, null, null);
            Check(TradeRules.Evaluate(sample, buyer, trade, offered: false, contraband: true).Route == PurchaseRoute.Vanilla, "Sample recursion guard");
        }
    }

    private static void Supply()
    {
        var black = MedicineCatalog.Black;
        var plate = MedicineCatalog.PastelPlate;
        Check(SupplyRules.Remaining(new[] { plate, black, black, black }, new[] { black, "old_receipt", black })
            .SequenceEqual(new[] { plate, black }), "Receipts remove each supplied unit once and tolerate retired item IDs");
        Check(SupplyRules.OfferMondayChip(8, 1) && !SupplyRules.OfferMondayChip(8, 8) && !SupplyRules.OfferMondayChip(9, 8),
            "Monday chip follows the day and placement receipt");
        Check(!SupplyRules.PlateUnlocked(plate, 3) && SupplyRules.PlateUnlocked(plate, 4) &&
            SupplyRules.PlateUnlocked(MedicineCatalog.CarmichealPlate, 2), "Both plates follow their chemist tiers");
    }

    private static void MachineLimits()
    {
        Check(CertifierBatchRules.Materials(0, 2, 60, 0, 1, 0) == CertifierIssue.Quality &&
            CertifierBatchRules.Materials(2, 0, 60, 59, 1, 0) == CertifierIssue.Isotope &&
            CertifierBatchRules.Materials(2, 0, 60, 60, 1, 0) == CertifierIssue.Chip &&
            CertifierBatchRules.Materials(2, 0, 60, 60, 1, 1) == CertifierIssue.None,
            "Certification reports the first missing resource and allows exact payment");
        Check(ChipProgress.Advance(3000000000L, 97, 204) == (3000000003L, 1), "Stacked nightly charge retains long values and leftover points");
        Check(CertifierTray.TraySections(3) == 1 && CertifierTray.TraySections(4) == 2 && CertifierTray.TraySections(8) == 3,
            "Installed tray sections determine the number of network charges");
        Check(CentrifugeRatings.CompareComponents(8, 1, "a", 7, 500, "b") < 0 &&
            CentrifugeRatings.CompareComponents(8, 99, "b", 8, 5, "a") < 0 &&
            CentrifugeRatings.CompareComponents(8, 1, "a", 8, 1, "b") < 0, "Default separation orders by size, amount, then stable liquid ID");
        var gates = new Dictionary<Drug, DrugTuning>();
        foreach (var pair in new[] { (Drug.Phagimycin, 0), (Drug.Oxymo, 50), (Drug.Immunivax, 100), (Drug.Synaprest, 200) })
            gates[pair.Item1] = new DrugTuning(0, 0, pair.Item2, 0);
        var balance = new BalanceTuning(default, trade, new CertifierTuning(12, 10, 50, 20, 20, 10, 150),
            new CentrifugeTuning(20000, 200, 200, 2, 12), null, gates, null,
            new Dictionary<string, int> { ["carmicheal"] = 100, ["pastel"] = 240 });
        foreach (int bonus in new[] { -101, -1, 0, 9, 10, 49, 50, 99, 100, 149, 150, 199, 200, 239, 240 })
        {
            var r = new CertifierRatings(balance, bonus, bonus, bonus);
            Check(r.NightGain == Math.Max(0, 50 + 50 * bonus / 100) && r.NightPower == Math.Max(1, 10 - 10 * bonus / 100) &&
                r.BatchPower == Math.Max(1, 12 - 12 * bonus / 100), "Power and night " + bonus);
            int discount = Math.Clamp(bonus, 0, 150) / 10;
            Check(r.IrradiationUL == 20 - discount && r.ExtractionUL == 20 && r.SmartExtractionUL == discount, "Irradiation " + bonus);
            Check(MedicineCatalog.Certified.Count(r.CanCertify) == new[] {0, 50, 100, 200}.Count(n => bonus >= n), "Quality tiers " + bonus);
            Check(MedicineCatalog.Issuers.Count(r.CanExtract) == new[] {100, 240}.Count(n => bonus >= n), "Extraction tiers " + bonus);
        }
        var spin = new CentrifugeRatings(balance.Centrifuge, -101, -3, -10);
        Check(spin.Limit == 0 && spin.Threshold == 201 && spin.Cost == 13 && spin.QualityNeeded(200) == 2, "Negative and truncated centrifuge ratings");
    }

    private static void Chemistry()
    {
        var oxymo = ReactionRules.For(Drug.Oxymo);
        var t = new ReactionTuning(50, 60, 55, 5, 10, 100, 0, 0);
        foreach (var (temp, expected) in new[] { (49.9, 0), (50, 200), (54.9, 200), (55, 400), (60, 400), (60.1, 0) })
            Check(ReactionRules.Step(oxymo, t, new ReactionInput(4000, 4500, 0, 0, 0, temp), default).Units == expected, "Oxymo " + temp);
        Check(ReactionRules.Step(oxymo, t, new ReactionInput(2010, 2010, 0, 0, 0, 50), default).Units == 100, "Oxymo midpoint");
        Check(ReactionRules.Step(oxymo, t, new ReactionInput(4000, 4500, 0, 0, int.MaxValue - 1, 55), default).Units == 0, "Oxymo full output");
        var pill = ReactionRules.For(Drug.Phagimycin);
        t = new ReactionTuning(40, 50, 0, 0, 0, 0, 2000, 100);
        var step = ReactionRules.Step(pill, t, new ReactionInput(2000, 2000, 0, 0, 0, 40), default);
        Check(step.Units == 200 && step.Progress.Initial == 1800 && pill.Reagents[1].Consumed == 0, "Catalyst and partial batch");
        Check(ReactionRules.LiquidChanged(pill, new ReactionInput(1000, 2000, 0, 0, 0, 0), step.Progress).Progress.Initial == 1000, "Pour clamps remainder");
        foreach (var kind in new[] { Drug.Salve, Drug.Immunivax })
        {
            var recipe = ReactionRules.For(kind);
            var input = kind == Drug.Salve ? new ReactionInput(100, 200, 0, 0, 0, 150) : new ReactionInput(200,100,100,0,0,150);
            t = new ReactionTuning(140, 160, 0, 5, 0, 0, 0, 0);
            var first = ReactionRules.Step(recipe, t, input, default);
            Check(first.Units == 5 && first.Progress.Initial == 100 && first.Progress.Remaining == 95 && first.Progress.Elapsed == 5, kind + " saved slots");
            var next = new ReactionInput(input.A - first.Units * recipe.Reagents[0].Consumed,
                input.B - first.Units * recipe.Reagents[1].Consumed, kind == Drug.Immunivax ? 95 : 0, 0, 0, 150);
            Check(ReactionRules.Step(recipe, t, next, first.Progress).Progress.Remaining == 90, kind + " resume");
            Check(ReactionRules.LiquidChanged(recipe, input, first.Progress).UpdateProgress, kind + " refill");
        }
        var black = ReactionRules.For(Drug.Synaprest);
        Check(ReactionRules.Step(black, default, new ReactionInput(20, 20, 20, 20, int.MaxValue - 15, 0), default).Units == 3 &&
            ReactionRules.Step(black, default, new ReactionInput(20, 20, 20, 20, 0, 0, false), default).Units == 0, "Locked and capacity-limited Synaprest");
    }
}
