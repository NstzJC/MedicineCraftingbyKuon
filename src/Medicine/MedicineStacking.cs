using System;
using System.Collections.Generic;
using System.Linq;
using static MedicineCraftingbyKuon.MedicineItemAdapter;

namespace MedicineCraftingbyKuon
{
    internal static partial class MedicineStacking
    {
        internal static bool HasExtractionMark(GameItem item) => item?.state?.IsTag(SaveKeys.Extracted) == true;

        internal static bool CanStack(GameItem a, GameItem b)
        {
            bool managedA = BrandCertification.IsManagedMedicine(a);
            bool managedB = BrandCertification.IsManagedMedicine(b);
            if (!managedA && !managedB) return HasExtractionMark(a) == HasExtractionMark(b);
            if (managedA != managedB || a.state == null || b.state == null) return false;
            if (a.identifier != b.identifier) return false;
            if (a.name != b.name || a.unitValue != b.unitValue) return false;
            if (GeneralHelper.IsItemOwned(a) != GeneralHelper.IsItemOwned(b)) return false;
            if (!CertificationContraband.SameRecord(a, b) ||
                ContrabandHelper.IsContraband(a) != ContrabandHelper.IsContraband(b) ||
                ContrabandHelper.GetContrabandLevelInInt(a) != ContrabandHelper.GetContrabandLevelInInt(b))
                return false;
            if (ChemicalFeedbackHelper.GetChemicalIntent(a) != ChemicalFeedbackHelper.GetChemicalIntent(b)) return false;
            if (!SameTypes(a.itemTypes, b.itemTypes)) return false;
            if (!string.Equals(Field(a, "manufacturer"), Field(b, "manufacturer"), StringComparison.Ordinal))
                return false;
            if (BrandCertification.CanLoad(a) && (BrandCertification.Source(a) != BrandCertification.Source(b) ||
                !string.Equals(Credential(a, SaveKeys.Stamp), Credential(b, SaveKeys.Stamp), StringComparison.Ordinal) ||
                !string.Equals(Credential(a, SaveKeys.Isotope), Credential(b, SaveKeys.Isotope), StringComparison.Ordinal) ||
                !string.Equals(Credential(a, SaveKeys.Network), Credential(b, SaveKeys.Network), StringComparison.Ordinal) ||
                a.IsTag(SaveKeys.Extracted) != b.IsTag(SaveKeys.Extracted)))
                return false;
            if (a.identifier == MedicineCatalog.Immunivax && !SameInjectorTags(a, b)) return false;
            return ChemistryRegistry.IngredientsReady && SameInspection(a.FindItemFeatureByCategory(SaveKeys.FeatureCategory),
                b.FindItemFeatureByCategory(SaveKeys.FeatureCategory)) && SameChemistry(a, b);
        }

        private static bool SameInspection(ItemFeature a, ItemFeature b)
        {
            if (a == null || b == null) return a == b;
            return a.identifier == b.identifier && a.isDisabled == b.isDisabled &&
                a.IsExposed() == b.IsExposed() && a.IsFeatureDiscovered() == b.IsFeatureDiscovered() &&
                a.isExposing == b.isExposing && a.useCondition == b.useCondition &&
                SameCondition(a.fakeCondition, b.fakeCondition) && SameCondition(a.realCondition, b.realCondition);
        }

        private static bool SameCondition(ItemCondition a, ItemCondition b)
        {
            if (a == null || b == null) return a == b;
            return a.identifier == b.identifier && a.category == b.category && a.display == b.display &&
                a.modValue == b.modValue && a.modValueDisplay == b.modValueDisplay &&
                a.isTransformative == b.isTransformative && a.hiddenAsPublic == b.hiddenAsPublic &&
                a.customValue == b.customValue && a.compareValue == b.compareValue &&
                a.onActivateActionId == b.onActivateActionId;
        }

        private static ItemCondition CopyCondition(ItemCondition c) => c == null ? null : new ItemCondition {
            identifier = c.identifier, category = c.category, display = c.display,
            modValue = c.modValue, modValueDisplay = c.modValueDisplay, isTransformative = c.isTransformative,
            hiddenAsPublic = c.hiddenAsPublic, customValue = c.customValue, compareValue = c.compareValue,
            onActivateActionId = c.onActivateActionId
        };

        private static void CopyInspection(ItemFeature source, ItemFeature copy)
        {
            // SetExposed can execute the active condition. Splitting is not another inspection.
            copy.useCondition = false;
            copy.SetExposed(source.IsExposed());
            copy.useCondition = source.useCondition;
            copy.SetFeatureDiscovered(source.IsFeatureDiscovered());
            copy.isExposing = source.isExposing;
            copy.isDisabled = source.isDisabled;
        }

        private static bool SameTypes(List<string> a, List<string> b)
        {
            int count = a?.Count ?? 0;
            if (count != (b?.Count ?? 0)) return false;
            if (count == 0) return true;
            var counts = new Dictionary<string, int>(count, StringComparer.Ordinal);
            foreach (string type in a) counts[type] = counts.TryGetValue(type, out int n) ? n + 1 : 1;
            foreach (string type in b)
            {
                if (!counts.TryGetValue(type, out int n) || n == 0) return false;
                counts[type] = n - 1;
            }
            return true;
        }

        private static bool SameInjectorTags(GameItem a, GameItem b)
        {
            foreach (var issue in new[] { "ISSUE_BODY", "ISSUE_INDICATOR", "ISSUE_COLOR", "ISSUE_SERIAL", "ISSUE_LABEL" })
                if (a.IsTag(issue) != b.IsTag(issue)) return false;
            if (!SameInspection(a.FindItemFeatureByCategory(ItemFeatureList.CATEGORY_GENUINE_INJECTOR),
                b.FindItemFeatureByCategory(ItemFeatureList.CATEGORY_GENUINE_INJECTOR))) return false;
            foreach (string intTag in new[] { "INJECTOR_BODY", "INJECTOR_INDICATOR", "INJECTOR_LABEL", "INJECTOR_COLOR" })
            {
                if (a.IsTag(intTag) != b.IsTag(intTag) ||
                    a.GetTagReadonly(intTag).GetInt() != b.GetTagReadonly(intTag).GetInt())
                    return false;
            }
            foreach (string strTag in new[] { "INJECTOR_COMPANY", "INJECTOR_MODEL", "INJECTOR_SERIAL" })
            {
                if (a.IsTag(strTag) != b.IsTag(strTag) ||
                    !string.Equals(Field(a, strTag), Field(b, strTag), StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        private static bool SameChemistry(GameItem a, GameItem b)
        {
            // An unregistered saved component is invisible to the host liquid enumeration.
            if (!ChemistryRegistry.CanReadContents(a) || !ChemistryRegistry.CanReadContents(b)) return false;
            if (a.IsTag("CHEM_ITEM_TAG") != b.IsTag("CHEM_ITEM_TAG")) return false;
            if (ChemicalProductHelper.HasChemicalPurity(a) != ChemicalProductHelper.HasChemicalPurity(b)) return false;
            if (!string.Equals(Field(a, "ACTIVATE_INGREDIENT_TAG"), Field(b, "ACTIVATE_INGREDIENT_TAG"), StringComparison.Ordinal))
                return false;
            foreach (var liquid in Liquid.Liquids)
            {
                if (string.IsNullOrEmpty(liquid?.currentPart)) continue;
                string key = liquid.currentPart;
                a.state.dict.TryGetValue(key, out var savedA);
                b.state.dict.TryGetValue(key, out var savedB);
                if ((savedA?.GetInt() ?? 0) != (savedB?.GetInt() ?? 0) ||
                    a.GetTagReadonly(key).GetInt() != b.GetTagReadonly(key).GetInt())
                    return false;
            }
            var featureA = ChemicalProductHelper.GetChemicalFeature(a);
            var featureB = ChemicalProductHelper.GetChemicalFeature(b);
            return SameInspection(featureA, featureB);
        }

        private static readonly HashSet<string> batchTags = new HashSet<string>(StringComparer.Ordinal) {
            SaveKeys.Origin, SaveKeys.Stamp, SaveKeys.Isotope, SaveKeys.Network, SaveKeys.Extracted,
            SaveKeys.ContrabandProjection,
            "IS_OWNED_TAG", "CUSTOM_NAME_TAG", "manufacturer",
            DoseComposition.ActiveIngredientTag, "CHEM_ITEM_TAG", "CHEMICAL_PRODUCT_TAG", "CHEMICAL_PRODUCT_PURITY_TAG",
            "CHEMICAL_INTENT_TAG", "BLENDABLE_TAG", "SOLUBLE_TAG", "CONTRABAND", "CONTRABAND_ITEM_TAG", "CONTRABAND_LEVEL",
            "INJECTOR_BODY", "INJECTOR_INDICATOR", "INJECTOR_LABEL", "INJECTOR_COLOR", "INJECTOR_COMPANY", "INJECTOR_MODEL",
            "INJECTOR_SERIAL", "ISSUE_BODY", "ISSUE_INDICATOR", "ISSUE_COLOR", "ISSUE_SERIAL", "ISSUE_LABEL"
        };

        static MedicineStacking() => RegisterLegacyBatchTags(batchTags);
        static partial void RegisterLegacyBatchTags(HashSet<string> tags);

        private static bool IsBatchTag(string key) =>
            batchTags.Contains(key) || key.StartsWith("CURRENT_PART_", StringComparison.Ordinal);

        private static void CopyBatchTags(TagSystem source, TagSystem part)
        {
            // The native split creates a fresh retail item. Remove its random factory defaults
            // only where this mod owns the batch data. Earlier postfixes keep their own keys.
            foreach (string key in part.dict.Keys.Where(IsBatchTag).ToArray())
                if (!source.dict.ContainsKey(key)) part.dict.Remove(key);
            foreach (var pair in source.dict)
                if (IsBatchTag(pair.Key)) part.dict[pair.Key] = pair.Value.Clone();
        }

        private static void CopyInjectorInspection(GameItem source, GameItem part)
        {
            const string category = ItemFeatureList.CATEGORY_GENUINE_INJECTOR;
            var inspection = source.FindItemFeatureByCategory(category);
            if (inspection == null) return;
            var copy = part.FindItemFeatureByCategory(category);
            if (copy == null)
            {
                copy = new ItemFeature(category) { identifier = inspection.identifier };
                part.AddItemFeature(copy);
            }
            copy.SetConditions(CopyCondition(inspection.fakeCondition), CopyCondition(inspection.realCondition));
            copy.isFeatureMatch = inspection.isFeatureMatch;
            CopyInspection(inspection, copy);
        }

        // A later patch can remove the split postfix. Never pour the new factory's random mixture.
        internal static void EnsurePourContents(GameItem source, GameItem part)
        {
            if (!SameChemistry(source, part)) Split(source, part);
        }

        internal static void Split(GameItem source, GameItem part)
        {
            if (!Entry.Enabled || part == null || ReferenceEquals(source, part)) return;
            if (!BrandCertification.IsManagedMedicine(source))
            {
                if (!HasExtractionMark(source)) return;
                // The host creates a fresh item. Carry only the spent marker, even if a
                // different mod has changed this item's manufacturer since extraction.
                if (ReferenceEquals(part.state, source.state)) part.state = part.state.Clone();
                if (ReferenceEquals(part.modifiedState, source.modifiedState)) part.modifiedState = part.modifiedState.Clone();
                var spent = source.state.dict[SaveKeys.Extracted].Clone();
                part.state.dict[SaveKeys.Extracted] = spent;
                part.modifiedState.dict[SaveKeys.Extracted] = spent;
                return;
            }
            if (ReferenceEquals(part.state, source.state)) part.state = CopyTags(part.state);
            if (ReferenceEquals(part.modifiedState, source.modifiedState)) part.modifiedState = CopyTags(part.modifiedState);
            var priorOverrides = part.modifiedState.dict.Where(pair => !IsBatchTag(pair.Key) &&
                (!part.state.dict.TryGetValue(pair.Key, out var value) || !ReferenceEquals(value, pair.Value))).ToArray();
            CopyBatchTags(source.state, part.state);
            CopyBatchTags(source.modifiedState, part.modifiedState);
            foreach (var type in source.itemTypes)
                if (!part.itemTypes.Contains(type)) part.itemTypes.Add(type);
            part.name = source.name;
            part.shortDescription = source.shortDescription;
            part.unitValue = source.unitValue;
            var grade = ChemicalProductHelper.GetChemicalFeature(source);
            if (grade?.realCondition != null && grade.fakeCondition != null)
            {
                ChemicalProductHelper.SetPurityFeature(part, CopyCondition(grade.realCondition), CopyCondition(grade.fakeCondition));
                CopyInspection(grade, ChemicalProductHelper.GetChemicalFeature(part));
            }
            if (BrandCertification.CanLoad(part) && !Oxymo.HasOtherContents(source))
            {
                BrandCertification.Restore(part);
                var defect = source.FindItemFeatureByCategory(SaveKeys.FeatureCategory);
                var copy = part.FindItemFeatureByCategory(SaveKeys.FeatureCategory);
                if (defect != null && copy?.identifier == defect.identifier)
                {
                    copy.SetConditions(CopyCondition(defect.fakeCondition), CopyCondition(defect.realCondition));
                    CopyInspection(defect, copy);
                }
            }
            else part.ValidateShapeState();
            // ValidateShapeState rebuilds the derived dictionary. Preserve earlier postfix
            // values which exist only on the child and its independently mutable dose tags.
            CopyBatchTags(source.modifiedState, part.modifiedState);
            foreach (var pair in priorOverrides) part.modifiedState.dict[pair.Key] = pair.Value.Clone();
            if (part.identifier == MedicineCatalog.Immunivax)
            {
                CopyInjectorInspection(source, part);
                Immunivax.RestoreActions(part);
            }
        }
    }

    internal static class CertificateLabelProtection
    {
        private static bool Prefix(ItemFeature __0, ref bool __result)
        {
            if (!BrandCertification.IsDefect(__0) && __0?.identifier != SaveKeys.PendingFeature && __0?.identifier != SaveKeys.CertifiedFeature)
            {
                return true;
            }
            __result = false;
            return false;
        }
    }

    internal static class CertificateStackProtection
    {
        // 原版对同一物品的多个 mayStackItemFunc 取 OR，另一个 true 就能盖过局部否决，所以在 MayStack 汇总后检查批次。
        private static void Postfix(GameItem __instance, GameItem otherItem, ref bool __result)
        {
            if (__result && Entry.Enabled) __result = MedicineStacking.CanStack(__instance, otherItem);
        }
    }

    internal static class SplitMedicineBatch
    {
        private static void Postfix(GameItem __instance, GameItem __result)
        {
            if (Entry.Enabled) MedicineStacking.Split(__instance, __result);
        }
    }
}
