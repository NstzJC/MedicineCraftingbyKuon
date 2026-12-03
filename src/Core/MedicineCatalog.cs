using System;
using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal enum Drug { Phagimycin, Oxymo, Salve, Immunivax, Synaprest, Naloxgone, BlueBlood }

    internal readonly struct MedicineIdentity
    {
        internal readonly Drug Drug;
        internal readonly string Id, Ingredient, Company;
        internal readonly int PendingLevel;

        internal MedicineIdentity(Drug drug, string id, string ingredient, string company = null,
            int pendingLevel = 2)
        {
            Drug = drug;
            Id = id;
            Ingredient = ingredient;
            Company = company;
            PendingLevel = company == null ? 0 : pendingLevel;
        }
    }

    internal readonly struct Issuer
    {
        internal readonly string Id, Plate, Stock, Sprite, PlatePriceKey;
        internal readonly int ChemistTier;
        internal Issuer(string id, string plate, string sprite, string platePriceKey, int chemistTier, string stock = null)
        {
            Id = id;
            Plate = plate;
            Stock = stock;
            Sprite = sprite;
            PlatePriceKey = platePriceKey;
            ChemistTier = chemistTier;
        }
    }

    internal static class MedicineCatalog
    {
        internal const string ModId = "MedicineCraftingbyKuon", GuideBook = "certification_guide", GuideItem = ModId + "_" + GuideBook;
        internal const string LoosePill = "unlicensed_phagimycin_pill", LicensedPill = "phagimycin_pill",
            Pink = "pink_injector", Black = "black_injector", Salve = "salve",
            Immunivax = "large_purple_injector", White = "pure_white_injector", BlueBlood = "blue_blood_bag";
        internal const string Carmicheal = "carmicheal", Ashvins = "ashvins", Pastel = "pastel";
        internal const string CarmichealPlate = "PE_carmicheal_certificate_master", AshvinsPlate = "PE_ashvins_certificate_master",
            PastelPlate = "PE_pastel_certificate_master";
        internal const string Chip = "PE_network_registration_chip";
        internal const string Certifier = "PE_pharma_certifier";
        internal const string Centrifuge = "PE_centrifuge";
        internal const string UpgradeII = "PE_RETIRED_CHEMIST_II";
        internal const string UpgradeIII = "PE_RETIRED_CHEMIST_III";
        internal const string UpgradeIV = "PE_RETIRED_CHEMIST_IV";
        internal static readonly IReadOnlyList<Issuer> Issuers = Array.AsReadOnly(new[] {
            new Issuer(Carmicheal, CarmichealPlate, "pe_carmicheal_master_plate", "CarmichealPlatePrice", 2, "PE_CERTIFIER_CARMICHEAL_UL"),
            new Issuer(Ashvins, AshvinsPlate, "pe_ashvins_master_plate", "AshvinsPlatePrice", 3),
            new Issuer(Pastel, PastelPlate, "pe_pastel_master_plate", "PastelPlatePrice", 4, "PE_CERTIFIER_PASTEL_UL")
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
            TryGetIssuer(issuer, out var company) && company.Stock != null ? company.Stock : "PE_CERTIFIER_ISSUER_UL_" + issuer;

        // The finisher's registration order is independent of the order in the handbook.
        internal static readonly IReadOnlyList<MedicineIdentity> Recipes = Array.AsReadOnly(new[] {
            new MedicineIdentity(Drug.Phagimycin, LoosePill, Liquids.Antibiotic, Carmicheal),
            new MedicineIdentity(Drug.Salve, Salve, Liquids.Salve),
            new MedicineIdentity(Drug.Synaprest, Black, Liquids.Synaprest, Pastel, pendingLevel: 3),
            new MedicineIdentity(Drug.Oxymo, Pink, Liquids.Oxymo, Carmicheal),
            new MedicineIdentity(Drug.Immunivax, Immunivax, Liquids.Immunivax, Carmicheal),
            new MedicineIdentity(Drug.Naloxgone, White, Liquids.Naloxgone, Carmicheal, pendingLevel: 1),
            new MedicineIdentity(Drug.BlueBlood, BlueBlood, Liquids.Biogel, Ashvins, pendingLevel: 3)
        });
        internal static readonly MedicineIdentity LicensedMedicine = new MedicineIdentity(Drug.Phagimycin, LicensedPill, Liquids.Antibiotic, Carmicheal);
        private static readonly Dictionary<string, MedicineIdentity> items = Recipes.Append(LicensedMedicine)
            .ToDictionary(item => item.Id, StringComparer.Ordinal);
        private static readonly Dictionary<Drug, MedicineIdentity> byDrug = Recipes.ToDictionary(item => item.Drug);
        internal static MedicineIdentity For(Drug drug) => byDrug[drug];

        internal static readonly IReadOnlyList<MedicineIdentity> CertifiableMedicines = Array.AsReadOnly(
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
        internal const string ContrabandProjection = "PE_PHARMA_CONTRABAND_PROJECTION_V1";
        internal const string WrongFeature = "PE_PHARMA_BRAND_MISMATCH";
        internal const string PoorFeature = "PE_PHARMA_PRINT_ONLY";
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
        internal const string SupplierReceipts = "supplier_receipts_v1";
        internal const string SmugglerChipStockVisit = "smuggler_chip_stock_visit_v1";
    }

    internal static class Liquids
    {
        internal const string Antibiotic = "pe_antibiotic", Oxymo = "pe_oxymo", Salve = "pe_salve",
            Immunivax = "pe_immunivax", Synaprest = "synaprest", Microbe = "microbe", Acid = "acid",
            Dream = "dream_cap_extract", Nightmare = "nightmare_extract", Plant = "plant_matter",
            Caffeine = "caffeine", Methylol = "methylol", Fanta = "fanta";
        internal static readonly string OxymoPart = CurrentPart(Oxymo);
        internal const string GelMash = "pe_active_gel_mash", ActiveGel = "pe_active_gel", Biogel = "pe_biogel",
            Naloxgone = "pe_naloxgone", Base = "base", Stabilizer = "stabilizing_agent", Impurity = "physical_contaminant";
        internal static string CurrentPart(string liquid) => "CURRENT_PART_" + liquid.ToUpperInvariant();
    }
}
