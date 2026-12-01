using System;
using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal enum Drug { Phagimycin, Oxymo, Salve, Immunivax, Synaprest }

    internal readonly struct MedicineIdentity
    {
        internal readonly Drug Drug;
        internal readonly string Id, Ingredient, Company;
        internal readonly int Tier, PendingLevel;

        internal MedicineIdentity(Drug drug, string id, string ingredient, int tier, string company = null,
            int pendingLevel = 2)
        {
            Drug = drug;
            Id = id;
            Ingredient = ingredient;
            Company = company;
            Tier = tier;
            PendingLevel = company == null ? 0 : pendingLevel;
        }
    }

    internal readonly struct Issuer
    {
        internal readonly string Id, Plate, Stock, Sprite;
        internal Issuer(string id, string plate, string stock, string sprite)
        {
            Id = id;
            Plate = plate;
            Stock = stock;
            Sprite = sprite;
        }
    }

    internal static class MedicineCatalog
    {
        internal const string ModId = "MedicineCraftingbyKuon", GuideBook = "certification_guide", GuideItem = ModId + "_" + GuideBook;
        internal const string LoosePill = "unlicensed_phagimycin_pill", LicensedPill = "phagimycin_pill",
            Pink = "pink_injector", Black = "black_injector", Salve = "salve",
            Immunivax = "large_purple_injector";
        internal const string Carmicheal = "carmicheal", Pastel = "pastel";
        internal const string CarmichealPlate = "PE_pharma_certificate_2026_11_07", PastelPlate = "PE_pastel_certificate_master";
        internal const string Chip = "PE_network_registration_chip";
        internal const string Certifier = "PE_pharma_certifier_2026_11_07";
        internal const string Centrifuge = "PE_centrifuge";
        internal const string UpgradeII = "PE_RETIRED_CHEMIST_II";
        internal const string UpgradeIII = "PE_RETIRED_CHEMIST_III";
        internal const string UpgradeIV = "PE_RETIRED_CHEMIST_IV";
        internal static readonly IReadOnlyList<Issuer> Issuers = Array.AsReadOnly(new[] {
            new Issuer(Carmicheal, CarmichealPlate, "PE_CERTIFIER_CARMICHEAL_UL", "pe_master_carmicheal_c"),
            new Issuer(Pastel, PastelPlate, "PE_CERTIFIER_PASTEL_UL", "pe_master_pastel_d")
        });
        internal static bool TryGetIssuer(string id, out Issuer issuer)
        {
            foreach (var company in Issuers) if (company.Id == id) { issuer = company; return true; }
            issuer = default;
            return false;
        }
        internal static bool TryGetIssuerByPlate(string plateId, out Issuer issuer)
        {
            foreach (var company in Issuers) if (company.Plate == plateId) { issuer = company; return true; }
            issuer = default;
            return false;
        }
        internal static string StockKey(string issuer) =>
            TryGetIssuer(issuer, out var company) ? company.Stock : "PE_CERTIFIER_ISSUER_UL_" + issuer;

        // The finisher's registration order is independent of the order in the handbook.
        internal static readonly IReadOnlyList<MedicineIdentity> Recipes = Array.AsReadOnly(new[] {
            new MedicineIdentity(Drug.Phagimycin, LoosePill, Liquids.Antibiotic, 2, Carmicheal),
            new MedicineIdentity(Drug.Salve, Salve, Liquids.Salve, 3),
            new MedicineIdentity(Drug.Synaprest, Black, Liquids.Synaprest, 4, Pastel, pendingLevel: 3),
            new MedicineIdentity(Drug.Oxymo, Pink, Liquids.Oxymo, 2, Carmicheal),
            new MedicineIdentity(Drug.Immunivax, Immunivax, Liquids.Immunivax, 3, Carmicheal)
        });
        internal static readonly MedicineIdentity LicensedMedicine = new MedicineIdentity(Drug.Phagimycin, LicensedPill, Liquids.Antibiotic, 3, Carmicheal);
        private static readonly Dictionary<string, MedicineIdentity> items = Recipes.Append(LicensedMedicine)
            .ToDictionary(item => item.Id, StringComparer.Ordinal);
        private static readonly Dictionary<Drug, MedicineIdentity> byDrug = Recipes.ToDictionary(item => item.Drug);
        internal static MedicineIdentity For(Drug drug) => byDrug[drug];

        internal static readonly IReadOnlyList<MedicineIdentity> Guide = Array.AsReadOnly(
            new[] { LoosePill, Pink, Salve, Immunivax, Black }.Select(id => items[id]).ToArray());
        internal static readonly IReadOnlyList<MedicineIdentity> Certified = Array.AsReadOnly(
            Recipes.Where(item => item.Company != null).OrderBy(item => item.Drug).ToArray());

        internal static bool TryGetItem(string id, out MedicineIdentity item)
        {
            item = default;
            return id != null && items.TryGetValue(id, out item);
        }
    }

    internal static class MedicineOrigin
    {
        internal const string Original = "original", Self = "self", Unlicensed = "unlicensed";
    }

    internal static class SaveKeys
    {
        internal const string Origin = "PE_PHARMA_ORIGIN_V2";
        internal const string Stamp = "PE_PHARMA_BRAND_STAMP";
        internal const string Isotope = "PE_PHARMA_ISOTOPE_V2";
        internal const string Network = "PE_PHARMA_NETWORK_V2";
        internal const string Extracted = "PE_PHARMA_EXTRACTED_V2";
        internal const string Certified = "PE_PHARMA_CERTIFIED";
        internal const string Uncertified = "PE_PHARMA_UNCERTIFIED";
        internal const string ContrabandProjection = "PE_PHARMA_CONTRABAND_PROJECTION_V1";
        internal const string WrongFeature = "PE_PHARMA_BRAND_MISMATCH";
        internal const string PoorFeature = "PE_forged_pharma_certificate_2026_11_07";
        internal const string PendingFeature = "PE_PHARMA_UNCERTIFIED_PRICE";
        internal const string CertifiedFeature = "PE_PHARMA_CERTIFIED_LABEL";
        internal const string FlawedFeature = "PE_PHARMA_PARTIAL_CERT";
        internal const string WrongIsotopeFeature = "PE_PHARMA_WRONG_ISOTOPE";
        internal const string FeatureCategory = "PE_PHARMA_BRAND_AUTHENTICITY";
        internal const string RegularLabel = "PE_pharma_label_regular";
        internal const string Plate = "PE_PHARMA_CERTIFICATE_TEMPLATE";
        internal const string CompanyName = "PE_PHARMA_COMPANY_NAME";
        internal const string Charges = "PE_REGISTRATION_CHARGES";
        internal const string ChipProgress = "PE_REGISTRATION_PROGRESS";
        internal const string SmartExtraction = "PE_CERTIFIER_SMART_EXTRACTION";
        internal const string TrayIngots = "PE_CERTIFIER_TRAY_INGOTS";
        internal const string ChemistProgress = "chemist_progress_2026_11_06";
    }

    internal static class Liquids
    {
        internal const string Antibiotic = "pe_antibiotic", Oxymo = "pe_oxymo", Salve = "pe_salve",
            Immunivax = "pe_immunivax", Synaprest = "synaprest", Microbe = "microbe", Acid = "acid",
            Dream = "dream_cap_extract", Nightmare = "nightmare_extract", Plant = "plant_matter",
            Caffeine = "caffeine", Methylol = "methylol", Fanta = "fanta";
        internal static readonly string DreamPart = CurrentPart(Dream), OxymoPart = CurrentPart(Oxymo);
        internal static string CurrentPart(string liquid) => "CURRENT_PART_" + liquid.ToUpperInvariant();
    }
}
