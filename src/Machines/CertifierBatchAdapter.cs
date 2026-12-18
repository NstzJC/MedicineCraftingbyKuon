using System;
using System.Collections.Generic;
using System.Linq;
using static MedicineCraftingbyKuon.CertifierTray;

namespace MedicineCraftingbyKuon
{
    internal sealed class CertifierBatch
    {
        internal readonly ModuleInfluence Influence = MachineModuleSettings.Current;
        internal readonly List<(GameItem Item, CertificateWork Work)> Items = new List<(GameItem, CertificateWork)>();
        internal readonly HashSet<(string Name, long Gate)> Locked = new HashSet<(string, long)>();
        internal long Count, BelowGate;
        internal int Power;
        internal CertificationMode Mode;
        internal bool Network;
        internal int NetworkRate;
        internal Dictionary<string, long> ExtractedUL;
        internal bool Extracting => ExtractedUL != null;
        internal bool PreserveIsotope;
        internal int MedicineYieldUL;
        internal long IrradiatedUnits;
        internal int UnitIsotopeUL;
        internal bool Isotope => IrradiatedUnits > 0;
        // A long count times an int rate fits exactly in decimal, including quotes too large for the reservoir.
        internal decimal IsotopeCost => (decimal)IrradiatedUnits * UnitIsotopeUL;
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
            new CertifierRatings(Settings.Current, performance, quality, efficiency, MachineModuleSettings.Current);

        internal CertifierBatch Preview(CertificationMode mode)
        {
            int quality = Stat(ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT);
            var company = CompanyPlates.Company(plate.childItem);
            int efficiency = Stat(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT);
            var ratings = Ratings(quality: quality, efficiency: efficiency);
            var b = new CertifierBatch { UnitIsotopeUL = ratings.IrradiationUL, NetworkRate = TraySections(TrayIngots(machine)),
                Power = ratings.BatchPower, Company = company, Mode = mode };
            if (mode == CertificationMode.Network && !CertificationRules.UsesOnlineRegistry(company)) b.Issue = CertifierIssue.OfflinePlate;
            else if (!Operational) b.Issue = CertifierIssue.Machine;
            else if (company == null || !GeneralHelper.IsItemEffectivelyOwned(plate.childItem)) b.Issue = CertifierIssue.Plate;
            if (b.Issue != CertifierIssue.None) return b;
            Plan(b, drugs.childItems.Where(GeneralHelper.IsItemEffectivelyOwned), quality);
            b.AvailableCharges = b.Network ? AvailableCharges : 0;
            b.Issue = CertifierBatchRules.Materials(b.Count, b.BelowGate, b.IsotopeCost,
                b.Isotope ? Stock(machine, b.Company) : 0, b.Network ? b.NetworkRate : 0, b.AvailableCharges);
            if (b.Issue == CertifierIssue.None && !Powered(b.Power)) b.Issue = CertifierIssue.Power;
            return b;
        }

        internal static bool CanPlace(GameItem machine, GameItem item) =>
            item != null && item != machine && GeneralHelper.IsItemOwned(machine, item) && !GeneralHelper.IsDisplayOnly(item) &&
            (BrandCertification.CanLoad(item) || TryGetDonor(item, out _, out _));

        private static bool TryGetDonor(GameItem item, out string company, out long requiredPerformance)
        {
            company = IsotopeDonors.Company(item);
            requiredPerformance = 0;
            if (company == null || !GeneralHelper.IsItemEffectivelyOwned(item) ||
                !Settings.Current.ExtractionPerformance.TryGetValue(company, out int gate)) return false;
            requiredPerformance = ModuleInfluence.Required(gate, MachineModuleSettings.Current.Performance);
            return true;
        }

        private static int YieldPerUnit(GameItem item, int medicineYieldUL) =>
            BrandCertification.CanLoad(item) ? medicineYieldUL : IsotopeDonors.BrandedItemUL;

        internal static bool CanHighlight(GameItem item, int performance, int medicineYieldUL) =>
            TryGetDonor(item, out _, out long gate) && performance >= gate && YieldPerUnit(item, medicineYieldUL) > 0;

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
                MedicineYieldUL = ratings.MedicineYieldUL(preserve)
            };
            if (!Operational)
            {
                b.Issue = CertifierIssue.Machine;
                return b;
            }
            int performance = Stat(ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT);
            bool zeroYield = false;
            foreach (var item in drugs.childItems)
            {
                if (!TryGetDonor(item, out var company, out long gate)) continue;
                if (performance < gate)
                {
                    b.BelowGate += item.unitCount;
                    b.Locked.Add((item.name, gate));
                    continue;
                }
                int perUnit = YieldPerUnit(item, b.MedicineYieldUL);
                if (perUnit == 0) { zeroYield = true; continue; }
                long amount = (long)item.unitCount * perUnit;
                b.ExtractedUL.TryGetValue(company, out long collected);
                if (amount > long.MaxValue - collected) { b.Issue = CertifierIssue.StockFull; return b; }
                b.ExtractedUL[company] = collected + amount;
                b.Count += item.unitCount;
                b.Items.Add((item, default));
            }
            if (b.Count == 0) b.Issue = zeroYield ? CertifierIssue.SmartYield :
                b.BelowGate > 0 ? CertifierIssue.Performance : CertifierIssue.NoDonors;
            else b.Power = ratings.BatchPower;
            if (b.Issue == CertifierIssue.None && !CanCredit(b.ExtractedUL)) b.Issue = CertifierIssue.StockFull;
            if (b.Issue == CertifierIssue.None && !Powered(b.Power)) b.Issue = CertifierIssue.Power;
            return b;
        }

        private static void Plan(CertifierBatch b, IEnumerable<GameItem> items, int quality)
        {
            foreach (var drug in items)
            {
                if (!BrandCertification.CanLoad(drug) || BrandCertification.IsWaived(drug)) continue;
                var work = new CertificateWork(MedicineItemAdapter.ReadCredentials(drug), b.Company, b.Mode);
                if (!work.Required) continue;
                long gate = ModuleInfluence.Required(BrandCertification.Gate(drug.identifier), MachineModuleSettings.Current.Quality);
                if (quality < gate)
                {
                    b.BelowGate += drug.unitCount;
                    b.Locked.Add((drug.name, gate));
                    continue;
                }
                b.Items.Add((drug, work));
                b.Count += drug.unitCount;
                if (work.Irradiate) b.IrradiatedUnits += drug.unitCount;
                b.Network |= work.Register;
            }
        }

        internal bool OwnedChip => chip.childItem?.identifier == MedicineCatalog.Chip && GeneralHelper.IsItemEffectivelyOwned(chip.childItem);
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

        private bool IsCurrent(CertifierBatch quoted)
        {
            var current = quoted.Extracting ? ExtractionPreview() : Preview(quoted.Mode);
            if (current.Issue != CertifierIssue.None || current.Power != quoted.Power ||
                current.Count != quoted.Count || !current.Items.SequenceEqual(quoted.Items)) return false;
            if (!quoted.Extracting)
                return current.Company == quoted.Company && current.NetworkRate == quoted.NetworkRate &&
                    current.IsotopeCost == quoted.IsotopeCost;
            return current.PreserveIsotope == quoted.PreserveIsotope &&
                current.ExtractedUL.Count == quoted.ExtractedUL.Count && quoted.ExtractedUL.All(pair =>
                    current.ExtractedUL.TryGetValue(pair.Key, out long amount) && amount == pair.Value);
        }

        private static void MarkExtracted(TagSystem state, List<Action> undo)
        {
            // Ordinary goods keep all host and third-party state. Only this saved key changes.
            var tags = state.dict;
            tags.TryGetValue(SaveKeys.Extracted, out var previous);
            undo.Add(() => {
                if (previous == null) tags.Remove(SaveKeys.Extracted);
                else tags[SaveKeys.Extracted] = previous;
            });
            tags[SaveKeys.Extracted] = (previous?.Clone() ?? new TagState(SaveKeys.Extracted)).Enable();
        }

        internal bool Commit(CertifierBatch b)
        {
            if (b.Issue != CertifierIssue.None || b.Influence != MachineModuleSettings.Current) return false;
            if (!IsCurrent(b)) return false;
            var inventory = machine;
            var beforeExtraction = b.ExtractedUL?.Keys.ToDictionary(company => company, company => Stock(inventory, company));
            var registrationChip = b.Network ? chip.childItem : null;
            long oldCharges = CertificationSupplies.Count(registrationChip);
            if (b.Network && (!OwnedChip || oldCharges < b.NetworkRate)) return false;
            var undo = b.Items.Where(entry => !b.Extracting || BrandCertification.CanLoad(entry.Item))
                .Select(entry => BrandCertification.Checkpoint(entry.Item)).ToList();
            long oldStock = b.Isotope ? Stock(machine, b.Company) : 0;
            bool paid = false;
            try
            {
                foreach (var (item, work) in b.Items)
                {
                    if (b.Extracting && !BrandCertification.CanLoad(item))
                    {
                        MarkExtracted(item.state, undo);
                        if (!ReferenceEquals(item.state.dict, item.modifiedState.dict)) MarkExtracted(item.modifiedState, undo);
                        continue;
                    }
                    if (b.Extracting) BrandCertification.TakeIsotope(item, b.PreserveIsotope);
                    else BrandCertification.Stamp(item, b.Company, work.Irradiate, work.Register);
                }
                if (b.Extracting) SetExtractionStock(beforeExtraction, b.ExtractedUL);
                if (b.Isotope) machine.ModifyTag(StockKey(b.Company), t => t.Enable().SetLong(oldStock - (long)b.IsotopeCost));
                if (b.Network) CertificationSupplies.SetCount(registrationChip, oldCharges - b.NetworkRate);
                paid = PowerHelper.DrawPowerSource(battery.childItem, b.Power);
                return paid;
            }
            finally
            {
                if (!paid)
                {
                    for (int i = undo.Count - 1; i >= 0; i--) undo[i]();
                    if (b.Network) CertificationSupplies.SetCount(registrationChip, oldCharges);
                    if (b.Extracting) SetExtractionStock(beforeExtraction);
                    if (b.Isotope) machine.ModifyTag(StockKey(b.Company), t => t.Enable().SetLong(oldStock));
                }
            }
        }

    }
}
