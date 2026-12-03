using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    internal static class PurityActualDisplay
    {
        private static void Postfix(ItemFeature __instance, ref int __result) =>
            __result = MedicinePurityPricing.Adjust(__instance, __instance.realCondition, __result);
    }

    internal static class PurityPublicDisplay
    {
        private static void Postfix(ItemFeature __instance, ref int __result) =>
            __result = MedicinePurityPricing.Adjust(__instance, __instance.fakeCondition, __result);
    }

    internal static class PurityDirectActualDisplay
    {
        // Rev13 reads the raw real-condition percentage to choose the sign and to
        // hide a zero adjustment after exposure. Use the same value as the digits.
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var value = AccessTools.Field(typeof(ItemCondition), nameof(ItemCondition.modValue));
            var adjusted = AccessTools.Method(typeof(PurityDirectActualDisplay), nameof(DisplayedValue));
            var matcher = new CodeMatcher(instructions).MatchStartForward(new CodeMatch(OpCodes.Ldfld, value));
            matcher.ThrowIfInvalid("Missing actual condition value in the feature display");
            return matcher.Advance(1).Insert(CodeInstruction.LoadArgument(0),
                new CodeInstruction(OpCodes.Call, adjusted)).InstructionEnumeration();
        }

        private static int DisplayedValue(int native, ItemFeature feature) =>
            MedicinePuritySettings.Baseline != MedicinePuritySettings.Street && MedicinePurityPricing.IsManaged(feature)
                ? feature.GetActualValueModifier() : native;
    }

    internal static class PurityLabelerDisplay
    {
        private static readonly FieldInfo rowFeature = AccessTools.Field(typeof(LabelerElement), "thisFeature");

        // The labeler's current line and its options format shared ItemCondition
        // objects. Pass the row's feature so only this medicine uses its baseline.
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var format = AccessTools.Method(typeof(ItemCondition), nameof(ItemCondition.GetModValueFormated));
            var adjusted = AccessTools.Method(typeof(PurityLabelerDisplay), nameof(Format));
            var matcher = new CodeMatcher(instructions).MatchStartForward(new CodeMatch(i => i.Calls(format)));
            matcher.ThrowIfInvalid("Missing condition percentage in the labeler");
            var row = CodeInstruction.LoadArgument(0).MoveLabelsFrom(matcher.Instruction);
            return matcher.SetInstruction(new CodeInstruction(OpCodes.Call, adjusted))
                .Insert(row, new CodeInstruction(OpCodes.Ldfld, rowFeature)).InstructionEnumeration();
        }

        internal static string Format(ItemCondition condition, ItemFeature feature)
        {
            string original = condition.GetModValueFormated();
            int native = condition.isTransformative || condition.modValueDisplay != 0 ? condition.modValueDisplay : condition.modValue;
            int adjusted = MedicinePurityPricing.Adjust(feature, condition, native);
            return adjusted == native ? original : adjusted.ToString("+0;-0;0", L.NumberCulture);
        }

        internal static void RefreshOpen()
        {
            var labeler = LabelerUIManager.Instance;
            if (labeler == null || labeler.panel == null || !labeler.panel.activeSelf || labeler.verticalLayoutGroup == null) return;
            foreach (var row in labeler.verticalLayoutGroup.GetComponentsInChildren<LabelerElement>())
            {
                var feature = rowFeature.GetValue(row) as ItemFeature;
                if (!MedicinePurityPricing.IsManaged(feature)) continue;
                var condition = feature.GetCurrentItemCondition();
                if (condition == null) continue;
                row.currentFeatureDisplay.text = LocHelper.GetLocalizedMechanic("mech_label_condition_value",
                    condition.display, Format(condition, feature));
                // Rebuilding the row or changing its selected index can stamp the live item.
                var dropdown = row.dropdown;
                var updated = row.CreateOptionList(feature.category);
                if (dropdown.options.Count != updated.Count) continue;
                if (dropdown.IsExpanded) dropdown.Hide();
                for (int i = 0; i < updated.Count; i++) dropdown.options[i].text = updated[i].text;
                dropdown.RefreshShownValue();
            }
        }
    }
}
