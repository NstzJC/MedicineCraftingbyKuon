using System;

namespace MedicineCraftingbyKuon
{
    internal enum Certification { Outside, Pending, Poor, Flawed, WrongIsotope, Wrong, Correct }

    internal readonly struct DrugSnapshot
    {
        internal readonly string Id, Stamp, Isotope, Network;
        internal readonly bool HasState, HasOrigin;
        internal readonly Certification? FeatureGrade;

        internal DrugSnapshot(string id, bool hasState, bool hasOrigin, string stamp, string isotope, string network)
        {
            Id = id; HasState = hasState; HasOrigin = hasOrigin; Stamp = stamp; Isotope = isotope; Network = network;
            FeatureGrade = null;
        }

        private DrugSnapshot(Certification grade) : this() { FeatureGrade = grade; }
        internal static DrugSnapshot FromFeature(string id) => FromFeature(CertificationRules.FeatureGrade(id));
        internal static DrugSnapshot FromFeature(Certification grade) => new DrugSnapshot(grade);
    }

    internal static class CertificationRules
    {
        internal static bool UsesOnlineRegistry(string company) => company != MedicineCatalog.Carmicheal;
        // Factory Naloxgone can still donate its isotope. Authentication checks only its optical stamp.
        internal static bool StampSuffices(string id) => id == MedicineCatalog.White;
        internal static bool CanCarryIsotope(string id) => id != MedicineCatalog.BlueBlood;
        internal static bool HasRegistration(string id, string issuer, string recorded) =>
            !string.IsNullOrEmpty(recorded) && (id != MedicineCatalog.BlueBlood || recorded == issuer);

        // The index is internal. Only the feature identifiers are written to an item.
        private static readonly string[] featureIds = { null, SaveKeys.PendingFeature, SaveKeys.PoorFeature,
            SaveKeys.FlawedFeature, SaveKeys.WrongIsotopeFeature, SaveKeys.WrongFeature, SaveKeys.CertifiedFeature };
        internal static string FeatureId(Certification grade) => featureIds[(int)grade];
        internal static Certification FeatureGrade(string id)
        {
            int index = Array.IndexOf(featureIds, id);
            return index < 0 ? Certification.Outside : (Certification)index;
        }

        internal static string Credential(string id, bool hasOrigin, string recorded)
        {
            if (id == MedicineCatalog.LoosePill) return null;
            return hasOrigin ? recorded : MedicineCatalog.TryGetItem(id, out var item) ? item.Company : null;
        }

        internal static Certification Status(in DrugSnapshot drug)
        {
            if (drug.FeatureGrade.HasValue) return drug.FeatureGrade.Value;
            if (!drug.HasState || !MedicineCatalog.TryGetItem(drug.Id, out var item) || item.Company == null) return Certification.Outside;
            string stamp = Credential(drug.Id, drug.HasOrigin, drug.Stamp);
            if (string.IsNullOrEmpty(stamp)) return Certification.Pending;
            if (stamp != item.Company) return Certification.Wrong;
            if (StampSuffices(drug.Id)) return Certification.Correct;
            string record = Credential(drug.Id, drug.HasOrigin, drug.Network);
            bool network = HasRegistration(drug.Id, item.Company, record);
            if (!CanCarryIsotope(drug.Id)) return network ? Certification.Correct :
                string.IsNullOrEmpty(record) ? Certification.Poor : Certification.Flawed;
            string isotope = Credential(drug.Id, drug.HasOrigin, drug.Isotope);
            bool irradiated = !string.IsNullOrEmpty(isotope);
            if (irradiated && isotope != item.Company) return Certification.WrongIsotope;
            if (!UsesOnlineRegistry(item.Company)) return irradiated ? Certification.Correct : Certification.Poor;
            if (network && irradiated) return Certification.Correct;
            return network || irradiated ? Certification.Flawed : Certification.Poor;
        }

        internal static int ContrabandLevel(string id, Certification status) =>
            status == Certification.Pending && MedicineCatalog.TryGetItem(id, out var item) ? item.PendingLevel : 0;
    }
}
