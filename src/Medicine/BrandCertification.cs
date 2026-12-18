using System;
using System.Collections.Generic;
using static MedicineCraftingbyKuon.MedicineItemAdapter;

namespace MedicineCraftingbyKuon
{
    internal static class BrandCertification
    {
        private static long LicensedPillValue => Settings.Current.Prices.LicensedPillValue;

        internal static string NativeCompany(string id) => MedicineCatalog.TryGetItem(id, out var item) ? item.Company : null;

        internal static string Source(GameItem item)
        {
            string recorded = Field(item, SaveKeys.Origin);
            if (recorded == MedicineOrigin.Self || recorded == MedicineOrigin.Unlicensed) return recorded;
            if (item.identifier == MedicineCatalog.LoosePill || IsCounterfeitImmunivax(item)) return MedicineOrigin.Unlicensed;
            return recorded ?? MedicineOrigin.Original;
        }

        internal static bool IsCounterfeitImmunivax(GameItem item)
        {
            if (item.identifier != MedicineCatalog.Immunivax) return false;
            if (item.IsTag(InsInjectorHelper.ISSUE_COLOR) || item.IsTag(InsInjectorHelper.ISSUE_LABEL)) return true;
            if (!item.IsTag(InsInjectorHelper.ISSUE_SERIAL)) return false;
            // Vanilla recalled originals use a seven-digit serial with a known three-digit prefix.
            string serial = Field(item, InsInjectorHelper.INJECTOR_SERIAL);
            return serial?.Length != 7 || !int.TryParse(serial, out int number) ||
                Array.IndexOf(InsInjectorHelper.RECALLED_PREFIX, number / 10000) < 0;
        }
        internal static bool Original(GameItem item) => Source(item) == MedicineOrigin.Original;
        internal static bool CanExtract(GameItem item) => CanLoad(item) && CertificationRules.CanCarryIsotope(item.identifier) &&
            Original(item) && !item.IsTag(SaveKeys.Extracted);
        internal static int Gate(string id) => MedicineCatalog.TryGetItem(id, out var item) ? Settings.Current.Drugs[item.Drug].CertificationQuality : 0;
        // Only the effective grade changes. Never write the waiver into a dose's credentials.
        internal static bool IsWaived(GameItem item) => CertificationSettings.WaiveCertification &&
            item?.state != null && Field(item, SaveKeys.Origin) == MedicineOrigin.Self && NativeCompany(item.identifier) != null;
        internal static Certification Status(GameItem item) => IsWaived(item)
            ? Certification.Correct : CertificationRules.Status(ReadCredentials(item));

        internal static bool IsDefect(ItemFeature feature) => feature != null &&
            CertificationRules.FeatureGrade(feature.identifier) is Certification.Wrong or Certification.WrongIsotope or Certification.Flawed or Certification.Poor;
        internal static bool CanLoad(GameItem item) => item != null && item.unitCount > 0 && NativeCompany(item.identifier) != null;
        internal static bool IsManagedMedicine(GameItem item) =>
            MedicineCatalog.TryGetItem(item?.identifier, out _);

        internal static void MarkOutput(GameItem item)
        {
            if (!CanLoad(item)) return;
            Set(item, SaveKeys.Origin, MedicineOrigin.Self);
            if (item.identifier == MedicineCatalog.Immunivax) Immunivax.MarkCrafted(item);
            Set(item, SaveKeys.Stamp, null);
            Set(item, SaveKeys.Isotope, null);
            Set(item, SaveKeys.Network, null);
            item.DisableTag(SaveKeys.Extracted, true);
            Sync(item);
        }

        internal static void RemovePrint(GameItem item)
        {
            EnsureRecord(item);
            Set(item, SaveKeys.Stamp, null);
            Sync(item);
        }

        internal static void TakeIsotope(GameItem item, bool preserveIsotope)
        {
            EnsureRecord(item);
            item.EnableTag(SaveKeys.Extracted, true);
            if (!preserveIsotope) Set(item, SaveKeys.Isotope, null);
            Sync(item);
        }

        internal static void Stamp(GameItem item, string company, bool isotope, bool network)
        {
            EnsureRecord(item);
            if (item.identifier == MedicineCatalog.LoosePill)
            {
                PrepareLoosePill(item);
                ConvertPill(item);
            }
            if (Immunivax.IsCrafted(item) && !item.state.IsTag("INJECTOR_SERIAL"))
                item.ModifyTag("INJECTOR_SERIAL", t => t.Enable().SetString(InsInjectorHelper.GenerateCorrectSerial()), true);
            Set(item, SaveKeys.Stamp, company);
            if (isotope && CertificationRules.CanCarryIsotope(item.identifier)) Set(item, SaveKeys.Isotope, company);
            if (network) Set(item, SaveKeys.Network, company);
            Sync(item);
        }

        // Both real and temporary certification must account for the vanilla loose-pill restriction.
        private static void PrepareLoosePill(GameItem item)
        {
            CertificationContraband.Project(item, CertificationRules.ContrabandLevel(item.identifier, Certification.Pending));
            CertificationContraband.RemoveLoosePillPremium(item);
        }

        private static void ConvertPill(GameItem item)
        {
            item.identifier = MedicineCatalog.LicensedPill;
            item.identifierName = TagSystem.StringToDisplayString(MedicineCatalog.LicensedPill);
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
                string display = issuer == MedicineCatalog.Carmicheal ? InsInjectorHelper.CORRECT_COMPANY :
                    CompanyPlates.CompanyName(issuer);
                item.ModifyTag("INJECTOR_COMPANY", t => t.Enable().SetString(display));
            }
        }

        private static void SyncPriceFeature(GameItem item, Certification status, bool preserveExposure = false)
        {
            int baseValueMod = Settings.Current.Trade.PendingValueMod;
            string id = CertificationRules.FeatureId(status);
            var feature = id == null ? null : item.itemFeatures.Find(f => f?.category == SaveKeys.FeatureCategory && f.identifier == id);
            item.itemFeatures.RemoveAll(f => f?.category == SaveKeys.FeatureCategory && f != feature &&
                (IsDefect(f) || f.identifier == SaveKeys.PendingFeature || f.identifier == SaveKeys.CertifiedFeature));
            if (id == null) return;
            bool keepInspection = preserveExposure && feature != null;
            if (feature == null)
            {
                feature = new ItemFeature(SaveKeys.FeatureCategory) { identifier = id };
                item.AddItemFeature(feature);
            }
            feature.category = SaveKeys.FeatureCategory;
            feature.valueStage = ItemFeature.ValueStage.Final;
            if (!keepInspection) feature.isDisabled = false;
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
            if (keepInspection && feature.useCondition && feature.fakeCondition != null && feature.realCondition != null)
            {
                // The printer or another mod may own a different label/action. Refresh only
                // the text and balance values for conditions this projection recognizes.
                if (feature.fakeCondition.category == SaveKeys.FeatureCategory && feature.fakeCondition.identifier == SaveKeys.RegularLabel)
                    feature.fakeCondition.display = certYes;
                if (feature.realCondition.category == SaveKeys.FeatureCategory && feature.realCondition.identifier == id)
                {
                    feature.realCondition.display = defectDisplay;
                    feature.realCondition.modValue = baseValueMod;
                }
                return;
            }
            feature.SetConditions(
                new ItemCondition { category = SaveKeys.FeatureCategory, identifier = SaveKeys.RegularLabel, display = certYes },
                new ItemCondition { category = SaveKeys.FeatureCategory, identifier = id, display = defectDisplay, modValue = baseValueMod });
            if (!keepInspection) feature.SetExposed(false);
        }

        private static void EnsureRecord(GameItem item)
        {
            if (item.identifier == MedicineCatalog.LoosePill)
            {
                Set(item, SaveKeys.Origin, Source(item));
                Set(item, SaveKeys.Stamp, null);
                Set(item, SaveKeys.Isotope, null);
                Set(item, SaveKeys.Network, null);
                return;
            }
            string source = Source(item);
            if (item.state.IsTag(SaveKeys.Origin))
            {
                if (Field(item, SaveKeys.Origin) != source) Set(item, SaveKeys.Origin, source);
                return;
            }
            string company = NativeCompany(item.identifier);
            Set(item, SaveKeys.Origin, source);
            Set(item, SaveKeys.Stamp, company);
            if (CertificationRules.CanCarryIsotope(item.identifier)) Set(item, SaveKeys.Isotope, company);
            Set(item, SaveKeys.Network, company);
        }

        internal static void Factory(GameItem item)
        {
            if (!CanLoad(item)) return;
            if (!SaveManager.IsDecoding && !item.state.IsTag(SaveKeys.Origin)) Restore(item);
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
            if (status == Certification.Pending)
            {
                int level = CertificationRules.ContrabandLevel(item.identifier, status);
                CertificationContraband.Project(item, level);
                if (item.identifier == MedicineCatalog.LoosePill && Source(item) == MedicineOrigin.Unlicensed)
                {
                    item.EnableManufacturer("spacer");
                }
                else
                {
                    if (item.identifier == MedicineCatalog.LoosePill) CertificationContraband.RemoveLoosePillPremium(item);
                    item.DisableTag("manufacturer", true);
                }
            }
            else
            {
                bool waived = IsWaived(item);
                if (waived && item.identifier == MedicineCatalog.LoosePill) PrepareLoosePill(item);
                CertificationContraband.Release(item);
                if (waived) item.EnableManufacturer(NativeCompany(item.identifier));
                else ApplyBrand(item, Credential(item, SaveKeys.Stamp));
            }
            if (item.identifier == MedicineCatalog.LoosePill && Source(item) == MedicineOrigin.Self)
            {
                item.unitValue = LicensedPillValue;
                // Keep the loose ID so a later switch cannot grant a permanent licence.
                bool showLicensed = status == Certification.Correct;
                if (!item.IsTag("CUSTOM_NAME_TAG") && (showLicensed || item.FindItemFeatureByID(SaveKeys.CertifiedFeature) != null))
                    item.name = LocHelper.GetLocalizedItem(showLicensed ? "item_phagimycin_pill_name" : "item_unlicensed_phagimycin_pill_name");
            }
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
            var certificate = item.FindItemFeatureByCategory(SaveKeys.FeatureCategory);
            var real = certificate?.realCondition;
            var printed = certificate?.fakeCondition;
            bool exposed = certificate?.IsExposed() == true, disabled = certificate?.isDisabled == true;
            bool usesConditions = certificate?.useCondition == true;
            string id = item.identifier, displayId = item.identifierName, name = item.name;
            string description = item.shortDescription, flavor = item.flavorText;
            string atlas = item.spriteAtlasPath, sprite = item.spritePath;
            bool modSprite = item.useSpriteFromMod;
            long value = item.unitValue;
            return () => {
                item.state = state;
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
                    certificate.useCondition = false;
                    certificate.SetExposed(exposed);
                    certificate.useCondition = usesConditions;
                    certificate.isDisabled = disabled;
                }
                item.ValidateShapeState();
                item.modifiedState = modified;
            };
        }
    }
}
