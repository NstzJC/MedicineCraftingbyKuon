using System;
using System.Collections.Generic;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    internal enum Certification { Outside, Pending, Poor, Flawed, WrongIsotope, Wrong, Correct }

    internal static class BrandCertification
    {
        internal const string UncertifiedTag = "PE_PHARMA_UNCERTIFIED";
        internal const string CertifiedTag = "PE_PHARMA_CERTIFIED";
        internal const string FeatureId = "PE_PHARMA_BRAND_MISMATCH";
        internal const string PoorFeatureId = "PE_forged_pharma_certificate_2026_11_07";
        internal const string PendingFeatureId = "PE_PHARMA_UNCERTIFIED_PRICE";
        internal const string CertifiedFeatureId = "PE_PHARMA_CERTIFIED_LABEL";
        private const string IssuerTag = "PE_PHARMA_BRAND_STAMP";
        private const string LicensedPill = "phagimycin_pill";
        private const long LicensedPillValue = 25;
        private const string Category = "PE_PHARMA_BRAND_AUTHENTICITY";

        internal static string NativeCompany(string id)
        {
            switch (id)
            {
                case "black_injector": return CompanyPlates.Pastel;
                case "pink_injector":
                case Immunivax.NativeItemId:
                case Immunivax.ItemId:
                case PharmaCertificate.PillId:
                case LicensedPill: return CompanyPlates.Carmicheal;
                default: return null;
            }
        }

        internal const string Origin = "PE_PHARMA_ORIGIN_V2";
        internal const string Isotope = "PE_PHARMA_ISOTOPE_V2";
        internal const string Network = "PE_PHARMA_NETWORK_V2";
        internal const string Extracted = "PE_PHARMA_EXTRACTED_V2";
        internal const string FlawedFeature = "PE_PHARMA_PARTIAL_CERT";
        internal const string WrongIsotopeFeature = "PE_PHARMA_WRONG_ISOTOPE";
        private static string Field(GameItem item, string key) =>
            item.state.IsTag(key) ? item.state.dict[key].GetString() : null;
        internal static void Set(GameItem item, string key, string value)
        {
            if (string.IsNullOrEmpty(value)) item.DisableTag(key, skipValidate: true);
            else item.ModifyTag(key, t => t.Enable().SetString(value), skipValidate: true);
        }

        // A loose vanilla pill has no credentials, including before the factory/load callback.
        internal static string Credential(GameItem item, string key) =>
            item.identifier == PharmaCertificate.PillId ? null :
            item.state.IsTag(Origin) ? Field(item, key) : NativeCompany(item.identifier);
        internal static bool HasCredential(GameItem item, string key) => !string.IsNullOrEmpty(Credential(item, key));
        private static string Source(GameItem item)
        {
            string recorded = Field(item, Origin);
            if (recorded == "self" || recorded == "unlicensed") return recorded;
            if (item.identifier == PharmaCertificate.PillId || IsCounterfeitImmunivax(item)) return "unlicensed";
            return recorded ?? "original";
        }

        private static bool IsCounterfeitImmunivax(GameItem item)
        {
            if (item.identifier != Immunivax.NativeItemId) return false;
            if (item.IsTag(InsInjectorHelper.ISSUE_COLOR) || item.IsTag(InsInjectorHelper.ISSUE_LABEL)) return true;
            if (!item.IsTag(InsInjectorHelper.ISSUE_SERIAL)) return false;
            // Vanilla recalled originals use a seven-digit serial with a known three-digit prefix.
            string serial = Field(item, InsInjectorHelper.INJECTOR_SERIAL);
            return serial?.Length != 7 || !int.TryParse(serial, out int number) ||
                Array.IndexOf(InsInjectorHelper.RECALLED_PREFIX, number / 10000) < 0;
        }
        internal static bool Original(GameItem item) => Source(item) == "original";
        internal static bool CanExtract(GameItem item) => CanLoad(item) && Original(item) && !item.IsTag(Extracted);
        internal static int Gate(string id) => id == "black_injector" ? 200 :
            id == Immunivax.ItemId || id == Immunivax.NativeItemId ? 100 : id == "pink_injector" ? 50 : 0;

        internal static Certification Status(GameItem item)
        {
            string company = NativeCompany(item?.identifier);
            if (item?.state == null || company == null) return Certification.Outside;
            string print = Credential(item, IssuerTag);
            if (string.IsNullOrEmpty(print)) return Certification.Pending;
            if (print != company) return Certification.Wrong;
            string isotope = Credential(item, Isotope);
            bool hasIsotope = !string.IsNullOrEmpty(isotope);
            if (hasIsotope && isotope != company) return Certification.WrongIsotope;
            bool network = HasCredential(item, Network);
            return hasIsotope && network ? Certification.Correct : hasIsotope || network ? Certification.Flawed : Certification.Poor;
        }

        internal static bool IsDefect(ItemFeature f) => f != null &&
            (f.identifier == FeatureId || f.identifier == PoorFeatureId || f.identifier == FlawedFeature || f.identifier == WrongIsotopeFeature);
        internal static bool CanLoad(GameItem item) => item != null && item.unitCount > 0 && NativeCompany(item.identifier) != null;

        internal static void MarkOutput(GameItem item)
        {
            if (!CanLoad(item)) return;
            Set(item, Origin, "self");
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

        internal static void TakeIsotope(GameItem item)
        {
            EnsureRecord(item);
            item.EnableTag(Extracted, true);
            Set(item, Isotope, null);
            Sync(item);
        }

        internal static bool NeedsPrint(GameItem item, string company) => Credential(item, IssuerTag) != company;
        internal static void Stamp(GameItem item, string company, bool isotope, bool network)
        {
            EnsureRecord(item);
            if (item.identifier == PharmaCertificate.PillId)
                ConvertPill(item);
            if (item.identifier == Immunivax.ItemId && !item.state.IsTag("INJECTOR_SERIAL"))
                item.ModifyTag("INJECTOR_SERIAL", t => t.Enable().SetString(InsInjectorHelper.GenerateCorrectSerial()), true);
            Set(item, IssuerTag, company);
            if (isotope) Set(item, Isotope, company);
            if (network) Set(item, Network, company);
            Sync(item);
        }

        private static void ApplyPendingContraband(GameItem item)
        {
            ContrabandHelper.InitContrabandItem(item, item.identifier == "black_injector" ? 3 : 2);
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
            if (item.identifier == Immunivax.ItemId)
            {
                string display = issuer == CompanyPlates.Carmicheal ? InsInjectorHelper.CORRECT_COMPANY :
                    CompanyPlates.CompanyName(issuer);
                item.ModifyTag("INJECTOR_COMPANY", t => t.Enable().SetString(display));
            }
        }

        private static void SyncPriceFeature(GameItem item, Certification status)
        {
            string id = status == Certification.Poor ? PoorFeatureId
                : status == Certification.Wrong ? FeatureId
                : status == Certification.WrongIsotope ? WrongIsotopeFeature
                : status == Certification.Flawed ? FlawedFeature
                : status == Certification.Pending ? PendingFeatureId
                : status == Certification.Correct ? CertifiedFeatureId : null;
            var feature = id == null ? null : item.FindItemFeatureByID(id);
            item.itemFeatures.RemoveAll(f => f != null && f != feature &&
                (IsDefect(f) || f.identifier == PendingFeatureId || f.identifier == CertifiedFeatureId));
            if (id == null) return;
            if (feature == null)
            {
                feature = new ItemFeature(Category) { identifier = id };
                item.AddItemFeature(feature);
            }
            feature.valueStage = ItemFeature.ValueStage.Final;
            feature.isDisabled = false;
            string certYes = L.T("cert_public_yes", "已认证");
            string certNo = L.T("cert_public_no", "未认证");
            if (status == Certification.Correct)
            {
                feature.isExposable = false;
                feature.isFeatureMatch = true;
                feature.SetActualDisplay(certYes).SetPublicDisplay(certYes);
                return;
            }
            if (status == Certification.Pending)
            {
                feature.isExposable = false;
                feature.isFeatureMatch = true;
                feature.SetActualDisplay(certNo).SetPublicDisplay(certNo);
                feature.SetPreExposedValueMod(-50).SetValueModifier(-50);
                return;
            }
            feature.isExposable = true;
            feature.category = Category;
            string defectDisplay = status == Certification.Poor ? L.T("cert_defect_poor", "仅有图案")
                : status == Certification.WrongIsotope ? L.T("cert_defect_wrong_iso", "同位素与专利厂牌不符")
                : status == Certification.Flawed ? L.T("cert_defect_flawed", "认证记录不全")
                : L.T("cert_defect_wrong", "认证厂牌不匹配");
            feature.SetConditions(
                new ItemCondition { category = Category, identifier = "PE_pharma_label_regular", display = certYes },
                new ItemCondition { category = Category, identifier = id, display = defectDisplay, modValue = -50 });
            feature.SetExposed(false);
        }

        private static void EnsureRecord(GameItem item)
        {
            if (item.identifier == PharmaCertificate.PillId)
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
            string nativePillName = item.identifier == PharmaCertificate.PillId ? item.name : null;
            item.onLoaded += loaded => {
                if (!Entry.Enabled) return;
                // Older saves persisted the licensed display name over the native factory name.
                const string oldNameTag = "PE_PHARMA_BASE_NAME";
                if (nativePillName != null && loaded.identifier == PharmaCertificate.PillId && loaded.IsTag(oldNameTag))
                {
                    if (loaded.name == Field(loaded, oldNameTag)) loaded.name = nativePillName;
                    loaded.DisableTag(oldNameTag, true);
                }
                Restore(loaded);
            };
        }

        internal static void Restore(GameItem item)
        {
            if (!CanLoad(item)) return;
            EnsureRecord(item);
            Sync(item);
        }

        private static void Sync(GameItem item)
        {
            var status = Status(item);
            bool pending = status == Certification.Pending;
            Set(item, UncertifiedTag, pending ? item.name : null);
            Set(item, CertifiedTag, pending ? null : item.name);
            if (pending)
            {
                if (item.identifier == PharmaCertificate.PillId && Source(item) == "unlicensed")
                {
                    ContrabandHelper.InitContrabandItem(item, 2);
                    item.EnableManufacturer("spacer");
                }
                else
                {
                    ApplyPendingContraband(item);
                    item.DisableTag("manufacturer", true);
                }
            }
            else
            {
                ContrabandHelper.RemoveContrabandStatus(item);
                item.RemoveContrabandFeature();
                ApplyBrand(item, Credential(item, IssuerTag));
            }
            if (item.identifier == PharmaCertificate.PillId && Source(item) == "self") item.unitValue = LicensedPillValue;
            SyncPriceFeature(item, status);
            item.ValidateShapeState();
        }

        private static string CertificationLabel(GameItem item)
        {
            string company = NativeCompany(item?.identifier);
            string isotopeCompany = Credential(item, Isotope);
            bool validIsotope = !string.IsNullOrEmpty(isotopeCompany) && isotopeCompany == company;
            bool network = HasCredential(item, Network);
            if (validIsotope && network) return L.T("cert_label_full", "完整认证");
            if (validIsotope) return L.T("cert_label_isotope", "同位素认证");
            if (network) return L.T("cert_label_network", "联网认证");
            return HasCredential(item, IssuerTag) ? L.T("cert_label_stamp", "图案认证") : L.T("cert_label_pending", "未认证");
        }

        internal static void Tooltip(RichTextBuilder builder, GameItem item)
        {
            if (!Entry.Enabled || builder == null || item == null) return;
            if (item.identifier == CertificationSupplies.ChipId)
            {
                CertificationSupplies.AddChipTooltip(builder, item);
                return;
            }
            if (!CanLoad(item)) return;
            string label = CertificationLabel(item);
            bool isPendingLabel = label == L.T("cert_label_pending", "未认证");
            builder.AddLine(L.T("cert_tip_status", "认证状态：{0}", label), color: isPendingLabel ? RenderHandler.ColorPalette.LightOrange : RenderHandler.ColorPalette.LightTurquoise);
            string isotopeCompany = Credential(item, Isotope);
            if (!string.IsNullOrEmpty(isotopeCompany))
            {
                bool matches = isotopeCompany == NativeCompany(item.identifier);
                string issuerName = CompanyPlates.CompanyName(isotopeCompany);
                builder.AddLine(matches
                        ? L.T("cert_tip_iso_match", "同位素：{0}", issuerName)
                        : L.T("cert_tip_iso_mismatch", "同位素：{0}（与专利厂牌不符）", issuerName),
                    color: matches ? RenderHandler.ColorPalette.LightTurquoise : RenderHandler.ColorPalette.LightOrange);
            }
            if (!isPendingLabel && !HasCredential(item, IssuerTag))
                builder.AddLine(L.T("cert_tip_missing_stamp", "包装：缺少厂标"), color: RenderHandler.ColorPalette.LightOrange);
            bool original = Original(item);
            builder.AddLine(original
                ? L.T("cert_tip_origin_factory", "来源：原厂")
                : L.T("cert_tip_origin_nonfactory", "来源：非原厂"), color: RenderHandler.ColorPalette.VeryLightCyan);
            if (!original)
                builder.AddLine(L.T("cert_tip_extract_none", "不可提取标志性同位素"), color: RenderHandler.ColorPalette.LightGray);
            else if (item.IsTag(Extracted))
                builder.AddLine(L.T("cert_tip_extract_done", "已提取标志性同位素"), color: RenderHandler.ColorPalette.LightGray);
            else
                builder.AddLine(L.T("cert_tip_extract_ready", "未提取标志性同位素"), color: RenderHandler.ColorPalette.LightGreen);
        }
        private static bool Trade(StoreClient buyer, GameItem item) => buyer != null &&
            (buyer.IsClientBuying() || buyer.clientIntent == StoreClient.ClientIntent.BARTER) && GeneralHelper.IsItemOwned(item);

        internal static bool UpperRefuses(StoreClient buyer, GameItem item)
        {
            if (buyer?.clientFaction != "FACTION_UPPER_LEVEL" || !Trade(buyer, item)) return false;
            var status = Status(item);
            return status == Certification.Pending;
        }

        private static bool LowerBuysUncertified(StoreClient buyer, GameItem item) =>
            Status(item) == Certification.Pending && Trade(buyer, item) && !buyer.isSecurity && (buyer.clientFaction == "FACTION_LOWER_LEVEL" || (buyer.CanExposeChem && buyer.clientFaction != "FACTION_UPPER_LEVEL"));

        internal static bool IsContrabandForBuyer(GameItem item, StoreClient buyer) =>
            ContrabandHelper.IsContraband(item) && !(Entry.Enabled && LowerBuysUncertified(buyer, item));

        internal static List<string> TypesForBuyer(GameItem item, StoreClient buyer)
        {
            var types = item.GetGameItemType();
            if (Entry.Enabled && buyer.clientBlackTagList.Contains("CONTRABAND") && LowerBuysUncertified(buyer, item))
                return types.FindAll(type => type != "CONTRABAND");
            return types;
        }

        internal static bool HasOrderAlias(StoreClient buyer, GameItem item)
        {
            var status = Status(item);
            if (status == Certification.Outside) return false;
            bool lower = LowerBuysUncertified(buyer, item);
            if (lower && buyer.clientBuyingTagList.Contains("ALL_TYPE_EXCEPT_CONTRABAND")) return true;
            if (status == Certification.Pending && !lower) return false;
            if (item.identifier == Immunivax.ItemId) return buyer.clientBuyingIdList.Contains(Immunivax.NativeItemId);
            return item.identifier == PharmaCertificate.PillId && buyer.clientBuyingIdList.Contains(LicensedPill) &&
                !buyer.clientBlackIdList.Contains(LicensedPill);
        }

        internal static bool CanStack(GameItem a, GameItem b)
        {
            var status = Status(a);
            if (status != Status(b)) return false;
            if (status == Certification.Outside) return true;
            if (a.identifier != b.identifier || Source(a) != Source(b) || a.IsTag(Extracted) != b.IsTag(Extracted) || NeedsPrint(a, Credential(b, IssuerTag)) || Credential(a, Network) != Credential(b, Network) || Credential(a, Isotope) != Credential(b, Isotope)) return false;
            foreach (var liquid in Liquid.Liquids)
                if (a.GetTagReadonly(liquid.currentPart).GetInt() != b.GetTagReadonly(liquid.currentPart).GetInt()) return false;
            var left = ChemicalProductHelper.GetChemicalFeature(a);
            var right = ChemicalProductHelper.GetChemicalFeature(b);
            return left?.IsExposed() == right?.IsExposed() && left?.isDisabled == right?.isDisabled &&
                left?.realCondition?.identifier == right?.realCondition?.identifier &&
                left?.fakeCondition?.identifier == right?.fakeCondition?.identifier;
        }

        // Vanilla TagSystem.Clone copies the dictionary but shares its mutable TagState values.
        private static TagSystem CopyTags(TagSystem source)
        {
            var copy = new TagSystem();
            foreach (var pair in source.dict) copy.dict.Add(pair.Key, pair.Value.Clone());
            return copy;
        }

        // Processing a stack can change its ID (loose pills), name, manufacturer, types and features.
        // Keep the original data until payment succeeds; a failed batch must be reversible in place.
        internal static Action Checkpoint(GameItem item)
        {
            var state = CopyTags(item.state);
            var types = new List<string>(item.itemTypes);
            var features = item.itemFeatures.FindAll(f => f != null &&
                !IsDefect(f) && f.identifier != PendingFeatureId && f.identifier != CertifiedFeatureId);
            string id = item.identifier, displayId = item.identifierName, name = item.name;
            string description = item.shortDescription, flavor = item.flavorText;
            string atlas = item.spriteAtlasPath, sprite = item.spritePath;
            bool modSprite = item.useSpriteFromMod;
            long value = item.unitValue;
            return () => {
                item.state = state;
                item.modifiedState = CopyTags(state);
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
                item.spriteAtlasPath = atlas;
                item.spritePath = sprite;
                SyncPriceFeature(item, Status(item));
                item.ValidateShapeState();
            };
        }

        internal static void Split(GameItem source, GameItem part)
        {
            if (!Entry.Enabled || part == null || Status(source) == Certification.Outside) return;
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
            Restore(part);
        }
    }

    [HarmonyPatch(typeof(DirectoryMaster), nameof(DirectoryMaster.Item), new[] { typeof(string), typeof(bool) })]
    internal static class OriginalMedicineFactory
    {
        private static void Postfix(GameItem __result) { if (Entry.Enabled) BrandCertification.Factory(__result); }
    }

    // The vanilla factory applies the counterfeit variant after DirectoryMaster.Item has initialized the dose.
    [HarmonyPatch(typeof(InsInjectorHelper), nameof(InsInjectorHelper.SetCounterfeit))]
    internal static class CounterfeitImmunivaxOrigin
    {
        private static void Postfix(GameItem gameItem)
        {
            if (Entry.Enabled && gameItem.identifier == Immunivax.NativeItemId)
                BrandCertification.Set(gameItem, BrandCertification.Origin, "unlicensed");
        }
    }

    [HarmonyPatch(typeof(ContrabandHelper), nameof(ContrabandHelper.ApplyContrabandFeature))]
    internal static class UncertifiedPrice
    {
        // Keep the legal status for inspections. Its black-market premium would offset the half-price sale.
        private static bool Prefix(GameItem gameItem) => !Entry.Enabled || BrandCertification.Status(gameItem) != Certification.Pending ||
            (gameItem.identifier == PharmaCertificate.PillId && gameItem.GetTagReadonly(BrandCertification.Origin).GetString() != "self");
    }
}
