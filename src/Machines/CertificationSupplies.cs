using Palette = RenderHandler.ColorPalette;

namespace MedicineCraftingbyKuon
{
    internal static class CertificationSupplies
    {
        internal static string ChipName => L.T("chip_name", "网络入侵芯片");
        internal const int ChipCells = 2;
        internal static long Count(GameItem chip) =>
            chip != null && chip.state.dict.TryGetValue(SaveKeys.Charges, out var count) ? count.GetLong() : 0;
        internal static void SetCount(GameItem chip, long value)
        {
            chip.ModifyTag(SaveKeys.Charges, t => t.Enable().SetLong(value));
        }

        internal static void AddChipTooltip(RichTextBuilder builder, GameItem chip)
        {
            int gain = CertificateMachine.ForecastChipNight(chip, out string note);
            int progress = chip.GetTagReadonly(SaveKeys.ChipProgress).GetInt();
            builder.Add(L.T("chip_tip_night_label", "预计每晚破解进度："), Palette.LightCyan)
                .AddLine(L.T("chip_tip_night_val", "+{0} 点{1}", gain, note), color: gain > 0 ? Palette.LightGreen : Palette.LightOrange);
            builder.Add(L.T("chip_tip_perf_label", "机器性能每 +1%："), Palette.LightCyan)
                .AddLine(L.T("chip_tip_perf_val", "每晚 +{0} 点", CertificateMachine.NightGainPerPerformance.ToString("0.##", L.NumberCulture)), color: Palette.LightTurquoise);
            builder.Add(L.T("chip_tip_prog_label", "当前破解进度："), Palette.LightCyan).Add($"{progress}/{ChipProgress.PointsPerCharge}  ", Palette.VeryLightGreen)
                .AddProgressBar((float)progress / ChipProgress.PointsPerCharge, 10, Palette.LightGreen, end: "\n");
            builder.Add(L.T("chip_tip_charges_label", "已积攒可入侵次数："), Palette.LightCyan)
                .AddLine(L.T("chip_tip_charges_val", "{0} 次", Count(chip)), color: Palette.LightYellow);
        }

        internal static void SetContraband(GameItem item, int level)
        {
            if (!SaveManager.IsDecoding) ContrabandHelper.InitContrabandItem(item, level);
        }

        internal static bool TryPlanCharge(GameItem chip, int gain, out (long Charges, int Points) next) =>
            ChipProgress.TryAdvance(Count(chip), chip.GetTagReadonly(SaveKeys.ChipProgress).GetInt(), gain, out next);

        internal static bool TryCharge(GameItem chip, GameItem cell, int cost, int gain)
        {
            if (chip?.identifier != MedicineCatalog.Chip || gain <= 0 || cell == null || !PowerHelper.CanDrawPowerSource(cell, cost)) return false;
            if (!TryPlanCharge(chip, gain, out var next) || !PowerHelper.DrawPowerSource(cell, cost)) return false;
            SetCount(chip, next.Charges);
            chip.ModifyTag(SaveKeys.ChipProgress, t => t.Enable().SetInt(next.Points));
            return true;
        }

        internal static GameItem CreateChip()
        {
            var chip = ItemDirectory.CreateEmptyItem(MedicineCatalog.Chip);
            chip.SetShape(new GridShapeBuilder().SetDataFill(ChipCells, ChipCells));
            chip.getItemSpriteModifierForItemFunc = ChipReadout.Layers;
            if (!SaveManager.IsDecoding) ChipAppearance(chip);
            chip.unitValue = Settings.Current.Prices.ChipPrice;
            chip.SetGameItemType(TypeHelper.TOOL);
            chip.mayStackItemFunc = (_, __) => false;
            SetContraband(chip, 3);
            ModHelper.SetSource(chip, Entry.Id, Entry.DisplayName);
            return chip;
        }

        internal static void ChipAppearance(GameItem chip)
        {
            chip.name = ChipName;
            chip.customText = string.Empty;
            chip.getItemSpriteModifierForItemFunc = ChipReadout.Layers;
            chip.shortDescription = L.T("chip_desc", "暗网里的紧俏货，来源不明。它本能做成更加惊天动地的事，但是为了你的小命着想，还是低调一些为妙，比如说……装进药品认证机里搞搞药厂的服务器，往他们的数据库里填点正版药品序列号？");
            chip.useSpriteFromMod = true;
            chip.SetSprite(Entry.Id, "pe_network_chip");
        }

    }
}
