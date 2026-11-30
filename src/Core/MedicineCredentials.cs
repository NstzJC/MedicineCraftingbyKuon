using System;

namespace MedicineCraftingbyKuon
{
    // The grade names are persisted verbatim on sold items.
    internal enum Certification { Outside, Pending, Poor, Flawed, WrongIsotope, Wrong, Correct }

    internal readonly struct DrugSnapshot
    {
        internal readonly string Id, Stamp, Isotope, Network;
        internal readonly bool HasState, HasOrigin;
        internal readonly Certification? RecordedGrade;

        internal DrugSnapshot(string id, bool hasState, bool hasOrigin, string stamp, string isotope, string network)
        {
            Id = id; HasState = hasState; HasOrigin = hasOrigin; Stamp = stamp; Isotope = isotope; Network = network;
            RecordedGrade = null;
        }

        private DrugSnapshot(Certification grade) : this() { RecordedGrade = grade; }
        internal static DrugSnapshot FromFeature(string id) => FromFeature(CertificationRules.FeatureGrade(id));
        internal static DrugSnapshot FromFeature(Certification grade) => new DrugSnapshot(grade);
        internal static DrugSnapshot FromSale(string grade) =>
            new DrugSnapshot(Enum.TryParse(grade, out Certification saved) ? saved : Certification.Flawed);
    }

    internal static class CertificationRules
    {
        // Indexed by Certification. Names and identifiers are both part of the item save format.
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
            if (drug.RecordedGrade.HasValue) return drug.RecordedGrade.Value;
            if (!drug.HasState || !MedicineCatalog.TryGetItem(drug.Id, out var item) || item.Company == null) return Certification.Outside;
            string stamp = Credential(drug.Id, drug.HasOrigin, drug.Stamp);
            if (string.IsNullOrEmpty(stamp)) return Certification.Pending;
            if (stamp != item.Company) return Certification.Wrong;
            string isotope = Credential(drug.Id, drug.HasOrigin, drug.Isotope);
            bool irradiated = !string.IsNullOrEmpty(isotope);
            if (irradiated && isotope != item.Company) return Certification.WrongIsotope;
            bool network = !string.IsNullOrEmpty(Credential(drug.Id, drug.HasOrigin, drug.Network));
            if (network && irradiated) return Certification.Correct;
            return network || irradiated ? Certification.Flawed : Certification.Poor;
        }

        internal static int ContrabandLevel(string id, Certification status) =>
            status == Certification.Pending && MedicineCatalog.TryGetItem(id, out var item) ? item.PendingLevel : 0;
    }
}
