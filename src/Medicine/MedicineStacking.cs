using System;
using System.Collections.Generic;
using System.Linq;
using static MedicineCraftingbyKuon.MedicineItemAdapter;

namespace MedicineCraftingbyKuon
{
    internal static class MedicineStacking
    {
        internal static bool CanStack(GameItem a, GameItem b)
        {
            bool managedA = BrandCertification.IsManagedMedicine(a);
            bool managedB = BrandCertification.IsManagedMedicine(b);
            if (!managedA && !managedB) return true;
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
                HasCredential(a, SaveKeys.Network) != HasCredential(b, SaveKeys.Network) ||
                a.IsTag(SaveKeys.Extracted) != b.IsTag(SaveKeys.Extracted)))
                return false;
            if (a.identifier == MedicineCatalog.Immunivax && !SameInjectorTags(a, b)) return false;
            return SameChemistry(a, b);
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
            foreach (string intTag in new[] { "INJECTOR_BODY", "INJECTOR_INDICATOR", "INJECTOR_COLOR" })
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
            if ((featureA == null) != (featureB == null)) return false;
            return featureA == null ||
                (featureA.realCondition?.identifier == featureB.realCondition?.identifier &&
                featureA.fakeCondition?.identifier == featureB.fakeCondition?.identifier &&
                featureA.isDisabled == featureB.isDisabled &&
                featureA.IsExposed() == featureB.IsExposed());
        }

        private static readonly HashSet<string> batchTags = new HashSet<string>(StringComparer.Ordinal) {
            SaveKeys.Origin, SaveKeys.Stamp, SaveKeys.Isotope, SaveKeys.Network, SaveKeys.Extracted,
            SaveKeys.ContrabandProjection,
            SaveKeys.Certified, SaveKeys.Uncertified, "IS_OWNED_TAG", "CUSTOM_NAME_TAG", "manufacturer",
            DoseComposition.ActiveIngredientTag, "CHEM_ITEM_TAG", "CHEMICAL_PRODUCT_TAG", "CHEMICAL_PRODUCT_PURITY_TAG",
            "CHEMICAL_INTENT_TAG", "BLENDABLE_TAG", "SOLUBLE_TAG", "CONTRABAND", "CONTRABAND_ITEM_TAG", "CONTRABAND_LEVEL",
            "INJECTOR_BODY", "INJECTOR_INDICATOR", "INJECTOR_COLOR", "INJECTOR_COMPANY", "INJECTOR_MODEL",
            "INJECTOR_SERIAL", "ISSUE_BODY", "ISSUE_INDICATOR", "ISSUE_COLOR", "ISSUE_SERIAL", "ISSUE_LABEL"
        };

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

        internal static void Split(GameItem source, GameItem part)
        {
            if (!Entry.Enabled || part == null || !BrandCertification.IsManagedMedicine(source)) return;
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
                ChemicalProductHelper.SetPurityFeature(part, grade.realCondition, grade.fakeCondition);
                var copy = ChemicalProductHelper.GetChemicalFeature(part);
                copy.isDisabled = grade.isDisabled;
                copy.SetExposed(grade.IsExposed());
            }
            if (BrandCertification.CanLoad(part))
            {
                BrandCertification.Restore(part);
                var defect = source.FindItemFeatureByCategory(SaveKeys.FeatureCategory);
                var copy = part.FindItemFeatureByCategory(SaveKeys.FeatureCategory);
                if (defect != null && copy?.identifier == defect.identifier)
                {
                    copy.SetExposed(defect.IsExposed());
                    copy.isDisabled = defect.isDisabled;
                }
            }
            else part.ValidateShapeState();
            // ValidateShapeState rebuilds the derived dictionary. Preserve earlier postfix
            // values which exist only on the child and its independently mutable dose tags.
            CopyBatchTags(source.modifiedState, part.modifiedState);
            foreach (var pair in priorOverrides) part.modifiedState.dict[pair.Key] = pair.Value.Clone();
            if (Immunivax.IsCrafted(part)) Immunivax.BindCrafted(part);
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

    internal static class SplitCertifiedBatch
    {
        private static void Postfix(GameItem __instance, GameItem __result)
        {
            if (Entry.Enabled) MedicineStacking.Split(__instance, __result);
        }
    }
}
