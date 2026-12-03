using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using static MedicineCraftingbyKuon.MedicineItemAdapter;

namespace MedicineCraftingbyKuon
{
    internal static class MedicineTooltip
    {
        private static string CertificationLabel(GameItem item, Certification status)
        {
            bool stampOnly = CertificationRules.StampSuffices(item.identifier);
            string isotope = stampOnly ? null : Credential(item, SaveKeys.Isotope);
            bool hasIsotope = !string.IsNullOrEmpty(isotope);
            bool wrongIsotope = hasIsotope && isotope != BrandCertification.NativeCompany(item.identifier);
            switch (status)
            {
                case Certification.Correct: return L.T("cert_label_full", "完整认证");
                case Certification.Flawed:
                    if (item.identifier == MedicineCatalog.BlueBlood) return L.T("cert_label_wrong_registry", "联网登记厂牌不符");
                    return hasIsotope ? L.T("cert_label_isotope", "同位素认证") : L.T("cert_label_network", "联网认证");
                case Certification.Poor: return L.T("cert_label_stamp", "仅有厂标");
                case Certification.WrongIsotope: return L.T("cert_label_wrong_iso", "同位素不符");
                case Certification.Wrong:
                    string stamp = L.T("cert_label_wrong_stamp", "厂标不符");
                    return wrongIsotope ? stamp + L.T("list_sep", "、") + L.T("cert_label_wrong_iso", "同位素不符") : stamp;
                case Certification.Pending:
                    var records = new List<string>(2);
                    if (hasIsotope)
                        records.Add(wrongIsotope ? L.T("cert_label_wrong_iso", "同位素不符") : L.T("cert_record_isotope", "本厂同位素"));
                    if (!stampOnly && HasCredential(item, SaveKeys.Network)) records.Add(L.T("cert_record_network", "已联网"));
                    return records.Count == 0 ? L.T("cert_label_pending", "未认证")
                        : L.T("cert_label_missing_stamp", "缺少厂标（{0}）", string.Join(L.T("list_sep", "、"), records));
                default: throw new ArgumentOutOfRangeException(nameof(status));
            }
        }

        internal static void Tooltip(RichTextBuilder builder, GameItem item)
        {
            if (!Entry.Enabled || builder == null || item == null || item.unitCount <= 0) return;
            var status = BrandCertification.Status(item);
            if (status == Certification.Outside) return;
            bool warning = status == Certification.Pending || status == Certification.Wrong || status == Certification.WrongIsotope;
            builder.AddLine(L.T("cert_tip_status", "当前认证状态：{0}", CertificationLabel(item, status)),
                color: warning ? RenderHandler.ColorPalette.LightOrange : RenderHandler.ColorPalette.LightTurquoise);
            bool original = BrandCertification.Original(item);
            builder.AddLine(original
                ? L.T("cert_tip_origin_factory", "来源：原厂")
                : L.T("cert_tip_origin_nonfactory", "来源：非原厂"), color: RenderHandler.ColorPalette.VeryLightCyan);
            if (!original || !CertificationRules.CanCarryIsotope(item.identifier))
                builder.AddLine(L.T("cert_tip_extract_none", "不可提取标志性同位素"), color: RenderHandler.ColorPalette.LightGray);
            else if (item.IsTag(SaveKeys.Extracted))
                builder.AddLine(L.T("cert_tip_extract_done", "已提取标志性同位素"), color: RenderHandler.ColorPalette.LightGray);
            else
                builder.AddLine(L.T("cert_tip_extract_ready", "未提取标志性同位素"), color: RenderHandler.ColorPalette.LightGreen);
        }
    }

    internal static class MedicineTooltipHeader
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            int builder = original.GetMethodBody().LocalVariables.Single(v => v.LocalType == typeof(RichTextBuilder)).LocalIndex;
            var display = AccessTools.Method(typeof(GameItem), nameof(GameItem.DisplayManufacturer));
            var matcher = new CodeMatcher(instructions)
                .MatchStartForward(new CodeMatch(i => i.Calls(display)))
                .ThrowIfInvalid("Missing native tooltip manufacturer display")
                .Advance(1);
            // Unbranded items branch directly here. Both paths must finish the native header first.
            var loadBuilder = CodeInstruction.LoadLocal(builder).MoveLabelsFrom(matcher.Instruction);
            return matcher.Insert(loadBuilder, CodeInstruction.LoadArgument(0),
                CodeInstruction.Call(typeof(MedicineTooltip), nameof(MedicineTooltip.Tooltip))).InstructionEnumeration();
        }
    }
}
