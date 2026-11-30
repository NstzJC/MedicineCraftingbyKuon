using System;
using System.Collections.Generic;
using static MedicineCraftingbyKuon.MedicineItemAdapter;

namespace MedicineCraftingbyKuon
{
    internal static class BrandCertification
    {
        internal const string UncertifiedTag = SaveKeys.Uncertified;
        internal const string CertifiedTag = SaveKeys.Certified;
        internal const string FeatureId = SaveKeys.WrongFeature;
        internal const string PoorFeatureId = SaveKeys.PoorFeature;
        internal const string PendingFeatureId = SaveKeys.PendingFeature;
        internal const string CertifiedFeatureId = SaveKeys.CertifiedFeature;
        internal const string IssuerTag = SaveKeys.Stamp;
        private const string LicensedPill = MedicineCatalog.LicensedPill;
        private static long LicensedPillValue => Settings.Current.Prices.LicensedPillValue;
        private const string Category = SaveKeys.FeatureCategory;

        internal static string NativeCompany(string id) => MedicineCatalog.TryGetItem(id, out var item) ? item.Company : null;

        internal const string Origin = SaveKeys.Origin;
        internal const string Isotope = SaveKeys.Isotope;
        internal const string Network = SaveKeys.Network;
        internal const string Extracted = SaveKeys.Extracted;
        internal const string FlawedFeature = SaveKeys.FlawedFeature;
        internal const string WrongIsotopeFeature = SaveKeys.WrongIsotopeFeature;
        internal static string Source(GameItem item)
        {
            string recorded = Field(item, Origin);
            if (recorded == MedicineOrigin.Self || recorded == MedicineOrigin.Unlicensed) return recorded;
            if (item.identifier == MedicineCatalog.LoosePill || IsCounterfeitImmunivax(item)) return MedicineOrigin.Unlicensed;
            return recorded ?? MedicineOrigin.Original;
        }

        internal static bool IsCounterfeitImmunivax(GameItem item)
        {
            if (item.identifier != Immunivax.ItemId) return false;
            if (item.IsTag(InsInjectorHelper.ISSUE_COLOR) || item.IsTag(InsInjectorHelper.ISSUE_LABEL)) return true;
            if (!item.IsTag(InsInjectorHelper.ISSUE_SERIAL)) return false;
            // Vanilla recalled originals use a seven-digit serial with a known three-digit prefix.
            string serial = Field(item, InsInjectorHelper.INJECTOR_SERIAL);
            return serial?.Length != 7 || !int.TryParse(serial, out int number) ||
                Array.IndexOf(InsInjectorHelper.RECALLED_PREFIX, number / 10000) < 0;
        }
        internal static bool Original(GameItem item) => Source(item) == MedicineOrigin.Original;
        internal static bool CanExtract(GameItem item) => CanLoad(item) && Original(item) && !item.IsTag(Extracted);
        internal static int Gate(string id) => MedicineCatalog.TryGetItem(id, out var item) ? Settings.Current.Drugs[item.Drug].CertificationQuality : 0;
        internal static Certification Status(GameItem item) => CertificationRules.Status(ReadCredentials(item));

        internal static bool IsDefect(ItemFeature feature) => feature != null &&
            CertificationRules.FeatureGrade(feature.identifier) is Certification.Wrong or Certification.WrongIsotope or Certification.Flawed or Certification.Poor;
        internal static bool CanLoad(GameItem item) => item != null && item.unitCount > 0 && NativeCompany(item.identifier) != null;
        internal static bool IsManagedMedicine(GameItem item) =>
            MedicineCatalog.TryGetItem(item?.identifier, out _);

        internal static void MarkOutput(GameItem item)
        {
            if (!CanLoad(item)) return;
            Set(item, Origin, MedicineOrigin.Self);
            if (item.identifier == Immunivax.ItemId) Immunivax.MarkCrafted(item);
            Set(item, IssuerTag, null);
            Set(item, Isotope, null);
            Set(item, Network, null);
            item.DisableTag(Extracted, true);
            Sync(item);
        }

        internal static void RemovePrint(GameItem item)
        {
            EnsureRecord(item);
            Set(item, IssuerTag, null);
            Sync(item);
        }

        internal static void TakeIsotope(GameItem item, bool preserveIsotope)
        {
            EnsureRecord(item);
            item.EnableTag(Extracted, true);
            if (!preserveIsotope) Set(item, Isotope, null);
            Sync(item);
        }

        internal static void Stamp(GameItem item, string company, bool isotope, bool network)
        {
            EnsureRecord(item);
            if (item.identifier == MedicineCatalog.LoosePill)
                ConvertPill(item);
            if (Immunivax.IsCrafted(item) && !item.state.IsTag("INJECTOR_SERIAL"))
                item.ModifyTag("INJECTOR_SERIAL", t => t.Enable().SetString(InsInjectorHelper.GenerateCorrectSerial()), true);
            Set(item, IssuerTag, company);
            if (isotope) Set(item, Isotope, company);
            if (network) Set(item, Network, company);
            Sync(item);
        }

        private static void ApplyPendingContraband(GameItem item, int level)
        {
            ContrabandHelper.InitContrabandItem(item, level);
            item.RemoveContrabandFeature();
        }

        private static void ConvertPill(GameItem item)
        {
            item.identifier = LicensedPill;
            item.identifierName = TagSystem.StringToDisplayString(LicensedPill);
            item.name = LocHelper.GetLocalizedItem("item_phagimycin_pill_name");
            item.flavorText = LocHelper.GetLocalizedItem("item_phagimycin_pill_flavor");
            item.shortDescription = "";
            item.useSpriteFromMod = false;
            item.SetSprite("Items/items_medical", "pill1");
            item.unitValue = LicensedPillValue;
        }

        private static void ApplyBrand(GameItem item, string issuer)
        {
            item.EnableManufacturer(issuer);
            if (Immunivax.IsCrafted(item))
            {
                string display = issuer == CompanyPlates.Carmicheal ? InsInjectorHelper.CORRECT_COMPANY :
                    CompanyPlates.CompanyName(issuer);
                item.ModifyTag("INJECTOR_COMPANY", t => t.Enable().SetString(display));
            }
        }

        private static void SyncPriceFeature(GameItem item, Certification status, bool preserveExposure = false)
        {
            int baseValueMod = Settings.Current.Trade.PendingValueMod;
            string id = CertificationRules.FeatureId(status);
            var feature = id == null ? null : item.FindItemFeatureByID(id);
            item.itemFeatures.RemoveAll(f => f != null && f != feature &&
                (IsDefect(f) || f.identifier == PendingFeatureId || f.identifier == CertifiedFeatureId));
            if (id == null) return;
            bool exposed = feature?.IsExposed() == true;
            if (feature == null)
            {
                feature = new ItemFeature(Category) { identifier = id };
                item.AddItemFeature(feature);
            }
            feature.category = Category;
            feature.valueStage = ItemFeature.ValueStage.Final;
            feature.isDisabled = false;
            string certYes = L.T("cert_public_yes", "已认证");
            string certNo = L.T("cert_public_no", "未认证");
            if (status == Certification.Correct)
            {
                feature.isExposable = false;
                feature.isFeatureMatch = true;
                feature.SetActualDisplay(certYes).SetPublicDisplay(certYes);
                feature.SetPreExposedValueMod(0).SetValueModifier(0);
                return;
            }
            if (status == Certification.Pending)
            {
                feature.isExposable = false;
                feature.isFeatureMatch = true;
                feature.SetActualDisplay(certNo).SetPublicDisplay(certNo);
                feature.SetPreExposedValueMod(baseValueMod).SetValueModifier(baseValueMod);
                return;
            }
            feature.isExposable = true;
            string defectDisplay = status == Certification.Poor ? L.T("cert_defect_poor", "仅有图案")
                : status == Certification.WrongIsotope ? L.T("cert_defect_wrong_iso", "同位素与专利厂牌不符")
                : status == Certification.Flawed ? L.T("cert_defect_flawed", "认证记录不全")
                : L.T("cert_defect_wrong", "认证厂牌不匹配");
            feature.SetConditions(
                new ItemCondition { category = Category, identifier = SaveKeys.RegularLabel, display = certYes },
                new ItemCondition { category = Category, identifier = id, display = defectDisplay, modValue = baseValueMod });
            feature.SetExposed(preserveExposure && exposed);
        }

        private static void EnsureRecord(GameItem item)
        {
            if (item.identifier == MedicineCatalog.LoosePill)
            {
                Set(item, Origin, Source(item));
                Set(item, IssuerTag, null);
                Set(item, Isotope, null);
                Set(item, Network, null);
                return;
            }
            string source = Source(item);
            if (item.state.IsTag(Origin))
            {
                if (Field(item, Origin) != source) Set(item, Origin, source);
                return;
            }
            string company = NativeCompany(item.identifier);
            Set(item, Origin, source);
            Set(item, IssuerTag, company);
            Set(item, Isotope, company);
            Set(item, Network, company);
        }

        internal static void Factory(GameItem item)
        {
            if (!CanLoad(item)) return;
            if (!SaveManager.IsDecoding && !item.state.IsTag(Origin)) Restore(item);
        }

        internal static void Restore(GameItem item)
        {
            if (!CanLoad(item)) return;
            EnsureRecord(item);
            Sync(item, preserveExposure: true);
        }

        internal static void RefreshLabel(GameItem item)
        {
            if (CanLoad(item)) SyncPriceFeature(item, Status(item), true);
        }

        private static void Sync(GameItem item, bool preserveExposure = false)
        {
            var status = Status(item);
            bool pending = status == Certification.Pending;
            Set(item, UncertifiedTag, pending ? item.name : null);
            Set(item, CertifiedTag, pending ? null : item.name);
            if (pending)
            {
                int level = CertificationRules.ContrabandLevel(item.identifier, status);
                if (item.identifier == MedicineCatalog.LoosePill && Source(item) == MedicineOrigin.Unlicensed)
                {
                    ContrabandHelper.InitContrabandItem(item, level);
                    item.EnableManufacturer("spacer");
                }
                else
                {
                    ApplyPendingContraband(item, level);
                    item.DisableTag("manufacturer", true);
                }
            }
            else
            {
                ContrabandHelper.RemoveContrabandStatus(item);
                item.RemoveContrabandFeature();
                ApplyBrand(item, Credential(item, IssuerTag));
            }
            if (item.identifier == MedicineCatalog.LoosePill && Source(item) == MedicineOrigin.Self) item.unitValue = LicensedPillValue;
            SyncPriceFeature(item, status, preserveExposure);
            item.ValidateShapeState();
        }

        // Processing a stack can change its ID (loose pills), name, manufacturer, types and features.
        // Keep the original data until payment succeeds; a failed batch must be reversible in place.
        internal static Action Checkpoint(GameItem item)
        {
            var state = CopyTags(item.state);
            var types = new List<string>(item.itemTypes);
            var modified = CopyTags(item.modifiedState);
            var features = new List<ItemFeature>(item.itemFeatures);
            var certificate = item.FindItemFeatureByCategory(Category);
            var real = certificate?.realCondition;
            var printed = certificate?.fakeCondition;
            bool exposed = certificate?.IsExposed() == true, disabled = certificate?.isDisabled == true;
            string id = item.identifier, displayId = item.identifierName, name = item.name;
            string description = item.shortDescription, flavor = item.flavorText;
            string atlas = item.spriteAtlasPath, sprite = item.spritePath;
            bool modSprite = item.useSpriteFromMod;
            long value = item.unitValue;
            return () => {
                item.state = state;
                item.modifiedState = modified;
                item.itemTypes = types;
                item.itemFeatures.Clear();
                item.itemFeatures.AddRange(features);
                item.identifier = id;
                item.identifierName = displayId;
                item.name = name;
                item.shortDescription = description;
                item.flavorText = flavor;
                item.unitValue = value;
                item.useSpriteFromMod = modSprite;
                item.SetSprite(atlas, sprite);
                if (certificate != null)
                {
                    if (real != null && printed != null) certificate.SetConditions(printed, real);
                    certificate.SetExposed(exposed);
                    certificate.isDisabled = disabled;
                }
                item.ValidateShapeState();
            };
        }
    }
}
