using System;
using System.Collections.Generic;
using static MedicineCraftingbyKuon.BrandCertification;
using static MedicineCraftingbyKuon.MedicineItemAdapter;

namespace MedicineCraftingbyKuon
{
    internal static class MedicineStacking
    {
        internal static bool CanStack(GameItem a, GameItem b)
        {
            bool managedA = IsManagedMedicine(a);
            bool managedB = IsManagedMedicine(b);
            if (!managedA && !managedB) return true;
            if (managedA != managedB || a.state == null || b.state == null) return false;
            if (a.identifier != b.identifier || a.identifier == Immunivax.NativeItemId) return false;
            if (a.name != b.name || a.unitValue != b.unitValue) return false;
            if (GeneralHelper.IsItemOwned(a) != GeneralHelper.IsItemOwned(b)) return false;
            if (ContrabandHelper.IsContraband(a) != ContrabandHelper.IsContraband(b) ||
                ContrabandHelper.GetContrabandLevelInInt(a) != ContrabandHelper.GetContrabandLevelInInt(b))
                return false;
            if (ChemicalFeedbackHelper.GetChemicalIntent(a) != ChemicalFeedbackHelper.GetChemicalIntent(b)) return false;
            if (!SameTypes(a.itemTypes, b.itemTypes)) return false;
            if (!string.Equals(Field(a, "manufacturer"), Field(b, "manufacturer"), StringComparison.Ordinal))
                return false;
            if (CanLoad(a) && (BrandCertification.Source(a) != BrandCertification.Source(b) ||
                !string.Equals(Credential(a, IssuerTag), Credential(b, IssuerTag), StringComparison.Ordinal) ||
                !string.Equals(Credential(a, Isotope), Credential(b, Isotope), StringComparison.Ordinal) ||
                HasCredential(a, Network) != HasCredential(b, Network) ||
                a.IsTag(Extracted) != b.IsTag(Extracted)))
                return false;
            if (a.identifier == Immunivax.ItemId && !SameCraftedImmunivaxTags(a, b)) return false;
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

        private static bool SameCraftedImmunivaxTags(GameItem a, GameItem b)
        {
            if (a.state.IsTag(InsInjectorHelper.INJECTOR_SERIAL) != b.state.IsTag(InsInjectorHelper.INJECTOR_SERIAL))
                return false;
            foreach (string intTag in new[] { "INJECTOR_BODY", "INJECTOR_INDICATOR", "INJECTOR_COLOR" })
            {
                if (a.IsTag(intTag) != b.IsTag(intTag) ||
                    a.GetTagReadonly(intTag).GetInt() != b.GetTagReadonly(intTag).GetInt())
                    return false;
            }
            foreach (string strTag in new[] { "INJECTOR_COMPANY", "INJECTOR_MODEL" })
            {
                if (a.IsTag(strTag) != b.IsTag(strTag) ||
                    !string.Equals(Field(a, strTag), Field(b, strTag), StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        private static bool SameChemistry(GameItem a, GameItem b)
        {
            if (a.IsTag("CHEM_ITEM_TAG") != b.IsTag("CHEM_ITEM_TAG")) return false;
            if (ChemicalProductHelper.HasChemicalPurity(a) != ChemicalProductHelper.HasChemicalPurity(b)) return false;
            if (!string.Equals(Field(a, "ACTIVATE_INGREDIENT_TAG"), Field(b, "ACTIVATE_INGREDIENT_TAG"), StringComparison.Ordinal))
                return false;
            foreach (var liquid in Liquid.Liquids)
            {
                if (a.GetTagReadonly(liquid.currentPart).GetInt() != b.GetTagReadonly(liquid.currentPart).GetInt())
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

        internal static void Split(GameItem source, GameItem part)
        {
            if (!Entry.Enabled || part == null || !IsManagedMedicine(source)) return;
            part.state = CopyTags(source.state);
            part.modifiedState = CopyTags(source.modifiedState);
            part.itemTypes = new List<string>(source.itemTypes);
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
            if (CanLoad(part)) Restore(part);
            else part.ValidateShapeState();
        }
    }

    internal static class CertificateLabelProtection
    {
        private static bool Prefix(ItemFeature __0, ref bool __result)
        {
            if (!BrandCertification.IsDefect(__0) && __0?.identifier != BrandCertification.PendingFeatureId && __0?.identifier != BrandCertification.CertifiedFeatureId)
            {
                return true;
            }
            __result = false;
            return false;
        }
    }

    internal static class CertificateStackProtection
    {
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
