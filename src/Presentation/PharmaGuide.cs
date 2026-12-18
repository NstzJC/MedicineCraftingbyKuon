using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace MedicineCraftingbyKuon
{
    internal static class PharmaGuide
    {
        private const string BookId = MedicineCatalog.GuideBook;
        private const string Template = "medicine_recipe";
        private const string Opening = "guide_opening";
        // Only compact editions need a reference to the authored sizes for the next language switch.
        private static readonly ConditionalWeakTable<PaperBookData, PaperBookData> fullSizeLayouts = new ConditionalWeakTable<PaperBookData, PaperBookData>();
        internal static void Opened(string fullId, PaperUI ui)
        {
            if (fullId == Entry.Id + ":" + BookId) Refresh(ui);
        }

        internal static void RefreshOpen() => Refresh(ModHelper.GetOpenPaper(Entry.Id, BookId));

        private static void Refresh(PaperUI ui)
        {
            if (ui?.Data == null) return;
            var source = ui.Data;
            var edition = Edition(source, ChemistUpgrades.Tier);
            if (edition == source) return;

            // Page names are stable across editions and languages. Titles are localized separately.
            string topic = source.pages.ElementAtOrDefault(ui.CurrentPage)?.name;
            ui.ReplaceData(edition);
            ui.Rebuild();
            int page = edition.pages.FindIndex(p => p.name == topic);
            if (page >= 0 && page != ui.CurrentPage) ui.FlipTo(page);
        }

        internal static PaperBookData Edition(PaperBookData source, int tier)
        {
            bool compact = !L.UsesCjkLayout;
            bool wasCompact = fullSizeLayouts.TryGetValue(source, out var layout);
            if (!wasCompact) layout = source;
            var recipes = chapters.Where(chapter => chapter.Tier <= tier)
                .Select(chapter => RecipePage(layout, chapter)).ToList();
            var existing = source.pages.SkipWhile(p => p.template != Template).ToList();
            var referenceText = ReferenceSlots(source);
            if (compact == wasCompact && referenceText.All(pair => pair.page.slots.TryGetValue(pair.slot, out var text) && text == pair.text) && existing.Count == recipes.Count && existing.Zip(recipes, SameRecipe).All(same => same)) return source;

            var edition = layout.Clone();
            foreach (var pair in referenceText)
                edition.pages.Find(p => p.name == pair.page.name).slots[pair.slot] = pair.text;
            edition.pages.RemoveAll(p => p.template == Template);
            edition.pages.AddRange(recipes);
            if (compact)
            {
                FitBodyText(edition);
                fullSizeLayouts.Add(edition, layout);
            }
            return edition;
        }

        private static void FitBodyText(PaperBookData book)
        {
            void Shrink(IEnumerable<PaperElementData> elements)
            {
                if (elements == null) return;
                foreach (var e in elements)
                {
                    if (e == null) continue;
                    if (e.style == "body" && e.fontSize > 8f) e.fontSize = 8f;
                    else if (e.id == "product_name" && e.fontSize > 12f) e.fontSize = 12f;
                }
            }
            if (book.templates != null)
                foreach (var t in book.templates) Shrink(t?.elements);
            if (book.pages != null)
                foreach (var p in book.pages.Where(p => p.template != Opening)) Shrink(p.elements);
        }

        private static bool SameRecipe(PaperPageData a, PaperPageData b) => a.name == b.name &&
            a.slots.Count == b.slots.Count && b.slots.All(kv => a.slots.TryGetValue(kv.Key, out var v) && v == kv.Value);

        private sealed class Chapter
        {
            internal readonly string Id, Key, Sprite, Title, Materials, Reaction, Forming;
            internal readonly int Tier;
            internal Chapter(string id, int tier, string key, string sprite, string title, string materials, string reaction, string forming)
            {
                (Id, Tier, Key, Sprite, Title, Materials, Reaction, Forming) =
                    (id, tier, key, sprite, title, materials, reaction, forming);
            }
        }

        private static readonly Chapter[] chapters = {
            new Chapter(MedicineCatalog.LoosePill, 2, "pill", "pill2", "噬菌霉素片",
                "梦魇帽菇糊加五倍体积的酒精，40～50℃ 萃取。分离出至少 {0} 萃取液。\n加入至少 {0} 微生物作为催化剂。",
                "在{0}保温。微生物可重复使用。",
                "分离{1}并蒸干，每 {0} 压一片。"),
            new Chapter(MedicineCatalog.Pink, 2, "oxymo", "injector_pink", "奥克西莫",
                "梦帽菇萃取液，通过梦帽菇糊加入五倍体积的酒精后在40～50℃萃取获得。\n等量的酸。",
                "{0}，温度在{1}℃以上时反应速度加快。",
                "分离奥克西莫并蒸干，在化学制剂成型机装成注射器，每支取 {0}。"),
            new Chapter(MedicineCatalog.White, 2, "naloxgone", "injector_pure_white_s", "纳洛通注射器",
                "梦帽菇萃取液和等量植物质",
                "加入至少 {4} 碱，在{0}保温约 {1} 秒。",
                "分离纳洛通并蒸干，每 {0} 成型一支。"),
            new Chapter(MedicineCatalog.Salve, 3, "salve", "salve", "南丁格尔软膏",
                "{4} {0} 份，{5} {1} 份。",
                "在{0}保温约 {1} 秒，得到 {2} 份{3}。",
                "分离{1}并蒸干，每 {0} 装一份。制成后即可出售。"),
            new Chapter(MedicineCatalog.Immunivax, 3, "immunivax", "injector_purple_large", "免疫宁",
                "{4} {0} 份，{5} {1} 份，{6} {2} 份。",
                "在{0}保温约 {1} 秒，制得{3}。",
                "分离{1}并蒸干，每 {0} 成型一支。"),
            new Chapter(MedicineCatalog.BlueBlood, 3, "blueblood", "blue_blood_bag", "一袋“蓝血”",
                "搅碎植皮罗非鱼的鱼卵或者植皮片就能得到活性凝胶糊。",
                "加入活性凝胶糊{1}倍体积的稳定剂，在{2}保温约 {4} 秒，分离出活性凝胶。与等量噬菌霉素混合，在{0}保温约 {5} 秒，得到{3}。",
                "分离{1}并蒸干，每 {0} 成型一袋“蓝血”。"),
            new Chapter(MedicineCatalog.Black, 4, "synaprest", "injector_black", "塞纳普斯",
                "{4}、{5}、{6}、{7}各 {0} 份。",
                "常温混合约 {1} 秒，得到 {2} 份{3}。",
                "分离{1}并蒸干，每 {0} 成型一支。"),
        };

        private static readonly Dictionary<string, string> reagentNames = new Dictionary<string, string> {
            [Liquids.Nightmare] = "梦魇帽菇萃取液", [Liquids.Microbe] = "微生物", [Liquids.Dream] = "梦帽菇萃取物",
            [Liquids.Acid] = "酸", [Liquids.Antibiotic] = "噬菌霉素", [Liquids.Plant] = "植物质",
            [Liquids.Caffeine] = "咖啡因", [Liquids.Methylol] = "N-羟甲基碱", [Liquids.Fanta] = "芬太", [Liquids.Immunivax] = "伊缪宁维克",
            [Liquids.Base] = "碱", [Liquids.ActiveGel] = "活性凝胶"
        };

        private static PaperPageData RecipePage(PaperBookData book, Chapter view)
        {
            var r = RecipeSpec.Find(view.Id);
            var spec = ReactionRules.For(r.Item.Drug);
            var tuning = r.Reaction;
            int Ratio(int i) => i < spec.Reagents.Count ? spec.Reagents[i].Consumed : 0;
            string Ingredient(int i)
            {
                if (i >= spec.Reagents.Count) return "";
                string id = spec.Reagents[i].Id;
                return L.T("guide_part_" + id, reagentNames[id]);
            }
            string key = "guide_r_" + view.Key;
            string ingredientName = r.IngredientName;
            string title = r.Item.Drug == Drug.Salve ? ingredientName : L.T(key + "_title", view.Title);
            string sprite = view.Sprite;
            string temperature = L.T("guide_temp_range", "{0}～{1}℃",
                tuning.MinTemperature.ToString("g", L.NumberCulture), tuning.MaxTemperature.ToString("g", L.NumberCulture));
            string materials = r.Item.Drug == Drug.Phagimycin
                ? L.T(key + "_mat", view.Materials, L.Millilitres(tuning.StartUL))
                : L.T(key + "_mat", view.Materials, Ratio(0), Ratio(1), Ratio(2), Ratio(3), Ingredient(0), Ingredient(1), Ingredient(2), Ingredient(3));
            string reaction = r.Item.Drug switch {
                Drug.Oxymo => L.T(key + "_react", view.Reaction, temperature, tuning.FastTemperature.ToString("g", L.NumberCulture)),
                Drug.BlueBlood => L.T(key + "_react", view.Reaction, temperature,
                    GelProcessing.StabilizerRatio == 2 && L.IsChinese ? "两" : GelProcessing.StabilizerRatio.ToString(L.NumberCulture),
                    L.T("guide_temp_range", "{0}～{1}℃", GelProcessing.MinTemperature, GelProcessing.MaxTemperature), ingredientName,
                    ReactionRules.BatchSeconds(GelProcessing.PercentPerTick), ReactionRules.BatchSeconds(tuning.PercentPerTick)),
                _ => L.T(key + "_react", view.Reaction, temperature,
                    tuning.PercentPerTick > 0 ? ReactionRules.BatchSeconds(tuning.PercentPerTick) : 0,
                    (spec.Yield * ReactionYieldSettings.Percent(r.Ingredient) / 100m).ToString("0.##", L.NumberCulture),
                    ingredientName, tuning.StartUL > 0 ? L.Millilitres(tuning.StartUL) : "")
            };
            string forming = L.T(key + "_form", view.Forming, L.Millilitres(r.Volume), ingredientName);
            var page = new PaperPageData
            {
                name = view.Key, template = Template,
                slots = new Dictionary<string, string>
                {
                    ["title"] = title, ["sprite"] = "items_medical/" + sprite, ["materials"] = materials,
                    ["reaction"] = reaction, ["forming"] = forming
                }
            };
            string header = sprite.StartsWith("injector_", System.StringComparison.Ordinal) ? "injector_header" : "compact_header";
            page.elements.AddRange(book.GetTemplate(header).elements.Select(e => e.Clone()));
            string issuer = BrandCertification.NativeCompany(r.Id);
            if (issuer != null)
            {
                string plate = issuer switch
                {
                    MedicineCatalog.Carmicheal => L.T("guide_plate_carmicheal", "卡迈克尔母版"),
                    MedicineCatalog.Pastel => L.T("guide_plate_pastel", "帕斯泰尔母版"),
                    MedicineCatalog.Ashvins => CompanyPlates.Name(issuer),
                    _ => CompanyPlates.CompanyName(issuer)
                };
                page.slots["certification"] = CertificationSettings.WaiveCertification
                    ? L.T("guide_cert_waived", "当前无需认证。自制药暂按完整认证处理，切回常规认证后以实际凭证为准。")
                    : r.Item.Drug switch {
                    Drug.BlueBlood => L.T("guide_cert_blueblood", "使用阿什文医疗母版进行光学防伪认证和联网等级认证即可，这种物质经不起化学辐照。"),
                    Drug.Naloxgone => L.T("guide_cert_naloxgone", "这是卡迈克尔的基础产品，仅需使用母版进行光学防伪认证。"),
                    Drug.Oxymo => L.T("guide_cert_oxymo", "这是卡迈克尔的产品，需要同时进行图案认证和同位素认证。"),
                    _ when CertificationRules.UsesOnlineRegistry(issuer) => L.T("guide_cert_with_registry", "使用{0}进行图案认证、同位素认证和联网登记。", plate),
                    _ => L.T("guide_cert_body", "使用{0}进行图案认证和同位素认证。", plate)
                };
                page.elements.AddRange(book.GetTemplate("product_certification").elements.Select(e => e.Clone()));
            }
            return page;
        }

        private static List<(PaperPageData page, string slot, string text)> ReferenceSlots(PaperBookData book)
        {
            var result = new List<(PaperPageData, string, string)>();
            var balance = Settings.Current;
            var influence = MachineModuleSettings.Current;
            var baseRatings = new CertifierRatings(balance, 0, 0, 0, influence);
            var centrifuge = Centrifuge.Ratings(0, 0, 0);
            string SeparationQuality(string id) => ChemistryRegistry.IngredientsReady ? RegisteredQuality(id) : "—";
            string RegisteredQuality(string id)
            {
                if (!Liquid.LiquidDict.TryGetValue(id, out var liquid) || liquid == null || liquid.particleSize < 0) return "—";
                return MachineReadout.Signed(System.Math.Max(0m, centrifuge.QualityNeeded(liquid.particleSize))) + L.PercentSuffix;
            }
            foreach (var page in book.pages.Where(p => p.template != Template))
            foreach (var element in page.elements)
            {
                string slot = element.slot;
                string Format(params object[] args) => L.T(slot, element.text, args);
                string Gates(string issuer) => string.Join("\n", MedicineCatalog.CertifiableMedicines.Where(m => m.Company == issuer)
                    .Select(m => "+" + baseRatings.QualityGate(m).ToString(L.NumberCulture) + L.PercentSuffix));
                string text = slot switch {
                    "carmicheal_quality" => Gates(MedicineCatalog.Carmicheal),
                    "ashvins_quality" => Gates(MedicineCatalog.Ashvins),
                    "pastel_quality" => Gates(MedicineCatalog.Pastel),
                    "guide_p1_trade" => Format(L.QuoteFraction(balance.Trade.PendingPricePercent), L.QuoteFraction(balance.Trade.AnalyzerPricePercent)),
                    "guide_p2_reg_use" => Format(ChipProgress.PointsPerCharge),
                    "guide_p3_cent_coarse" => Format(SeparationQuality(Liquids.Plant), SeparationQuality(Liquids.Impurity), SeparationQuality(Liquids.Microbe)),
                    "guide_p3_cent_fine" => Format(SeparationQuality(Liquids.ActiveGel), SeparationQuality("water"), SeparationQuality(Liquids.Antibiotic)),
                    "guide_p3_cert_use" => Format(ModuleInfluence.Required(balance.ExtractionPerformance[MedicineCatalog.Carmicheal], influence.Performance),
                        ModuleInfluence.Required(balance.ExtractionPerformance[MedicineCatalog.Ashvins], influence.Performance),
                        ModuleInfluence.Required(balance.ExtractionPerformance[MedicineCatalog.Pastel], influence.Performance)),
                    _ => null
                };
                if (text != null) result.Add((page, slot, text));
            }
            return result;
        }

    }
}
