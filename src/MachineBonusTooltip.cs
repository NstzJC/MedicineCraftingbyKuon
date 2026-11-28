using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    [HarmonyPatch(typeof(MachineryHelper), nameof(MachineryHelper.AddTooltipModuleBonus))]
    internal static class MachineBonusTooltip
    {
        private static bool Prefix(RichTextBuilder builder, GameItem item)
        {
            if (!Entry.Enabled || (item?.identifier != Centrifuge.Id && item?.identifier != CertificateMachine.ItemId)) return true;
            if (!item.GetTagReadonly(ModuleHelper.IS_RECEIVING_BONUS_FROM_MODULE_BOOL).GetBool()) return true;

            builder.AddLine(" ").AddLine(LocHelper.GetLocalizedMechanic("mech_effect_from_module"), color: RenderHandler.ColorPalette.Cyan);
            Row(L.T("stat_perf", "性能"), ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT);
            Row(L.T("stat_eff", "效率"), ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT);
            Row(L.T("stat_qual", "质量"), ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT);
            return false;

            void Row(string label, string tag)
            {
                int bonus = item.GetTagReadonly(tag).GetInt();
                if (bonus == 0) return;
                string effect = item.identifier == Centrifuge.Id ? Centrifuge.ModuleEffect(tag, bonus) : CertificateMachine.ModuleEffect(tag, bonus);
                string percent = bonus.ToString("+0;-0") + "%";
                // The left and right halves form one native row. Tooltip mods need no second annotation.
                builder.Add($"{label}  {percent,-5}  ", bonus > 0 ? RenderHandler.ColorPalette.LightGreen : RenderHandler.ColorPalette.LightOrange);
                builder.AddLine(effect, color: RenderHandler.ColorPalette.Gray);
            }
        }
    }
}
