using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using TMPro;
using Palette = RenderHandler.ColorPalette;

namespace MedicineCraftingbyKuon
{
    internal static class CertificationSupplies
    {
        internal const string ChipId = MedicineCatalog.Chip;
        internal static string ChipName => L.T("chip_name", "网络入侵芯片");
        internal const int ChipCells = 2;
        internal const string Charges = SaveKeys.Charges;
        internal const string Progress = SaveKeys.ChipProgress;
        private const int ProgressPerCharge = 100;
        internal static long Count(GameItem chip) =>
            chip != null && chip.state.dict.TryGetValue(Charges, out var count) ? count.GetLong() : 0;
        internal static void SetCount(GameItem chip, long value)
        {
            chip.ModifyTag(Charges, t => t.Enable().SetLong(value));
        }

        internal static void AddChipTooltip(RichTextBuilder builder, GameItem chip)
        {
            int gain = CertificateMachine.ForecastChipNight(chip, out string note);
            int progress = chip.GetTagReadonly(Progress).GetInt();
            builder.Add(L.T("chip_tip_night_label", "预计每晚破解进度："), Palette.LightCyan)
                .AddLine(L.T("chip_tip_night_val", "+{0} 点{1}", gain, note), color: gain > 0 ? Palette.LightGreen : Palette.LightOrange);
            builder.Add(L.T("chip_tip_perf_label", "机器性能每 +1%："), Palette.LightCyan)
                .AddLine(L.T("chip_tip_perf_val", "每晚 +{0} 点（加成取整）", (CertificateMachine.BaseNightGain / 100m).ToString("0.##", L.NumberCulture)), color: Palette.LightTurquoise);
            builder.Add(L.T("chip_tip_prog_label", "当前破解进度："), Palette.LightCyan).Add($"{progress}/{ProgressPerCharge}  ", Palette.VeryLightGreen)
                .AddProgressBar((float)progress / ProgressPerCharge, 10, Palette.LightGreen, end: "\n");
            builder.Add(L.T("chip_tip_charges_label", "已积攒可入侵次数："), Palette.LightCyan)
                .AddLine(L.T("chip_tip_charges_val", "{0} 次", Count(chip)), color: Palette.LightYellow);
        }

        internal static void SetContraband(GameItem item, int level)
        {
            ContrabandHelper.InitContrabandItem(item, level);
            item.onLoaded += loaded => ContrabandHelper.InitContrabandItem(loaded, level);
        }

        internal static bool TryCharge(GameItem chip, GameItem cell, int cost, int gain)
        {
            if (chip?.identifier != ChipId || gain <= 0 || cell == null || !PowerHelper.CanDrawPowerSource(cell, cost)) return false;
            long progress = (long)chip.GetTagReadonly(Progress).GetInt() + gain;
            long earned = checked(Count(chip) + progress / ProgressPerCharge);
            if (!PowerHelper.DrawPowerSource(cell, cost)) return false;
            SetCount(chip, earned);
            chip.ModifyTag(Progress, t => t.Enable().SetInt((int)(progress % ProgressPerCharge)));
            return true;
        }

        internal static GameItem CreateChip()
        {
            var chip = ItemDirectory.CreateEmptyItem(ChipId);
            chip.SetShape(new GridShapeBuilder().SetDataFill(ChipCells, ChipCells));
            ChipAppearance(chip);
            chip.onLoaded += loaded => {
                ChipAppearance(loaded);
                if (!FitChip(loaded)) loaded.onOneSecondItemFunc += RetryChipSize;
            };
            chip.unitValue = Settings.Current.Prices.ChipPrice;
            chip.SetGameItemType(TypeHelper.TOOL);
            chip.mayStackItemFunc = (_, __) => false;
            SetContraband(chip, 3);
            ModHelper.SetSource(chip, Entry.Id, Entry.DisplayName);
            return chip;
        }

        private static void ChipAppearance(GameItem chip)
        {
            chip.name = ChipName;
            chip.customText = string.Empty;
            chip.getItemSpriteModifierForItemFunc = ChipReadout.Layers;
            chip.shortDescription = L.T("chip_desc", "暗网里的紧俏货，来源不明。它本能做成更加惊天动地的事，但是为了你的小命着想，还是低调一些为妙，比如说……装进药品认证机里搞搞药厂的服务器，往他们的数据库里填点正版药品序列号？");
            chip.useSpriteFromMod = true;
            chip.SetSprite(Entry.Id, "pe_network_chip");
        }

        private static bool FitChip(GameItem chip)
        {
            if (chip.shape.width == ChipCells && chip.shape.height == ChipCells) return true;
            var shape = new GridShapeBuilder().SetDataFill(ChipCells, ChipCells).SetTransform(chip.shape).Build();
            if (chip.parentInventory is GameGridInventory grid &&
                !grid.CheckInventorySlotStillValid(chip, shape, chip.modifiedState)) return false;
            chip.SetShape(shape);
            return true;
        }

        private static void RetryChipSize(GameItem chip, GameInventory _, SlotMarker __)
        {
            if (FitChip(chip)) chip.onOneSecondItemFunc -= RetryChipSize;
        }
    }

    internal sealed class CertificateMachine
    {
        internal const string ItemId = MedicineCatalog.Certifier;
        internal const string SpriteKey = "pe_labeler_2026_11_08";
        private const string SmartExtractionTag = SaveKeys.SmartExtraction;
        private const string TrayIngotsTag = SaveKeys.TrayIngots;
        private const int IngotsPerExpansion = 4, MaxIngots = 8;
        private const int TrayRows = 6, ColumnsPerSection = 4;
        private static int TrayIngots(GameItem item) =>
            Math.Min(MaxIngots, Math.Max(0, item.GetTagReadonly(TrayIngotsTag).GetInt()));
        private static int TraySections(int ingots) => 1 + ingots / IngotsPerExpansion;
        private static string ModeName(int mode) => mode switch
        {
            0 => L.T("cert_btn_0", "仅图案认证"),
            1 => L.T("cert_btn_1", "同位素认证"),
            2 => L.T("cert_btn_2", "联网登记认证"),
            _ => L.T("cert_btn_3", "完整认证")
        };
        private readonly GameSlotInventory battery = new GameSlotInventory();
        private readonly GameSlotInventory plate = new GameSlotInventory(3, 3);
        private readonly GameGridInventory drugs = new GameGridInventory(ColumnsPerSection, TrayRows);
        private readonly GameSlotInventory chip = new GameSlotInventory(CertificationSupplies.ChipCells, CertificationSupplies.ChipCells);
        private static readonly ConditionalWeakTable<GameSlotInventory, CertificateMachine> ChipHosts =
            new ConditionalWeakTable<GameSlotInventory, CertificateMachine>();
        private readonly GameGridInventory modules = new GameGridInventory(MachineHelper.DEFAULT_MODULE_BAY_CONFIG, MachineHelper.DEFAULT_MODULE_BAY_WIDTH);
        private readonly MachineryText status = new MachineryText("", 6, HorizontalAlignmentOptions.Left, false);
        private readonly MachineryButton[] certify = new MachineryButton[4];
        private readonly MachineryButton extract = new MachineryButton(L.T("cert_btn_extract", "提取认证同位素"));
        private readonly MachineryRadioButton smartExtraction;
        private readonly GameItem machine;
        private bool busy;
        private int Stat(string tag) => machine.GetTagReadonly(tag).GetInt();
        internal static int BaseNightGain => Settings.Current.Certifier.BaseNightGain;
        private static CertifierRatings Ratings(int performance = 0, int quality = 0, int efficiency = 0) =>
            new CertifierRatings(Settings.Current, performance, quality, efficiency);
        internal static int BatchPowerCost(int efficiency) => Ratings(efficiency: efficiency).BatchPower;

        internal static string ModuleEffect(string tag, int bonus)
        {
            switch (tag)
            {
                case ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT:
                    var performance = Ratings(performance: bonus);
                    int issuers = MedicineCatalog.Issuers.Count(performance.CanExtract);
                    return L.T("certifier_mod_perf", "每晚破解 {0} · 可提取 {1}/{2} 家", MachineReadout.Change(BaseNightGain, performance.NightGain), issuers, MedicineCatalog.Issuers.Count);
                case ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT:
                    var basis = Ratings();
                    var effective = Ratings(efficiency: bonus);
                    return L.T("certifier_mod_eff", "每批 {0} kJ · 每晚 {1} kJ · 辐照每件 {2} µL",
                        MachineReadout.Change(basis.BatchPower, effective.BatchPower),
                        MachineReadout.Change(basis.NightPower, effective.NightPower),
                        MachineReadout.Change(basis.IrradiationUL, effective.IrradiationUL));
                case ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT:
                    int drugs = MedicineCatalog.Certified.Count(Ratings(quality: bonus).CanCertify);
                    return L.T("certifier_mod_qual", "可认证 {0}/{1} 种药品", drugs, MedicineCatalog.Certified.Count);
                default: return null;
            }
        }
        private bool Operational => Entry.Enabled && GeneralHelper.IsItemEffectivelyOwned(machine) && !machine.IsTag("BROKEN_MACHINE_TAG");
        internal GameItem Machine => machine;
        internal int ExtractionPerformance => Operational ? Stat(ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT) : int.MinValue;

        internal static GameItem Create() => new CertificateMachine().machine;
        private CertificateMachine()
        {
            // The save format addresses inventories by index. Resize the original processing grid at 2.
            for (int i = 0; i < certify.Length; i++)
            {
                int mode = i;
                certify[i] = new MachineryButton(ModeName(i), () => Run(mode), 62);
            }
            smartExtraction = new MachineryRadioButton(L.T("certifier_smart_extract", "智能提取"), false, SetSmartExtraction)
                .SetDescription(L.T("certifier_smart_extract_tip", "开启后，被提取同位素的药品可以保留同位素认证状态，但获得的同位素数量根据机器效率会有所减少。"));
            var window = MachineHelper.CreateMachineryWindow(true, MachineHelper.PowerPanel(battery),
                MachineHelper.Panel(L.T("panel_modules", "通用模组"), modules, "module"),
                MachineHelper.Panel(L.T("panel_drugs", "药品"), drugs, "processing"),
                MachineHelper.Panel(L.T("panel_plate", "母版"), plate, "certificate"),
                MachineHelper.Panel(CertificationSupplies.ChipName, chip, "chip"),
                MachineHelper.Panel(L.T("panel_certify", "认证"), MachineryStack.Vertical(status,
                    MachineryStack.Horizontal(certify[0], certify[1]), MachineryStack.Horizontal(certify[2], certify[3]),
                    smartExtraction, extract).SetMainAlign(MachineryStack.Align.Start), "control").SetMinWidth(134));
            window.SetTitle(L.T("certifier_name", "药品认证机"));
            machine = ItemDirectory.CreateEmptyItem(ItemId).SetContentWindow(window).SetSpriteAndShape("Items/items_tool2", "printer_off");
            ChipHosts.Add(chip, this);
            machine.name = L.T("certifier_name", "药品认证机");
            machine.unitValue = Settings.Current.Prices.CertificateMachinePrice;
            machine.EnableTag("CONTAINER_TAG");
            machine.EnableTag(MachineHelper.STANDARD_MACHINE_TAG);
            machine.mayStackItemFunc = (_, __) => false;
            MachineryHelper.InitMachinery(machine, 10);
            MachineHelper.SetupBatterySlot(battery, machine);
            MachineHelper.SetupModuleBay(modules, machine, Refresh);
            plate.mayInventoryAddItemFunc = (i, _) => i.unitCount == 1 && GeneralHelper.IsItemOwned(machine, i) &&
                CompanyPlates.Company(i) != null;
            chip.mayInventoryAddItemFunc = (i, _) => GeneralHelper.IsItemOwned(machine, i) && i.identifier == CertificationSupplies.ChipId;
            drugs.mayInventoryAddItemFunc = (i, _) => GeneralHelper.IsItemOwned(machine, i) && BrandCertification.CanLoad(i);
            drugs.maxSlotAmountItemFunc = (_, __, ___) => int.MaxValue;
            machine.onItemTargetThisFunc += InstallIngot;
            extract.SetCallback(() => Run(null));
            foreach (GameInventory inventory in new GameInventory[] { drugs, plate, chip, battery })
            {
                inventory.onSlotAddItemEndFunc += (_, __, ___) => Refresh();
                inventory.onSlotRemoveItemEndFunc += (_, __, ___) => Refresh();
            }
            machine.onLoaded += ResizeTray;
            machine.onLoaded += _ => {
                ModuleEffectHelper.ComputeAllModuleTempStat(modules.childItems);
                ModuleHelper.ComputeModuleEffect(modules.childItems, machine);
                ModuleHelper.ApplyBasicModuleEffect(modules, null, machine);
                Appearance(machine);
                Refresh();
            };
            machine.onCycleEndSlotItemFunc += (_, __, ___) => Night();
            window.openCallback += Refresh;
            IsotopeHighlights.Register(window, this);
            machine.onOneSecondItemFunc += (_, __, ___) => Refresh();
            ModHelper.SetSource(machine, Entry.Id, Entry.DisplayName);
            Appearance(machine);
            CertificationSupplies.SetContraband(machine, 2);
            MachineMotion.Track(machine);
            Refresh();
        }

        internal static bool CanInstallIngot(GameItem source, GameItem target) =>
            target?.identifier == ItemId && source?.identifier == "metal_ingot" && Entry.Enabled &&
            source.unitCount > 0 && !(source is GameItemElement view && view.IsDestroyed()) &&
            !GeneralHelper.IsDisplayOnly(source) && !GeneralHelper.IsDisplayOnly(target) &&
            GeneralHelper.IsItemEffectivelyOwned(source) && GeneralHelper.IsItemEffectivelyOwned(target) &&
            !target.IsTag("BROKEN_MACHINE_TAG") && TrayIngots(target) < MaxIngots;

        private void InstallIngot(GameItem source, GameItem target)
        {
            if (busy || target != machine || !CanInstallIngot(source, target)) return;
            busy = true;
            try
            {
                int total = TrayIngots(machine) + 1;
                if (source.unitCount > 1) source.SetUnitCount(source.unitCount - 1);
                else source.Destroy();
                machine.ModifyTag(TrayIngotsTag, t => t.Enable().SetInt(total));
                int progress = total % IngotsPerExpansion;
                if (progress == 0) ResizeTray(machine);
                EmporiumAudioPlayer.Instance?.ratchet?.Play();
                int sections = TraySections(total);
                StoreUIManager.Instance?.Notify(progress == 0
                    ? L.T("certifier_tray_expanded", "药品区已扩至 {0} 行 × {1} 列。每批联网登记消耗 {2} 次。", TrayRows, sections * ColumnsPerSection, sections)
                    : L.T("certifier_tray_progress", "药品区扩容 · 已投入金属锭 {0}/{1}", progress, IngotsPerExpansion), "sec");
            }
            finally
            {
                busy = false;
                Refresh();
            }
        }

        private void ResizeTray(GameItem item)
        {
            int columns = ColumnsPerSection * TraySections(TrayIngots(item));
            if (drugs.inventoryShape.width == columns) return;
            drugs.SetShape(columns, TrayRows);
            var window = item.contentWindow;
            window.Validate();
            if (window.IsVisible()) window.FixBounds();
        }

        internal static void AddTrayTooltip(RichTextBuilder builder, GameItem item)
        {
            int ingots = TrayIngots(item);
            int sections = TraySections(ingots);
            builder.AddLine(L.T("certifier_tray_size", "药品区 {0} 行 × {1} 列 · 联网登记每批 {2} 次", TrayRows, sections * ColumnsPerSection, sections), color: Palette.LightCyan);
            builder.AddLine(ingots == MaxIngots ? L.T("certifier_tray_max", "药品区已扩至上限。") :
                L.T("certifier_tray_next", "将金属锭拖到机身扩容（{0}/{1}）。\n下一级增加 {2} 列，联网登记每批消耗 {3} 次。",
                    ingots % IngotsPerExpansion, IngotsPerExpansion, ColumnsPerSection, sections + 1), color: Palette.LightYellow);
        }

        private void SetSmartExtraction(bool enabled)
        {
            if (enabled) machine.EnableTag(SmartExtractionTag);
            else machine.DisableTag(SmartExtractionTag);
            Refresh();
        }

        private static void Appearance(GameItem item)
        {
            item.name = L.T("certifier_name", "药品认证机");
            item.shortDescription = L.T("certifier_desc", "原厂药可提取认证同位素，按厂商存入本机。装入母版即可办理该厂牌的认证。联网登记次数由芯片夜间积蓄。");
            item.useSpriteFromMod = true;
            item.SetSprite(Entry.Id, SpriteKey);
        }
        internal static void RefreshAppearance()
        {
            if (Entry.Enabled && EmporiumEntry.Instance != null)
                foreach (var i in EmporiumEntry.Instance.GetAllItems()) if (i.identifier == ItemId) Appearance(i);
        }

        private sealed class Batch
        {
            internal readonly List<GameItem> Items = new List<GameItem>();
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
            internal string Company, Reason;
        }

        private Batch Preview(int mode)
        {
            int quality = Stat(ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT);
            var company = CompanyPlates.Company(plate.childItem);
            int efficiency = Stat(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT);
            var ratings = Ratings(quality: quality, efficiency: efficiency);
            var b = new Batch { UnitIsotopeUL = ratings.IrradiationUL, NetworkRate = TraySections(TrayIngots(machine)),
                Power = ratings.BatchPower, Company = company, Mode = mode };
            if (!Operational) b.Reason = L.T("certifier_err_machine", "需要自有、完好的机器");
            else if (company == null || !GeneralHelper.IsItemEffectivelyOwned(plate.childItem)) b.Reason = L.T("certifier_err_plate", "请装入自己的企业母版");
            if (b.Reason != null) return b;
            Plan(b, drugs.childItems.Where(GeneralHelper.IsItemEffectivelyOwned), quality);
            if (b.Count == 0) b.Reason = b.BelowGate > 0 ? L.T("certifier_err_quality", "请提高机器质量后再认证") : L.T("certifier_err_no_drugs", "没有需要办理的合格药品");
            else if (b.Isotope && Stock(machine, b.Company) < b.IsotopeCost)
                b.Reason = L.T("certifier_err_iso_short", "本厂同位素不足 {0} µL", b.IsotopeCost);
            else if (b.Network && AvailableCharges < b.NetworkRate)
                b.Reason = L.T("certifier_err_chip", "本批需要 {0} 次联网登记，芯片可用 {1} 次。", b.NetworkRate, AvailableCharges);
            else if (!Powered(b.Power)) b.Reason = L.T("certifier_err_power", "电量不足");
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

        private Batch ExtractionPreview()
        {
            int efficiency = Stat(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT);
            bool preserve = machine.state.IsTag(SmartExtractionTag);
            var ratings = Ratings(efficiency: efficiency);
            var b = new Batch {
                ExtractedUL = new Dictionary<string, long>(),
                PreserveIsotope = preserve,
                ExtractionPerUnitUL = preserve ? ratings.SmartExtractionUL : ratings.ExtractionUL
            };
            if (!Operational)
            {
                b.Reason = L.T("certifier_err_machine", "需要自有、完好的机器");
                return b;
            }
            if (b.ExtractionPerUnitUL == 0)
            {
                b.Reason = L.T("certifier_err_smart_zero", "智能提取每件可获得 0 µL。请将机器效率提高到 +{0}%，或关闭智能提取。", Settings.Current.Certifier.EfficiencyStep);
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
                b.Items.Add(drug);
            }
            if (b.Count == 0) b.Reason = b.BelowGate > 0 ? L.T("certifier_err_perf", "请提高机器性能后再提取") : L.T("certifier_err_no_donors", "没有可提取的原厂药");
            else b.Power = ratings.BatchPower;
            if (b.Reason == null && !CanCredit(b.ExtractedUL)) b.Reason = L.T("certifier_err_stock_full", "机内库存已满");
            if (b.Reason == null && !Powered(b.Power)) b.Reason = L.T("certifier_err_power", "电量不足");
            return b;
        }

        private static void Plan(Batch b, IEnumerable<GameItem> items, int quality)
        {
            foreach (var drug in items)
            {
                if (!BrandCertification.CanLoad(drug)) continue;
                var work = new CertificateWork(TradeAdapter.Item(drug), b.Company, b.Mode);
                if (!work.Print && !work.Irradiate && !work.Register) continue;
                int gate = BrandCertification.Gate(drug.identifier);
                if (quality < gate)
                {
                    b.BelowGate += drug.unitCount;
                    b.Locked.Add(L.T("certifier_locked_qual", "{0}（需 {1}% 质量）", drug.name, gate));
                    continue;
                }
                b.Items.Add(drug);
                b.Count += drug.unitCount;
                if (work.Irradiate) b.IrradiatedUnits += drug.unitCount;
                b.Network |= work.Register;
            }
        }

        private bool OwnedChip => chip.childItem?.identifier == CertificationSupplies.ChipId && GeneralHelper.IsItemEffectivelyOwned(chip.childItem);
        private long AvailableCharges => OwnedChip ? CertificationSupplies.Count(chip.childItem) : 0;
        private bool Powered(int cost) => battery.childItem != null && GeneralHelper.IsItemEffectivelyOwned(battery.childItem) &&
            PowerHelper.CanDrawPowerSource(battery.childItem, cost);
        private static string StockKey(string company) => MedicineCatalog.StockKey(company);
        internal static long Stock(GameItem item, string company) =>
            company != null && item.state.dict.TryGetValue(StockKey(company), out var t) ? t.GetLong() : 0;
        private bool CanCredit(Dictionary<string, long> gains) =>
            gains.All(pair => Stock(machine, pair.Key) <= long.MaxValue - pair.Value);

        private void SetExtractionStock(Dictionary<string, long> before, Dictionary<string, long> gains = null)
        {
            foreach (var balance in before)
                machine.state.GetTag(StockKey(balance.Key)).Enable().SetLong(balance.Value + (gains == null ? 0 : gains[balance.Key]));
            machine.ValidateShapeState();
        }

        private static string ExtractionAmounts(Batch batch) => string.Join(L.T("list_sep", "、"),
            batch.ExtractedUL.Select(pair => CompanyPlates.CompanyName(pair.Key) + " " + L.T("volume_ul", "{0} µL", pair.Value)));
        private void Refresh()
        {
            if (busy || machine?.contentWindow?.IsVisible() != true) return;
            var company = CompanyPlates.Company(plate.childItem);
            string issuer = CompanyPlates.CompanyName(company, plate.childItem);
            var shown = PlateReadout(company, issuer) + "\n" + CapabilityText(
                Stat(ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT), Stat(ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT));
            if (status.GetText() != shown) status.SetText(shown);
            for (int i = 0; i < certify.Length; i++)
            {
                var b = Preview(i);
                UpdateButton(certify[i], CertificationTip(i, company == null ? L.T("certifier_issuer_placeholder", "母版所属公司") : issuer, b), b);
            }
            var e = ExtractionPreview();
            smartExtraction.SetOn(e.PreserveIsotope, notify: false);
            string extraction = L.T("certifier_extract_tip", "无需母版，可混放不同厂牌的原厂药。\n每件提取 {0} µL，按药品厂牌分别入库。", e.ExtractionPerUnitUL);
            if (e.Count > 0) extraction += L.T("certifier_extract_preview", "\n本批预计入库：{0}。", ExtractionAmounts(e));
            UpdateButton(extract, extraction, e);
        }

        private string PlateReadout(string company, string issuer)
        {
            string label = L.T("certifier_plate_readout", "已放入的母版：{0}", MachineReadout.Value(issuer));
            return company == null ? label : label + L.T("certifier_plate_stock", "　可用同位素 {0}",
                MachineReadout.Value(L.T("volume_ul", "{0} µL", Stock(machine, company))));
        }

        private static string CertificationTip(int mode, string issuer, Batch b)
        {
            string drugs = b.Count > 0
                ? L.T("certifier_drugs_count", "本批放入的 {0} 件待认证药品", b.Count)
                : L.T("certifier_drugs_generic", "本批放入的待认证药品");
            string print = L.T("certifier_tip_print", "为{0}印上{1}的厂标。", drugs, issuer);
            if (mode == 0) return print;

            // An empty tray describes the action. A populated tray quotes only the missing credentials.
            bool isotope = b.Count == 0 ? (mode & 1) != 0 : b.Isotope;
            bool network = b.Count == 0 ? (mode & 2) != 0 : b.Network;
            if (!isotope && !network) return L.T("certifier_tip_reprint_only", "{0}\n所选认证记录已具备，本批只需补印厂标。", print);

            string irradiation = b.IrradiatedUnits > 0
                ? L.T("certifier_tip_iso_batch", "为本批 {0} 件药品进行同位素辐照认证，\n每件 {1} 微升，共消耗{2}同位素 {3} 微升。", b.IrradiatedUnits, b.UnitIsotopeUL, issuer, b.IsotopeCost)
                : L.T("certifier_tip_iso_generic", "为待认证药品进行同位素辐照认证，\n每件消耗{0}同位素 {1} 微升。", issuer, b.UnitIsotopeUL);
            string registration = L.T("certifier_tip_net_head", "消耗网络入侵芯片积蓄的算力（{1} 次登记），\n入侵{0}数据库，", issuer, b.NetworkRate);
            if (isotope && network)
                return irradiation + "\n" +
                    registration + L.T("certifier_tip_net_both", "\n为本批待登记药品写入{0}的联网认证。", issuer);
            if (isotope) return irradiation;
            return registration + L.T("certifier_tip_net_only", "\n为{0}写入{1}的联网认证。", drugs, issuer);
        }

        private static string DrugName(MedicineIdentity item) => item.Drug switch {
            Drug.Phagimycin => L.T("drug_phagimycin_short", "噬菌霉素片"),
            Drug.Oxymo => L.T("drug_oxymo_short", "奥克西莫"),
            Drug.Immunivax => L.T("drug_immunivax_short", "免疫宁"),
            _ => L.T("drug_synaprest_short", "塞纳普斯")
        };

        internal static string CapabilityText(int quality, int performance)
        {
            int maxLine = L.IsChinese ? 25 : 36;
            var ratings = Ratings(performance, quality);
            var available = MedicineCatalog.Certified.Where(ratings.CanCertify);
            var text = L.T("certifier_cap_drugs", "可认证的药品：{0}",
                MachineReadout.Value(MachineReadout.Names(available.Select(DrugName), L.IsChinese ? 7 : 13, maxLine)));
            var next = ratings.NextMedicine;
            if (next.Id != null)
                text += MachineReadout.Next((long)ratings.QualityGate(next) - quality, L.T("certifier_cap_verb", "认证"), new[] { DrugName(next) }, maxLine);
            var extraction = ratings.NextIssuer;
            if (extraction.Id != null)
                text += "\n" + MachineReadout.Accent(L.T("certifier_cap_extract", "还差 {0}% 性能即可提取{1}的认证用标志性同位素。",
                    (long)ratings.ExtractionGate(extraction) - performance, CompanyPlates.CompanyName(extraction.Id)));
            return text;
        }

        private static void UpdateButton(MachineryButton button, string tip, Batch batch)
        {
            if (batch.Count > 0 && batch.Power > 0) tip += L.T("certifier_btn_power", "\n本批耗电 {0} kJ。", batch.Power);
            if (batch.Locked.Count > 0)
            {
                string lockedList = string.Join(L.T("list_sep", "、"), batch.Locked);
                tip += batch.Extracting
                    ? L.T("certifier_btn_locked_perf", "\n性能不足 {0} 件：{1}", batch.BelowGate, lockedList)
                    : L.T("certifier_btn_locked_qual", "\n质量不足 {0} 件：{1}", batch.BelowGate, lockedList);
            }
            if (batch.Reason != null) tip += "\n" + batch.Reason;
            if (button.description != tip) button.SetDescription(tip);
            if (batch.Reason == null) button.Enable(); else button.Disable();
        }

        private void Run(int? mode)
        {
            if (busy) return;
            var b = mode.HasValue ? Preview(mode.Value) : ExtractionPreview();
            if (b.Reason != null) return;
            busy = true;
            try
            {
                if (!Commit(b)) return;
                MachineHelper.OnMachineActioned(machine, modules);
                MachineMotion.Play(machine);
                ModHelper.PlaySound2(Entry.Id, b.Extracting ? "isotope_extract" : "certifier");
                StoreUIManager.Instance?.Notify(b.Extracting
                    ? L.T("certifier_notify_extract", "同位素已入库：{0}。", ExtractionAmounts(b))
                    : L.T("certifier_notify_cert", "已办理{0}，共 {1} 件。", ModeName(mode.Value), b.Count), "sec");
            }
            finally
            {
                busy = false;
                foreach (var drug in b.Items)
                    if (drug is GameItemElement view) IsotopeHighlights.RefreshItem(view);
                Refresh();
            }
        }
        private bool Commit(Batch b)
        {
            if (b.Reason != null) return false;
            if ((b.Extracting && !CanCredit(b.ExtractedUL)) || (b.Isotope && Stock(machine, b.Company) < b.IsotopeCost)) return false;
            var beforeExtraction = b.ExtractedUL?.Keys.ToDictionary(company => company, company => Stock(machine, company));
            var registrationChip = b.Network ? chip.childItem : null;
            long oldCharges = CertificationSupplies.Count(registrationChip);
            if (b.Network && (!OwnedChip || oldCharges < b.NetworkRate)) return false;
            var undo = b.Items.Select(BrandCertification.Checkpoint).ToList();
            long oldStock = b.Isotope ? Stock(machine, b.Company) : 0;
            bool paid = false;
            try
            {
                foreach (var drug in b.Items)
                {
                    if (b.Extracting) BrandCertification.TakeIsotope(drug, b.PreserveIsotope);
                    else
                    {
                        var work = new CertificateWork(TradeAdapter.Item(drug), b.Company, b.Mode);
                        BrandCertification.Stamp(drug, b.Company, work.Irradiate, work.Register);
                    }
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

        internal static int ForecastChipNight(GameItem item, out string note)
        {
            if (!(item.parentInventory is GameSlotInventory slot) || slot.childItem != item || !ChipHosts.TryGetValue(slot, out var host))
            {
                note = L.T("chip_note_uninstalled", "（未装机，基础 {0} 点）", BaseNightGain);
                return 0;
            }
            return host.ReadyNightGain(host.NightRatings(), out note);
        }

        private CertifierRatings NightRatings() => Ratings(Stat(ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT),
            efficiency: Stat(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT));

        private int ReadyNightGain(CertifierRatings ratings, out string note)
        {
            if (!Operational || !OwnedChip) { note = L.T("chip_note_not_ready", "（机器未就绪）"); return 0; }
            if (!Powered(ratings.NightPower)) { note = L.T("chip_note_no_power", "（供电不足）"); return 0; }
            note = "";
            return ratings.NightGain;
        }

        private void Night()
        {
            var ratings = NightRatings();
            int gain = ReadyNightGain(ratings, out _);
            if (!CertificationSupplies.TryCharge(chip.childItem, battery.childItem, ratings.NightPower, gain)) return;
            MachineHelper.OnMachineActioned(machine, modules);
            Refresh();
        }
    }

    // The ingot calls this for both hover and drop eligibility. The certifier handles the actual drop.
    internal static class CertifierIngotTarget
    {
        private static void Postfix(GameItem source, GameItem target, ref bool __result)
        {
            if (!__result) __result = CertificateMachine.CanInstallIngot(source, target);
        }
    }
}
