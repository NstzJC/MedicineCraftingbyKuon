using System;
using System.Collections.Generic;
using System.Linq;
using MedicineCraftingbyKuon;

internal static partial class Program
{
    private static readonly TradeTuning trade = new TradeTuning(50, 75);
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
        ReactionInvariants();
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
            ((string)null, (string)null, (string)null, Certification.Pending, Certification.Pending),
            ("native", null, null, Certification.Poor, Certification.Poor),
            ("native", "native", null, Certification.Correct, Certification.Flawed),
            ("native", null, "other", Certification.Poor, Certification.Flawed),
            ("native", "other", "native", Certification.WrongIsotope, Certification.WrongIsotope),
            ("other", "other", "native", Certification.Wrong, Certification.Wrong),
            ("native", "native", "other", Certification.Correct, Certification.Correct)
        };
        foreach (var id in new[] { "unlicensed_phagimycin_pill", "phagimycin_pill", "pink_injector", "salve",
            "large_purple_injector", "black_injector", "pink_alt_injector", MedicineCatalog.White })
        {
            bool patent = MedicineCatalog.TryGetItem(id, out var identity) && identity.Company != null;
            string Brand(string name) => name == "native" ? identity.Company : name;
            var stock = new DrugSnapshot(id, true, false, null, null, null);
            Check(CertificationRules.Status(stock) == (!patent ? Certification.Outside : id == MedicineCatalog.LoosePill
                ? Certification.Pending : Certification.Correct), "Unmarked stock " + id);
            foreach (var (stamp, isotope, net, carmicheal, pastel) in cases)
            {
                var grade = !patent ? Certification.Outside : id == MedicineCatalog.LoosePill ? Certification.Pending :
                    identity.Company == MedicineCatalog.Carmicheal ? carmicheal : pastel;
                if (id == MedicineCatalog.White)
                    grade = stamp switch { null => Certification.Pending, "native" => Certification.Correct, _ => Certification.Wrong };
                var drug = new DrugSnapshot(id, true, true, Brand(stamp), Brand(isotope), Brand(net));
                foreach (var faction in new[] { "FACTION_UPPER_LEVEL", "FACTION_MID_LEVEL", "FACTION_LOWER_LEVEL" })
                for (int flags = 0; flags < 32; flags++)
                {
                    bool Flag(int bit) => (flags & bit) != 0;
                    bool buying = Flag(1), analyzer = Flag(2), security = Flag(4), smoke = Flag(8), veto = Flag(16);
                    bool pending = grade == Certification.Pending;
                    var buyer = new BuyerSnapshot(faction, buying: buying, security: security, analyzer: analyzer,
                        detectsFakeCigarettes: smoke, excludesContraband: veto);
                    var verdict = TradeRules.Evaluate(CertificationRules.Status(drug), buyer, trade, contraband: pending);
                    bool upper = faction == "FACTION_UPPER_LEVEL";
                    int? quote = pending && !upper && buying && analyzer && !security ? -25 : (int?)null;
                    bool detects = grade == Certification.Wrong || grade == Certification.Poor && smoke ||
                        (grade == Certification.Flawed || grade == Certification.WrongIsotope) && analyzer;
                    var intent = upper || veto ? ConfrontationIntent.Refuse : analyzer && !security ? ConfrontationIntent.AnalyzerPrice :
                        !security && faction == "FACTION_LOWER_LEVEL" ? ConfrontationIntent.UnlicensedPrice : ConfrontationIntent.None;
                    Check(verdict.Status == grade && verdict.RefusesOffer == (pending && (veto || upper && buying)) &&
                        verdict.QuoteOverride == quote && verdict.CanDetect == detects && verdict.Intent == intent &&
                        CertificationRules.ContrabandLevel(id, grade) == (pending ? identity.PendingLevel : 0),
                        $"{id}/{grade}/{faction}/{flags}");
                }
            }
        }
    }

    private static void Supply()
    {
        var black = MedicineCatalog.Black;
        var plate = MedicineCatalog.PastelPlate;
        Check(SupplyRules.Remaining(new[] { plate, black, black, black }, new[] { black, "old_receipt", black })
            .SequenceEqual(new[] { plate, black }), "Receipts remove each supplied unit once and tolerate retired item IDs");
        Check(SupplyRules.OfferChip(8, 1, 2) && !SupplyRules.OfferChip(8, 8, 2), "Monday chip and same-day receipt");
        var weekdays = Enumerable.Range(1, 700).Where(day => day % 7 != 1).ToArray();
        var offered = weekdays.Where(day => SupplyRules.OfferChip(day, -1, 2)).ToArray();
        Check(offered.Length > 35 && offered.Length < 90 && offered.All(day => SupplyRules.OfferChip(day, -1, 2) &&
            !SupplyRules.OfferChip(day, day, 2)), "Weekday chip draw uses a repeatable ten-percent roll");
        Check(weekdays.Any(day => SupplyRules.OfferChip(day, -1, 2) != SupplyRules.OfferChip(day, -1, 3)),
            "The daily decision is independent across save slots");
        Check(!SupplyRules.PlateUnlocked(plate, 3) && SupplyRules.PlateUnlocked(plate, 4) &&
            SupplyRules.PlateUnlocked(MedicineCatalog.CarmichealPlate, 2) &&
            !SupplyRules.PlateUnlocked(MedicineCatalog.AshvinsPlate, 2) && SupplyRules.PlateUnlocked(MedicineCatalog.AshvinsPlate, 3),
            "The chemist unlocks Carmicheal, Ashvin Medical, then Pastel");
    }

    private static void MachineLimits()
    {
        Check(CertifierBatchRules.Materials(0, 2, 60, 0, 1, 0) == CertifierIssue.Quality &&
            CertifierBatchRules.Materials(2, 0, 60, 59, 1, 0) == CertifierIssue.Isotope &&
            CertifierBatchRules.Materials(2, 0, 60, 60, 1, 0) == CertifierIssue.Chip &&
            CertifierBatchRules.Materials(2, 0, 60, 60, 1, 1) == CertifierIssue.None,
            "Certification reports the first missing resource and allows exact payment");
        Check(CertifierBatchRules.Materials(1, 0, long.MaxValue, long.MaxValue, 0, 0) == CertifierIssue.None &&
            CertifierBatchRules.Materials(1, 0, (decimal)long.MaxValue + 1, long.MaxValue, 0, 0) == CertifierIssue.BatchTooLarge,
            "The isotope reservoir can pay its exact capacity and rejects one unit more");
        Check(ChipProgress.TryAdvance(3000000000L, 97, 204, out var next) && next == (3000000003L, 1),
            "Stacked nightly charge retains long values and leftover points");
        Check(ChipProgress.TryAdvance(long.MaxValue - 1, 99, 50, out next) && next == (long.MaxValue, 49) &&
            ChipProgress.TryAdvance(long.MaxValue, 0, 50, out next) && next == (long.MaxValue, 50),
            "A full chip counter still permits representable progress");
        Check(!ChipProgress.TryAdvance(long.MaxValue, 99, 50, out _) &&
            !ChipProgress.TryAdvance(long.MaxValue - 1, 99, int.MaxValue, out _),
            "Unrepresentable overnight charges are rejected without throwing");
        Check(CertifierTray.TraySections(3) == 1 && CertifierTray.TraySections(4) == 2 && CertifierTray.TraySections(8) == 3,
            "Installed tray sections determine the number of network charges");
        Check(CentrifugeRatings.CompareComponents(8, 1, "a", 7, 500, "b") < 0 &&
            CentrifugeRatings.CompareComponents(8, 99, "b", 8, 5, "a") < 0 &&
            CentrifugeRatings.CompareComponents(8, 1, "a", 8, 1, "b") < 0, "Default separation orders by size, amount, then stable liquid ID");
        var gates = new Dictionary<Drug, DrugTuning>();
        foreach (var pair in new[] { (Drug.Phagimycin, 0), (Drug.Oxymo, 25), (Drug.Immunivax, 50), (Drug.Synaprest, 100), (Drug.Naloxgone, 0), (Drug.BlueBlood, 50) })
            gates[pair.Item1] = new DrugTuning(0, 0, pair.Item2, 0);
        var balance = new BalanceTuning(default, trade, new CertifierTuning(12, 10, 50, 1, 20, 20, 5, 75),
            new CentrifugeTuning(20000, 200, 180, 1, 12), null, gates, null,
            new Dictionary<string, int> { ["carmicheal"] = 50, ["ashvins"] = 80, ["pastel"] = 120 });
        foreach (int bonus in new[] { -101, -1, 0, 4, 5, 6, 24, 25, 26, 49, 50, 51, 74, 75, 76, 79, 80, 81, 99, 100, 101, 119, 120, 121 })
        {
            var r = new CertifierRatings(balance, bonus, bonus, bonus, ModuleInfluence.Normal);
            Check(r.NightGain == Math.Max(0, 50 + bonus) && r.NightPower == Math.Max(1, 10 - 10 * bonus / 100) &&
                r.BatchPower == Math.Max(1, 12 - 12 * bonus / 100), "Power and night " + bonus);
            int discount = Math.Clamp(bonus, 0, 75) / 5;
            Check(r.IrradiationUL == 20 - discount && r.ExtractionUL == 20 && r.SmartExtractionUL == discount, "Irradiation " + bonus);
            Check(MedicineCatalog.CertifiableMedicines.Count(r.CanCertify) == new[] {0, 25, 50, 100, 0, 50}.Count(n => bonus >= n), "Quality tiers " + bonus);
            Check(MedicineCatalog.Issuers.Count(r.CanExtract) == new[] {50, 80, 120}.Count(n => bonus >= n), "Extraction tiers " + bonus);
        }
        var spin = new CentrifugeRatings(balance.Centrifuge, -101, -3, -10, ModuleInfluence.Normal);
        Check(spin.Limit == 0 && spin.Threshold == 183 && spin.Cost == 13 && spin.QualityNeeded(180) == 3, "Negative and truncated centrifuge ratings");
        foreach (decimal factor in new[] { 0.2m, 0.33m, 0.5m, 1m, 1.5m, 2m })
        {
            var scaled = new ModuleInfluence(factor, 1m, factor);
            var night = new CertifierRatings(balance, 480, 0, 64, scaled);
            Check(night.NightGain == 50 + (int)(480 * factor) && night.BatchPower == 5, "Performance independent from efficiency " + factor);
            foreach (var issuer in MedicineCatalog.Issuers)
            {
                int gate = (int)night.ExtractionGate(issuer);
                Check(gate * factor >= balance.ExtractionPerformance[issuer.Id] && (gate - 1) * factor < balance.ExtractionPerformance[issuer.Id],
                    "First usable installed performance " + factor);
            }
            foreach (int size in new[] { 160, 180, 185 })
            {
                var tuning = new CentrifugeTuning(20000, 200, 180, 3, 12);
                var start = new CentrifugeRatings(tuning, 0, -200, 0, scaled);
                int gate = -200 + (int)start.QualityNeeded(size);
                Check(new CentrifugeRatings(tuning, 0, gate, 0, scaled).Threshold <= size &&
                    new CentrifugeRatings(tuning, 0, gate - 1, 0, scaled).Threshold > size, "First usable installed quality " + factor);
            }
        }
        var asymmetric = new ModuleInfluence(0.5m, 2m, 0.2m);
        var mixed = new CertifierRatings(balance, -3, 249, -10, asymmetric);
        Check(mixed.NightGain == 49 && mixed.NightPower == 12 && mixed.IrradiationUL == 20 &&
            mixed.QualityGate(MedicineCatalog.CertifiableMedicines.Single(m => m.Drug == Drug.Immunivax)) == 250, "Negative and independent module contributions");
        var bare = new CentrifugeRatings(balance.Centrifuge, 0, 0, 0, asymmetric);
        Check(bare.Limit == 20000 && bare.Cost == 12 && bare.Threshold == 180, "Bare centrifuge keeps its base values");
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
        foreach (int size in new[] { 1, 3, 17, 1001, 100000, int.MaxValue })
        foreach (int percent in new[] { 5, 10, 13, 100 })
        {
            int remaining = size;
            BatchProgress saved = default;
            for (int tick = 1; tick <= ReactionRules.BatchSeconds(percent); tick++)
            {
                var delta = ReactionRules.AdvanceBatch(remaining, int.MaxValue, percent, saved);
                remaining -= delta.Units;
                saved = delta.Progress;
                Check(remaining == size - (long)size * Math.Min(100, tick * percent) / 100 &&
                    saved.Present == (remaining != 0), "Fixed batch rounds cumulatively and clears at completion");
            }
        }
        foreach (int percent in new[] { 10, 23, 99, 100, 150, 299, 300 })
        foreach (int yield in new[] { 1, 2, 4 })
        {
            long total = 0;
            for (int left = 101; left > 0; left -= 7)
                total += ReactionYield.Produced(left, Math.Min(7, left), yield, percent);
            Check(total == 101 * yield * percent / 100, "Yield rounds once over an uneven batch");
            Check(ReactionYield.Produced(int.MaxValue, int.MaxValue, yield, percent) == (long)int.MaxValue * yield * percent / 100,
                "Yield uses wide intermediates");
        }
        var black = ReactionRules.For(Drug.Synaprest);
        t = new ReactionTuning(0, 0, 0, 10, 0, 0, 0, 0);
        Check(ReactionRules.Step(black, t, new ReactionInput(20, 20, 20, 20, int.MaxValue - 3, 0), default).Units == 0 &&
            ReactionRules.Step(black, t, new ReactionInput(20, 20, 20, 20, 0, 25), default).Units == 2, "Synaprest is limited by material and remaining output capacity");
        Check(ReactionRules.For(Drug.Salve).Yield == 2 && black.Yield == 2 && ReactionRules.For(Drug.Immunivax).Yield == 4,
            "Salve and Synaprest retain two units per set and Immunivax retains four");
    }
}
