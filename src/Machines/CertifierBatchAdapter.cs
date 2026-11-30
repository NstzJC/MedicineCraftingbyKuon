using System;
using System.Collections.Generic;
using System.Linq;
using static MedicineCraftingbyKuon.CertifierTray;

namespace MedicineCraftingbyKuon
{
    internal sealed class CertifierBatch
    {
        internal readonly List<(GameItem Drug, CertificateWork Work)> Items = new List<(GameItem, CertificateWork)>();
        internal readonly HashSet<string> Locked = new HashSet<string>();
        internal long Count, BelowGate;
        internal int Power, Mode;
        internal bool Network;
        internal int NetworkRate;
        internal Dictionary<string, long> ExtractedUL;
        internal bool Extracting => ExtractedUL != null;
        internal bool PreserveIsotope;
        internal int ExtractionPerUnitUL;
        internal long IrradiatedUnits;
        internal int UnitIsotopeUL;
        internal bool Isotope => IrradiatedUnits > 0;
        internal long IsotopeCost => IrradiatedUnits * UnitIsotopeUL;
        internal string Company;
        internal long AvailableCharges;
        internal CertifierIssue Issue;
    }

    internal readonly struct CertifierBatchAdapter
    {
        private readonly GameItem machine;
        private readonly GameSlotInventory plate, chip, battery;
        private readonly GameGridInventory drugs;

        internal CertifierBatchAdapter(GameItem machine, GameSlotInventory plate, GameGridInventory drugs,
            GameSlotInventory chip, GameSlotInventory battery)
        {
            this.machine = machine;
            this.plate = plate;
            this.drugs = drugs;
            this.chip = chip;
            this.battery = battery;
        }

        internal static int TrayIngots(GameItem item) =>
            Math.Min(MaxIngots, Math.Max(0, item.GetTagReadonly(SaveKeys.TrayIngots).GetInt()));
        internal bool Operational => Entry.Enabled && GeneralHelper.IsItemEffectivelyOwned(machine) && !machine.IsTag("BROKEN_MACHINE_TAG");
        internal int Stat(string tag) => machine.GetTagReadonly(tag).GetInt();
        internal static CertifierRatings Ratings(int performance = 0, int quality = 0, int efficiency = 0) =>
            new CertifierRatings(Settings.Current, performance, quality, efficiency);

        internal CertifierBatch Preview(int mode)
        {
            int quality = Stat(ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT);
            var company = CompanyPlates.Company(plate.childItem);
            int efficiency = Stat(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT);
            var ratings = Ratings(quality: quality, efficiency: efficiency);
            var b = new CertifierBatch { UnitIsotopeUL = ratings.IrradiationUL, NetworkRate = TraySections(TrayIngots(machine)),
                Power = ratings.BatchPower, Company = company, Mode = mode };
            if (!Operational) b.Issue = CertifierIssue.Machine;
            else if (company == null || !GeneralHelper.IsItemEffectivelyOwned(plate.childItem)) b.Issue = CertifierIssue.Plate;
            if (b.Issue != CertifierIssue.None) return b;
            Plan(b, drugs.childItems.Where(GeneralHelper.IsItemEffectivelyOwned), quality);
            b.AvailableCharges = b.Network ? AvailableCharges : 0;
            b.Issue = CertifierBatchRules.Materials(b.Count, b.BelowGate, b.IsotopeCost,
                b.Isotope ? Stock(machine, b.Company) : 0, b.Network ? b.NetworkRate : 0, b.AvailableCharges);
            if (b.Issue == CertifierIssue.None && !Powered(b.Power)) b.Issue = CertifierIssue.Power;
            return b;
        }

        private static bool TryGetDonor(GameItem drug, out string company, out int requiredPerformance)
        {
            company = null;
            requiredPerformance = 0;
            if (!BrandCertification.CanExtract(drug) || GeneralHelper.IsDisplayOnly(drug) || !GeneralHelper.IsItemEffectivelyOwned(drug)) return false;
            company = BrandCertification.NativeCompany(drug.identifier);
            return Settings.Current.ExtractionPerformance.TryGetValue(company, out requiredPerformance);
        }

        internal static bool CanHighlight(GameItem drug, int performance) =>
            TryGetDonor(drug, out _, out int requiredPerformance) && performance >= requiredPerformance;

        internal static bool NeedsCertificationHighlight(GameItem drug)
        {
            if (!BrandCertification.CanLoad(drug) || GeneralHelper.IsDisplayOnly(drug) ||
                !GeneralHelper.IsItemEffectivelyOwned(drug)) return false;
            var status = BrandCertification.Status(drug);
            return status != Certification.Outside && status != Certification.Correct;
        }

        internal CertifierBatch ExtractionPreview()
        {
            int efficiency = Stat(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT);
            bool preserve = machine.state.IsTag(SaveKeys.SmartExtraction);
            var ratings = Ratings(efficiency: efficiency);
            var b = new CertifierBatch {
                ExtractedUL = new Dictionary<string, long>(),
                PreserveIsotope = preserve,
                ExtractionPerUnitUL = preserve ? ratings.SmartExtractionUL : ratings.ExtractionUL
            };
            if (!Operational)
            {
                b.Issue = CertifierIssue.Machine;
                return b;
            }
            if (b.ExtractionPerUnitUL == 0)
            {
                b.Issue = CertifierIssue.SmartYield;
                return b;
            }

            int performance = Stat(ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT);
            foreach (var drug in drugs.childItems)
            {
                if (!TryGetDonor(drug, out var company, out int gate)) continue;
                if (performance < gate)
                {
                    b.BelowGate += drug.unitCount;
                    b.Locked.Add(L.T("certifier_locked_perf", "{0}（需 {1}% 性能）", drug.name, gate));
                    continue;
                }
                long amount = (long)drug.unitCount * b.ExtractionPerUnitUL;
                b.ExtractedUL.TryGetValue(company, out long collected);
                b.ExtractedUL[company] = checked(collected + amount);
                b.Count += drug.unitCount;
                b.Items.Add((drug, default));
            }
            if (b.Count == 0) b.Issue = b.BelowGate > 0 ? CertifierIssue.Performance : CertifierIssue.NoDonors;
            else b.Power = ratings.BatchPower;
            if (b.Issue == CertifierIssue.None && !CanCredit(b.ExtractedUL)) b.Issue = CertifierIssue.StockFull;
            if (b.Issue == CertifierIssue.None && !Powered(b.Power)) b.Issue = CertifierIssue.Power;
            return b;
        }

        private static void Plan(CertifierBatch b, IEnumerable<GameItem> items, int quality)
        {
            foreach (var drug in items)
            {
                if (!BrandCertification.CanLoad(drug)) continue;
                var work = new CertificateWork(MedicineItemAdapter.ReadCredentials(drug), b.Company, b.Mode);
                if (!work.Required) continue;
                int gate = BrandCertification.Gate(drug.identifier);
                if (quality < gate)
                {
                    b.BelowGate += drug.unitCount;
                    b.Locked.Add(L.T("certifier_locked_qual", "{0}（需 {1}% 质量）", drug.name, gate));
                    continue;
                }
                b.Items.Add((drug, work));
                b.Count += drug.unitCount;
                if (work.Irradiate) b.IrradiatedUnits += drug.unitCount;
                b.Network |= work.Register;
            }
        }

        internal bool OwnedChip => chip.childItem?.identifier == CertificationSupplies.ChipId && GeneralHelper.IsItemEffectivelyOwned(chip.childItem);
        private long AvailableCharges => OwnedChip ? CertificationSupplies.Count(chip.childItem) : 0;
        internal bool Powered(int cost) => battery.childItem != null && GeneralHelper.IsItemEffectivelyOwned(battery.childItem) &&
            PowerHelper.CanDrawPowerSource(battery.childItem, cost);
        private static string StockKey(string company) => MedicineCatalog.StockKey(company);
        internal static long Stock(GameItem item, string company) =>
            company != null && item.state.dict.TryGetValue(StockKey(company), out var t) ? t.GetLong() : 0;
        private bool CanCredit(Dictionary<string, long> gains)
        {
            foreach (var pair in gains)
                if (Stock(machine, pair.Key) > long.MaxValue - pair.Value) return false;
            return true;
        }

        private void SetExtractionStock(Dictionary<string, long> before, Dictionary<string, long> gains = null)
        {
            foreach (var balance in before)
                machine.state.GetTag(StockKey(balance.Key)).Enable().SetLong(balance.Value + (gains == null ? 0 : gains[balance.Key]));
            machine.ValidateShapeState();
        }

        internal bool Commit(CertifierBatch b)
        {
            if (b.Issue != CertifierIssue.None) return false;
            if ((b.Extracting && !CanCredit(b.ExtractedUL)) || (b.Isotope && Stock(machine, b.Company) < b.IsotopeCost)) return false;
            var inventory = machine;
            var beforeExtraction = b.ExtractedUL?.Keys.ToDictionary(company => company, company => Stock(inventory, company));
            var registrationChip = b.Network ? chip.childItem : null;
            long oldCharges = CertificationSupplies.Count(registrationChip);
            if (b.Network && (!OwnedChip || oldCharges < b.NetworkRate)) return false;
            var undo = b.Items.Select(entry => BrandCertification.Checkpoint(entry.Drug)).ToList();
            long oldStock = b.Isotope ? Stock(machine, b.Company) : 0;
            bool paid = false;
            try
            {
                foreach (var (drug, work) in b.Items)
                {
                    if (b.Extracting) BrandCertification.TakeIsotope(drug, b.PreserveIsotope);
                    else BrandCertification.Stamp(drug, b.Company, work.Irradiate, work.Register);
                }
                if (b.Extracting) SetExtractionStock(beforeExtraction, b.ExtractedUL);
                if (b.Isotope) machine.ModifyTag(StockKey(b.Company), t => t.Enable().SetLong(oldStock - b.IsotopeCost));
                if (b.Network) CertificationSupplies.SetCount(registrationChip, oldCharges - b.NetworkRate);
                paid = PowerHelper.DrawPowerSource(battery.childItem, b.Power);
                return paid;
            }
            finally
            {
                if (!paid)
                {
                    foreach (var restore in undo) restore();
                    if (b.Network) CertificationSupplies.SetCount(registrationChip, oldCharges);
                    if (b.Extracting) SetExtractionStock(beforeExtraction);
                    if (b.Isotope) machine.ModifyTag(StockKey(b.Company), t => t.Enable().SetLong(oldStock));
                }
            }
        }

    }
}
