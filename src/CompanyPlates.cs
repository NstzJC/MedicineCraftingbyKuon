namespace MedicineCraftingbyKuon
{
    internal static class CompanyPlates
    {
        internal const string CarmichealPlate = PharmaCertificate.DocumentId;
        internal const string PastelPlate = MedicineCatalog.PastelPlate;
        internal const string Carmicheal = MedicineCatalog.Carmicheal;
        internal const string Pastel = MedicineCatalog.Pastel;
        private const int PlateCells = 3;
        private const int PlatePixels = PlateCells * 16;
        private static string PlateDescription => L.T("plate_desc", "<size=100%>装入药品认证机，为整批药品加盖厂标。</size>\n<size=100%>母版可重复使用。</size>");

        internal static string Company(GameItem plate)
        {
            if (plate == null || plate.unitCount <= 0) return null;
            string builtInIssuer = CompanyForId(plate.identifier);
            if (builtInIssuer == null && !plate.IsTag(PharmaCertificate.DocumentTag)) return null;
            string issuer = plate.IsTag("manufacturer") ? plate.GetTagReadonly("manufacturer").GetString() : null;
            return string.IsNullOrWhiteSpace(issuer) ? builtInIssuer : issuer;
        }

        internal static string CompanyName(string issuer, GameItem plate = null)
        {
            if (issuer == null) return L.T("none", "无");
            string supplied = plate?.IsTag(SaveKeys.CompanyName) == true ? plate.GetTagReadonly(SaveKeys.CompanyName).GetString() : null;
            if (!string.IsNullOrWhiteSpace(supplied)) return supplied;
            string fallback = issuer == Carmicheal ? L.T("company_carmicheal", "卡迈克尔制药")
                : issuer == Pastel ? L.T("company_pastel", "帕斯泰尔公司") : issuer;
            return LocHelper.GetLocalizedOrDefault("ClientName", "corpo_name_" + issuer, fallback);
        }

        private static string CompanyForId(string id) =>
            System.Linq.Enumerable.FirstOrDefault(MedicineCatalog.Issuers, issuer => issuer.Plate == id).Id;

        internal static string Name(string company) =>
            company == Carmicheal ? L.T("plate_carmicheal_name", "卡迈克尔制药认证母版")
            : L.T("plate_pastel_name", "帕斯泰尔公司认证母版");

        private static string SpriteKey(string company) =>
            company == Carmicheal ? "pe_master_carmicheal_c" : "pe_master_pastel_d";

        internal static GameItem Create(string company)
        {
            var item = ItemDirectory.CreateEmptyItem(company == Carmicheal ? CarmichealPlate : PastelPlate);
            item.SetGameItemType(TypeHelper.TOOL);
            CertificationSupplies.SetContraband(item, 3);
            if (!SaveManager.IsDecoding) Appearance(item, company);
            item.unitValue = Price(company);
            item.EnableTag("NOT_FOR_RESALE");
            item.EnableTag("IMPORTANT_TAG");
            item.mayStackItemFunc = (_, __) => false;
            item.ModifyTag(PharmaCertificate.DocumentTag, t => t.Enable().SetBool(true));
            item.EnableManufacturer(company);
            item.SetShape(new GridShapeBuilder().SetDataFill(PlateCells, PlateCells));
            ModHelper.SetSource(item, Entry.Id, Entry.DisplayName);
            return item;
        }

        internal static void Appearance(GameItem item, string company)
        {
            item.name = Name(company);
            item.shortDescription = PlateDescription;
            item.useSpriteFromMod = true;
            item.SetSprite(Entry.Id, SpriteKey(company));
        }

        // Unity UI uses rect.width / pixelsPerUnit for both the item and the drag image.
        // Keep the approved artwork legible at enlarged UI scales with the original inventory footprint.
        internal static void SizeSprites(LoadedMod mod)
        {
            if (mod == null) return;
            SizeSprite(mod, "pe_master_carmicheal_c");
            SizeSprite(mod, "pe_master_pastel_d");
        }

        private static void SizeSprite(LoadedMod mod, string key)
        {
            if (!mod.Sprites.TryGetValue(key, out var original) || original == null) return;
            var rect = original.rect;
            float density = 100f * rect.width / PlatePixels;
            if (original.pixelsPerUnit == density) return;
            var icon = UnityEngine.Sprite.Create(original.texture, rect, new UnityEngine.Vector2(.5f, .5f),
                density, 0, UnityEngine.SpriteMeshType.FullRect);
            icon.name = key;
            mod.Sprites[key] = icon;
            UnityEngine.Object.Destroy(original);
        }

        private static int Price(string company) => company == Carmicheal ? Settings.Current.Prices.CarmichealPlatePrice : Settings.Current.Prices.PastelPlatePrice;

    }

    internal static class BrandConfrontation
    {
        internal static bool Prefix(ItemFeature __instance, ref Dialogue __result)
        {
            if (!Entry.Enabled || !BrandCertification.IsDefect(__instance)) return true;
            __result = new Dialogue();
            var buyer = PlayerStore.HasInstance ? PlayerStore.Instance.currentClientInstance?.GetClientBlueprint() : null;
            var verdict = TradeAdapter.Verdict(DrugSnapshot.FromFeature(__instance.identifier), TradeAdapter.Buyer(buyer));
            string defect = verdict.Status switch {
                Certification.Poor => L.T("confront_poor", "只有图案，这批药的认证有问题。"),
                Certification.WrongIsotope => L.T("confront_wrong_iso", "分析仪测出同位素与专利厂牌不符。"),
                Certification.Flawed => L.T("confront_flawed", "分析仪显示认证记录不全。"),
                _ => L.T("confront_wrong", "这家厂不生产这种药。")
            };
            string decision = verdict.Intent switch {
                ConfrontationIntent.Refuse => L.T("confront_dec_upper", "这批药我不收。"),
                ConfrontationIntent.AnalyzerPrice => L.T("confront_dec_chem", "我最多按{0}的无证价收。", L.QuoteFraction(Settings.Current.Trade.AnalyzerPricePercent)),
                ConfrontationIntent.UnlicensedPrice => L.T("confront_dec_lower", "我只出无证药的价。"),
                _ => ""
            };
            __result.SetText("CLIENT", defect + decision);
            return false;
        }
    }

    internal static class SplitCertifiedBatch
    {
        private static void Postfix(GameItem __instance, GameItem __result)
        {
            if (Entry.Enabled) BrandCertification.Split(__instance, __result);
        }
    }
}
