using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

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
        private static string Field(GameItem item, string key) =>
            item.state.IsTag(key) ? item.state.dict[key].GetString() : null;
        internal static void Set(GameItem item, string key, string value)
        {
            if (string.IsNullOrEmpty(value)) item.DisableTag(key, skipValidate: true);
            else item.ModifyTag(key, t => t.Enable().SetString(value), skipValidate: true);
        }

        // A loose vanilla pill has no credentials, including before the factory/load callback.
        internal static string Credential(GameItem item, string key) =>
            TradeRules.Credential(item.identifier, item.state.IsTag(Origin), Field(item, key));
        internal static bool HasCredential(GameItem item, string key) => !string.IsNullOrEmpty(Credential(item, key));
        private static string Source(GameItem item)
        {
            string recorded = Field(item, Origin);
            if (recorded == MedicineOrigin.Self || recorded == MedicineOrigin.Unlicensed) return recorded;
            if (item.identifier == PharmaCertificate.PillId || IsCounterfeitImmunivax(item)) return MedicineOrigin.Unlicensed;
            return recorded ?? MedicineOrigin.Original;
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
        internal static bool Original(GameItem item) => Source(item) == MedicineOrigin.Original;
        internal static bool CanExtract(GameItem item) => CanLoad(item) && Original(item) && !item.IsTag(Extracted);
        internal static int Gate(string id) => MedicineCatalog.TryGetItem(id, out var item) ? Settings.Current.Drugs[item.Drug].CertificationQuality : 0;
        internal static Certification Status(GameItem item) => TradeRules.Status(TradeAdapter.Item(item));

        internal static bool IsDefect(ItemFeature feature) => feature != null &&
            TradeRules.FeatureGrade(feature.identifier) is Certification.Wrong or Certification.WrongIsotope or Certification.Flawed or Certification.Poor;
        internal static bool CanLoad(GameItem item) => item != null && item.unitCount > 0 && NativeCompany(item.identifier) != null;
        internal static bool IsManagedMedicine(GameItem item) =>
            MedicineCatalog.TryGetItem(item?.identifier, out _);

        internal static void MarkOutput(GameItem item)
        {
            if (!CanLoad(item)) return;
            Set(item, Origin, MedicineOrigin.Self);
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
            if (item.identifier == PharmaCertificate.PillId)
                ConvertPill(item);
            if (item.identifier == Immunivax.ItemId && !item.state.IsTag("INJECTOR_SERIAL"))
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
            if (item.identifier == Immunivax.ItemId)
            {
                string display = issuer == CompanyPlates.Carmicheal ? InsInjectorHelper.CORRECT_COMPANY :
                    CompanyPlates.CompanyName(issuer);
                item.ModifyTag("INJECTOR_COMPANY", t => t.Enable().SetString(display));
            }
        }

        private static void SyncPriceFeature(GameItem item, TradeVerdict verdict)
        {
            var status = verdict.Status;
            string id = TradeRules.FeatureId(status);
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
                feature.SetPreExposedValueMod(verdict.BaseValueMod).SetValueModifier(verdict.BaseValueMod);
                return;
            }
            feature.isExposable = true;
            feature.category = Category;
            string defectDisplay = status == Certification.Poor ? L.T("cert_defect_poor", "仅有图案")
                : status == Certification.WrongIsotope ? L.T("cert_defect_wrong_iso", "同位素与专利厂牌不符")
                : status == Certification.Flawed ? L.T("cert_defect_flawed", "认证记录不全")
                : L.T("cert_defect_wrong", "认证厂牌不匹配");
            feature.SetConditions(
                new ItemCondition { category = Category, identifier = SaveKeys.RegularLabel, display = certYes },
                new ItemCondition { category = Category, identifier = id, display = defectDisplay, modValue = verdict.BaseValueMod });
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
                const string oldNameTag = SaveKeys.BaseName;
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
            var verdict = TradeAdapter.Verdict(TradeAdapter.Item(item));
            var status = verdict.Status;
            bool pending = status == Certification.Pending;
            Set(item, UncertifiedTag, pending ? item.name : null);
            Set(item, CertifiedTag, pending ? null : item.name);
            if (pending)
            {
                if (item.identifier == PharmaCertificate.PillId && Source(item) == MedicineOrigin.Unlicensed)
                {
                    ContrabandHelper.InitContrabandItem(item, verdict.ContrabandLevel);
                    item.EnableManufacturer("spacer");
                }
                else
                {
                    ApplyPendingContraband(item, verdict.ContrabandLevel);
                    item.DisableTag("manufacturer", true);
                }
            }
            else
            {
                ContrabandHelper.RemoveContrabandStatus(item);
                item.RemoveContrabandFeature();
                ApplyBrand(item, Credential(item, IssuerTag));
            }
            if (item.identifier == PharmaCertificate.PillId && Source(item) == MedicineOrigin.Self) item.unitValue = LicensedPillValue;
            SyncPriceFeature(item, verdict);
            item.ValidateShapeState();
        }

        private static string CertificationLabel(GameItem item, Certification status)
        {
            string isotope = Credential(item, Isotope);
            bool hasIsotope = !string.IsNullOrEmpty(isotope);
            bool wrongIsotope = hasIsotope && isotope != NativeCompany(item.identifier);
            switch (status)
            {
                case Certification.Correct: return L.T("cert_label_full", "完整认证");
                case Certification.Flawed: return hasIsotope ? L.T("cert_label_isotope", "同位素认证") : L.T("cert_label_network", "联网认证");
                case Certification.Poor: return L.T("cert_label_stamp", "仅有厂标");
                case Certification.WrongIsotope: return L.T("cert_label_wrong_iso", "同位素不符");
                case Certification.Wrong:
                    string stamp = L.T("cert_label_wrong_stamp", "厂标不符");
                    return wrongIsotope ? stamp + L.T("list_sep", "、") + L.T("cert_label_wrong_iso", "同位素不符") : stamp;
                case Certification.Pending:
                    var records = new List<string>(2);
                    if (hasIsotope)
                        records.Add(wrongIsotope ? L.T("cert_label_wrong_iso", "同位素不符") : L.T("cert_record_isotope", "本厂同位素"));
                    if (HasCredential(item, Network)) records.Add(L.T("cert_record_network", "已联网"));
                    return records.Count == 0 ? L.T("cert_label_pending", "未认证")
                        : L.T("cert_label_missing_stamp", "缺少厂标（{0}）", string.Join(L.T("list_sep", "、"), records));
                default: throw new ArgumentOutOfRangeException(nameof(status));
            }
        }

        internal static void Tooltip(RichTextBuilder builder, GameItem item)
        {
            if (!Entry.Enabled || builder == null || item == null || item.unitCount <= 0) return;
            var status = Status(item);
            if (status == Certification.Outside) return;
            bool warning = status == Certification.Pending || status == Certification.Wrong || status == Certification.WrongIsotope;
            builder.AddLine(L.T("cert_tip_status", "当前认证状态：{0}", CertificationLabel(item, status)),
                color: warning ? RenderHandler.ColorPalette.LightOrange : RenderHandler.ColorPalette.LightTurquoise);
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
            if (CanLoad(a) && (Source(a) != Source(b) ||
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
                item.SetSprite(atlas, sprite);
                SyncPriceFeature(item, TradeAdapter.Verdict(TradeAdapter.Item(item)));
                item.ValidateShapeState();
            };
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

    internal static class MedicineTooltipHeader
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            int builder = original.GetMethodBody().LocalVariables.Single(v => v.LocalType == typeof(RichTextBuilder)).LocalIndex;
            var display = AccessTools.Method(typeof(GameItem), nameof(GameItem.DisplayManufacturer));
            var matcher = new CodeMatcher(instructions)
                .MatchStartForward(new CodeMatch(i => i.Calls(display)))
                .ThrowIfInvalid("Missing native tooltip manufacturer display")
                .Advance(1);
            // Unbranded items branch directly here. Both paths must finish the native header first.
            var loadBuilder = CodeInstruction.LoadLocal(builder).MoveLabelsFrom(matcher.Instruction);
            return matcher.Insert(loadBuilder, CodeInstruction.LoadArgument(0),
                CodeInstruction.Call(typeof(BrandCertification), nameof(BrandCertification.Tooltip))).InstructionEnumeration();
        }
    }

    internal static class OriginalMedicineFactory
    {
        private static void Postfix(GameItem __result) { if (Entry.Enabled && !MedicineBuyer.CreatingReference) BrandCertification.Factory(__result); }
    }

    // The vanilla factory applies the counterfeit variant after DirectoryMaster.Item has initialized the dose.
    internal static class CounterfeitImmunivaxOrigin
    {
        private static void Postfix(GameItem gameItem)
        {
            if (Entry.Enabled && gameItem.identifier == Immunivax.NativeItemId)
                BrandCertification.Set(gameItem, BrandCertification.Origin, MedicineOrigin.Unlicensed);
        }
    }

    internal static class UncertifiedPrice
    {
        // Keep the legal status for inspections. Its black-market premium would offset the half-price sale.
        private static bool Prefix(GameItem gameItem) => !Entry.Enabled || BrandCertification.Status(gameItem) != Certification.Pending ||
            (gameItem.identifier == PharmaCertificate.PillId && gameItem.GetTagReadonly(BrandCertification.Origin).GetString() != MedicineOrigin.Self);
    }
}
