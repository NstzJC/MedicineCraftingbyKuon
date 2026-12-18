using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using TMPro;
using static MedicineCraftingbyKuon.CertifierBatchAdapter;
using static MedicineCraftingbyKuon.CertifierTray;
using Palette = RenderHandler.ColorPalette;

namespace MedicineCraftingbyKuon
{
    internal sealed class CertificateMachine
    {
        internal const int GridWidth = 3, GridHeight = 3;
        internal const string SpriteKey = "pe_pharma_certifier";
        private static string ModeName(CertificationMode mode) => mode switch
        {
            CertificationMode.Print => L.T("cert_btn_0", "仅图案认证"),
            CertificationMode.Isotope => L.T("cert_btn_1", "同位素认证"),
            CertificationMode.Network => L.T("cert_btn_2", "联网登记认证"),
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
        private static string ExtractText => L.T("cert_btn_extract", "提取认证同位素");
        private static string SmartText => L.T("certifier_smart_extract", "智能提取");
        private static string SmartTip => L.T("certifier_smart_extract_tip", "保留原厂药的同位素，所得药品提取量取决于效率。其他厂牌物品的提取量不受影响。");
        private static string MachineName => L.T("certifier_name", "药品认证机");
        private readonly MachineryButton extract = new MachineryButton(ExtractText);
        private readonly MachineryRadioButton smartExtraction;
        private readonly GameItem machine;
        private bool busy;
        private CertifierBatchAdapter Operations => new CertifierBatchAdapter(machine, plate, drugs, chip, battery);
        internal static int BaseNightGain => Settings.Current.Certifier.BaseNightGain;
        internal static decimal NightGainPerPerformance => Settings.Current.Certifier.NightGainPerPerformance * MachineModuleSettings.Current.Performance;
        internal static int BatchPowerCost(int efficiency) => Ratings(efficiency: efficiency).BatchPower;

        internal static string ModuleEffect(string tag, int bonus)
        {
            switch (tag)
            {
                case ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT:
                    var performance = Ratings(performance: bonus);
                    return L.T("certifier_mod_perf", "每晚破解进度积攒 {0} 点", MachineReadout.Signed(performance.NightGain - BaseNightGain));
                case ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT:
                    var basis = Ratings();
                    var effective = Ratings(efficiency: bonus);
                    return L.T("certifier_mod_eff", "每批认证耗电 {0} kJ，每晚破解耗电 {1}%，辐照每件消耗同位素 {2}%",
                        effective.BatchPower, MachineReadout.PercentChange(basis.NightPower, effective.NightPower),
                        MachineReadout.PercentChange(basis.IrradiationUL, effective.IrradiationUL));
                case ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT:
                    int drugs = MedicineCatalog.CertifiableMedicines.Count(Ratings(quality: bonus).CanCertify);
                    return L.T("certifier_mod_qual", "可认证 {0}/{1} 种药品", drugs, MedicineCatalog.CertifiableMedicines.Count);
                default: return null;
            }
        }
        internal GameItem Machine => machine;
        internal int ExtractionPerformance => Operations.Operational ? Operations.Stat(ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT) : int.MinValue;
        internal int MedicineYieldUL => Ratings(efficiency: Operations.Stat(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT))
            .MedicineYieldUL(machine.state.IsTag(SaveKeys.SmartExtraction));

        internal static GameItem Create() => new CertificateMachine().machine;
        private CertificateMachine()
        {
            // The save format addresses inventories by index. Resize the original processing grid at 2.
            for (int i = 0; i < certify.Length; i++)
            {
                var mode = (CertificationMode)i;
                certify[i] = new MachineryButton(ModeName(mode), () => Run(mode), 62);
            }
            smartExtraction = new MachineryRadioButton(SmartText, false, SetSmartExtraction).SetDescription(SmartTip);
            var language = new MachineWindowLanguage();
            var controls = MachineryStack.Vertical(status, MachineryStack.Horizontal(certify[0], certify[1]),
                MachineryStack.Horizontal(certify[2], certify[3]), smartExtraction, extract).SetMainAlign(MachineryStack.Align.Start);
            var window = CreateWindow(language, controls);
            window.SetTitle(MachineName);
            machine = ItemDirectory.CreateEmptyItem(MedicineCatalog.Certifier).SetContentWindow(window).SetSpriteAndShape("Items/items_tool2", "printer_off");
            ChipHosts.Add(chip, this);
            machine.name = MachineName;
            machine.unitValue = Settings.Current.Prices.CertificateMachinePrice;
            machine.EnableTag("CONTAINER_TAG");
            machine.EnableTag(MachineHelper.STANDARD_MACHINE_TAG);
            machine.mayStackItemFunc = (_, __) => false;
            MachineryHelper.InitMachinery(machine, 10);
            MachineHelper.SetupBatterySlot(battery, machine);
            MachineHelper.SetupModuleBay(modules, machine, Refresh);
            plate.mayInventoryAddItemFunc = (i, _) => i.unitCount == 1 && GeneralHelper.IsItemOwned(machine, i) &&
                CompanyPlates.Company(i) != null;
            chip.mayInventoryAddItemFunc = (i, _) => GeneralHelper.IsItemOwned(machine, i) && i.identifier == MedicineCatalog.Chip;
            drugs.mayInventoryAddItemFunc = (i, _) => CanPlace(machine, i);
            drugs.maxSlotAmountItemFunc = (_, __, ___) => int.MaxValue;
            machine.onItemTargetThisFunc += InstallIngot;
            extract.SetCallback(() => Run(null));
            foreach (GameInventory inventory in new GameInventory[] { drugs, plate, chip, battery })
            {
                inventory.onSlotAddItemEndFunc += (_, __, ___) => Refresh();
                inventory.onSlotRemoveItemEndFunc += (_, __, ___) => Refresh();
            }
            machine.onLoaded += ResizeTray;
            machine.onCycleEndSlotItemFunc += (_, __, ___) => Night();
            language.Attach(machine, RefreshWindowControls);
            IsotopeHighlights.Register(window, this);
            machine.onOneSecondItemFunc += (_, __, ___) => Refresh();
            ModHelper.SetSource(machine, Entry.Id, Entry.DisplayName);
            if (!SaveManager.IsDecoding) Appearance(machine);
            CertificationSupplies.SetContraband(machine, 2);
            if (!SaveManager.IsDecoding) MachineMotion.Track(machine);
            Refresh();
        }

        private PixelWindow CreateWindow(MachineWindowLanguage language, PixelElement controls) =>
            MachineHelper.CreateMachineryWindow(true, MachineHelper.PowerPanel(battery),
                language.Panel(() => L.T("panel_modules", "通用模组"), modules, "module"),
                language.Panel(() => L.T("panel_drugs", "药品与供体"), drugs, "processing"),
                language.Panel(() => L.T("panel_plate", "母版"), plate, "certificate"),
                language.Panel(() => CertificationSupplies.ChipName, chip, "chip"),
                language.Panel(() => L.T("panel_certify", "认证"), controls, "control").SetMinWidth(134));

        private void RefreshWindowControls()
        {
            machine.contentWindow.SetTitle(MachineName);
            for (int i = 0; i < certify.Length; i++) certify[i].SetText(ModeName((CertificationMode)i));
            extract.SetText(ExtractText);
            smartExtraction.SetText(SmartText).SetDescription(SmartTip);
            Refresh();
        }

        internal static bool CanInstallIngot(GameItem source, GameItem target) =>
            target?.identifier == MedicineCatalog.Certifier && source?.identifier == "metal_ingot" && Entry.Enabled &&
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
                machine.ModifyTag(SaveKeys.TrayIngots, t => t.Enable().SetInt(total));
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
            if (enabled) machine.EnableTag(SaveKeys.SmartExtraction);
            else machine.DisableTag(SaveKeys.SmartExtraction);
            Refresh();
        }

        internal static void Appearance(GameItem item)
        {
            item.name = MachineName;
            item.shortDescription = L.T("certifier_desc", "从原厂专利药和厂牌物品提取同位素，按厂牌入库。装入母版可认证药品，装入芯片可在夜间积攒登记次数。");
            item.useSpriteFromMod = true;
            item.SetSprite(Entry.Id, SpriteKey);
        }
        private static string ExtractionAmounts(CertifierBatch batch) => string.Join(L.T("list_sep", "、"),
            batch.ExtractedUL.Select(pair => CompanyPlates.CompanyName(pair.Key) + " " + L.T("volume_ul", "{0} µL", pair.Value)));
        private void Refresh()
        {
            if (SaveManager.IsDecoding) return;
            MachineMotion.MachineChanged(machine);
            if (busy || machine?.contentWindow?.IsVisible() != true) return;
            var company = CompanyPlates.Company(plate.childItem);
            string issuer = CompanyPlates.CompanyName(company, plate.childItem);
            var shown = PlateReadout(company, issuer) + "\n" + CapabilityText(
                Operations.Stat(ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT), Operations.Stat(ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT));
            if (status.GetText() != shown) status.SetText(shown);
            for (int i = 0; i < certify.Length; i++)
            {
                var mode = (CertificationMode)i;
                var b = Operations.Preview(mode);
                UpdateButton(certify[i], CertificationTip(mode, company == null ? L.T("certifier_issuer_placeholder", "母版所属公司") : issuer, b), b);
            }
            var e = Operations.ExtractionPreview();
            smartExtraction.SetOn(e.PreserveIsotope, notify: false);
            UpdateButton(extract, ExtractionTip(e), e);
        }

        private static string ExtractionTip(CertifierBatch batch) => batch.Count > 0
            ? L.T("certifier_extract_preview", "本批预计入库：{0}。", ExtractionAmounts(batch))
            : null;

        private string PlateReadout(string company, string issuer)
        {
            string label = L.T("certifier_plate_readout", "已放入的母版：{0}", MachineReadout.Value(issuer));
            return company == null ? label : label + L.T("certifier_plate_stock", "　可用同位素 {0}",
                MachineReadout.Value(L.T("volume_ul", "{0} µL", Stock(machine, company))));
        }

        private static string CertificationTip(CertificationMode mode, string issuer, CertifierBatch b)
        {
            if (b.Issue == CertifierIssue.OfflinePlate) return null;
            string drugs = b.Count > 0
                ? L.T("certifier_drugs_count", "本批放入的 {0} 件待认证药品", b.Count)
                : L.T("certifier_drugs_generic", "本批放入的待认证药品");
            string print = L.T("certifier_tip_print", "为{0}印上{1}的厂标。", drugs, issuer);
            if (mode == CertificationMode.Print) return print;

            // An empty tray describes the action. A populated tray quotes only the missing credentials.
            bool isotope = b.Count == 0 ? (mode & CertificationMode.Isotope) != 0 : b.Isotope;
            bool network = b.Count == 0 ? (mode & CertificationMode.Network) != 0 && CertificationRules.UsesOnlineRegistry(b.Company) : b.Network;
            if (!isotope && !network) return L.T("certifier_tip_reprint_only", "{0}\n本批只需补印厂标。", print);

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

        internal static string DrugName(MedicineIdentity item) => item.Drug switch {
            Drug.Phagimycin => L.T("drug_phagimycin_short", "噬菌霉素片"),
            Drug.Oxymo => L.T("drug_oxymo_short", "奥克西莫"),
            Drug.Immunivax => L.T("drug_immunivax_short", "免疫宁"),
            Drug.BlueBlood => L.T("drug_blueblood_short", "蓝血"),
            Drug.Naloxgone => L.T("drug_naloxgone_short", "纳洛通"),
            _ => L.T("drug_synaprest_short", "塞纳普斯")
        };

        internal static string CapabilityText(int quality, int performance)
        {
            bool cjk = L.UsesCjkLayout;
            int maxLine = cjk ? 25 : 36;
            var ratings = Ratings(performance, quality);
            var available = MedicineCatalog.CertifiableMedicines.Where(ratings.CanCertify);
            var text = L.T("certifier_cap_drugs", "可认证的药品：{0}",
                MachineReadout.Value(MachineReadout.Names(available.Select(DrugName), cjk ? 7 : 13, maxLine)));
            var next = ratings.NextMedicine;
            if (next.Id != null)
                text += MachineReadout.Next((long)ratings.QualityGate(next) - quality, L.T("certifier_cap_verb", "认证"), new[] { DrugName(next) }, maxLine);
            var extraction = ratings.NextIssuer;
            if (extraction.Id != null)
                text += "\n" + MachineReadout.Accent(L.T("certifier_cap_extract", "还差 {0}% 性能即可提取{1}的认证用标志性同位素。",
                    (long)ratings.ExtractionGate(extraction) - performance, CompanyPlates.CompanyName(extraction.Id)));
            return text;
        }

        internal static string Reason(CertifierBatch batch) => batch.Issue switch
        {
            CertifierIssue.Machine => L.T("certifier_err_machine", "需要自有、完好的机器"),
            CertifierIssue.Plate => L.T("certifier_err_plate", "请装入自己的企业母版"),
            CertifierIssue.OfflinePlate => L.T("certifier_offline_plate", "卡迈克尔制药中低端产线无需联网认证。"),
            CertifierIssue.Quality => L.T("certifier_err_quality", "请提高机器质量后再认证"),
            CertifierIssue.NoDrugs => L.T("certifier_err_no_drugs", "没有需要办理的合格药品"),
            CertifierIssue.Isotope => L.T("certifier_err_iso_short", "本厂同位素不足 {0} µL", batch.IsotopeCost),
            CertifierIssue.Chip => L.T("certifier_err_chip", "本批需要 {0} 次联网登记，芯片可用 {1} 次。", batch.NetworkRate, batch.AvailableCharges),
            CertifierIssue.Power => L.T("certifier_err_power", "电量不足"),
            CertifierIssue.SmartYield => L.T("certifier_err_smart_zero", "智能提取当前每件原厂药产量为 0 µL。请将机器效率提高到 +{0}%，或关闭智能提取。",
                ModuleInfluence.Required(Settings.Current.Certifier.EfficiencyStep, MachineModuleSettings.Current.Efficiency)),
            CertifierIssue.Performance => L.T("certifier_err_perf", "请提高机器性能后再提取"),
            CertifierIssue.NoDonors => L.T("certifier_err_no_donors", "没有可提取同位素的物品"),
            CertifierIssue.StockFull => L.T("certifier_err_stock_full", "机内库存已满"),
            CertifierIssue.BatchTooLarge => L.T("certifier_err_batch_too_large", "本批所需同位素超过库存上限，请分批认证。"),
            _ => null
        };

        internal static string LockedNames(CertifierBatch batch) => string.Join(L.T("list_sep", "、"),
            batch.Locked.Select(dose => batch.Extracting
                ? L.T("certifier_locked_perf", "{0}（需 {1}% 性能）", dose.Name, dose.Gate)
                : L.T("certifier_locked_qual", "{0}（需 {1}% 质量）", dose.Name, dose.Gate)));

        private static void UpdateButton(MachineryButton button, string tip, CertifierBatch batch)
        {
            void AddLine(string line) => tip = string.IsNullOrEmpty(tip) ? line : tip + "\n" + line;
            string reason = Reason(batch);
            if (batch.Count > 0 && batch.Power > 0) AddLine(L.T("certifier_btn_power", "本批耗电 {0} kJ。", batch.Power));
            if (batch.Locked.Count > 0)
            {
                string lockedList = LockedNames(batch);
                AddLine(batch.Extracting
                    ? L.T("certifier_btn_locked_perf", "性能不足 {0} 件：{1}", batch.BelowGate, lockedList)
                    : L.T("certifier_btn_locked_qual", "质量不足 {0} 件：{1}", batch.BelowGate, lockedList));
            }
            if (reason != null) AddLine(reason);
            if (button.description != tip) button.SetDescription(tip);
            if (reason == null) button.Enable(); else button.Disable();
        }

        private void Run(CertificationMode? mode)
        {
            if (busy) return;
            var b = mode.HasValue ? Operations.Preview(mode.Value) : Operations.ExtractionPreview();
            if (b.Issue != CertifierIssue.None) return;
            busy = true;
            try
            {
                if (!Operations.Commit(b)) return;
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
                foreach (var entry in b.Items)
                    if (entry.Item is GameItemElement view) IsotopeHighlights.RefreshItem(view);
                Refresh();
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

        private CertifierRatings NightRatings() => Ratings(Operations.Stat(ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT),
            efficiency: Operations.Stat(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT));

        private int ReadyNightGain(CertifierRatings ratings, out string note)
        {
            if (!Operations.Operational || !Operations.OwnedChip ||
                !CertificationSupplies.TryPlanCharge(chip.childItem, ratings.NightGain, out _))
            {
                note = L.T("chip_note_not_ready", "（机器未就绪）");
                return 0;
            }
            if (!Operations.Powered(ratings.NightPower)) { note = L.T("chip_note_no_power", "（供电不足）"); return 0; }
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
