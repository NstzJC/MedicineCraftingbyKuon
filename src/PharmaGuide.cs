using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal static class PharmaGuide
    {
        private const string BookId = "certification_guide";
        internal const string ItemId = Entry.Id + "_" + BookId;
        private const string Template = "medicine_recipe";
        internal static bool HasGuide(IEnumerable<GameItem> items) => items.Any(item => item?.identifier == ItemId);

        internal static bool ShouldStock(int tier, IEnumerable<GameItem> owned, IEnumerable<GameItem> counter) =>
            tier >= 2 && !HasGuide(owned) && !HasGuide(counter);

        internal static void Opened(string fullId, PaperUI ui)
        {
            if (fullId == Entry.Id + ":" + BookId) Refresh(ui);
        }

        internal static void RefreshOpen() => Refresh(ModHelper.GetOpenPaper(Entry.Id, BookId));

        private static void Refresh(PaperUI ui)
        {
            if (ui?.Data == null) return;
            var source = ui.Data;
            var edition = Edition(source, Progress.Tier);
            if (edition == source) return;

            // Keep the current topic when an open copy gains pages at a new tier.
            string topic = source.pages.Any(p => p.template == Template)
                ? source.pages.ElementAtOrDefault(ui.CurrentPage)?.name : null;
            ui.ReplaceData(edition);
            ui.Rebuild();
            int page = edition.pages.FindIndex(p => p.name == topic);
            if (page >= 0 && page != ui.CurrentPage) ui.FlipTo(page);
        }

        internal static PaperBookData Edition(PaperBookData source, int tier)
        {
            var recipes = MedicineCatalog.Guide.Select(item => Catalog.Find(item.Id)).Where(r => r.Tier <= tier).Select(r => RecipePage(source, r)).ToList();
            var existing = source.pages.Where(p => p.template == Template).ToList();
            var appendix = AppendixSlots(source);
            if (appendix.All(pair => pair.page.slots.TryGetValue(pair.slot, out var text) && text == pair.text) && existing.Count == recipes.Count && existing.Zip(recipes, SameRecipe).All(same => same)) return source;

            var edition = source.Clone();
            foreach (var pair in appendix)
                edition.pages[source.pages.IndexOf(pair.page)].slots[pair.slot] = pair.text;
            edition.pages.RemoveAll(p => p.template == Template);
            edition.pages.InsertRange(0, recipes);
            if (!L.IsChinese)
                FitBodyText(edition);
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
                foreach (var p in book.pages) Shrink(p?.elements);
        }

        private static bool SameRecipe(PaperPageData a, PaperPageData b) => a.name == b.name &&
            a.slots.Count == b.slots.Count && b.slots.All(kv => a.slots.TryGetValue(kv.Key, out var v) && v == kv.Value);

        private static readonly Dictionary<Drug, (string key, string sprite, string title, string materials, string reaction, string forming)> pages =
            new Dictionary<Drug, (string, string, string, string, string, string)> {
            [Drug.Phagimycin] = ("pill", "pill2", "噬菌霉素片",
                "将梦魇菇搅成糊，加入菇糊体积五倍的酒精，在 40～50℃ 萃取。分离出梦魇菇萃取物。",
                "在同一瓶中放入{7}和{8}，各至少 {4} mL。在 {0} 保温，萃取物逐渐转为噬菌霉素。{8}可留作下一批使用。",
                "分离噬菌霉素，蒸去挥发成分，在化学制剂成型机压片，每片取 {0}。成品为无证药片。"),
            [Drug.Oxymo] = ("oxymo", "injector_pink", "奥克西莫",
                "将梦帽菇搅成糊，加入菇糊体积五倍的酒精，在 40～50℃ 萃取。分离出梦帽菇萃取物。",
                "在 {0} 保温。每消耗 {5} mL {7}和 {6} mL {8}，生成 {2} mL 奥克西莫。",
                "分离奥克西莫并蒸干，在化学制剂成型机装成注射器，每支取 {0}。"),
            [Drug.Salve] = ("salve", "salve", "南丁格尔软膏",
                "取 {0} 份{4}、{1} 份{5}，装入同一只瓶中。",
                "在 {0} 保温约 {1} 秒，制得 {2} 份{3}。",
                "分离{1}并蒸干，在化学制剂成型机分装，每份取 {0}。软膏制成后即可出售。"),
            [Drug.Immunivax] = ("immunivax", "injector_purple_large", "免疫宁",
                "取 {0} 份{4}、{1} 份 {5}和 {2} 份{6}，装入同一只瓶中。",
                "在 {0} 保温约 {1} 秒，合成 {2} 份伊缪宁维克。",
                "蒸去挥发成分后，在化学制剂成型机选择免疫宁，每支取 {0}。要提高纯度，可先用离心机分离伊缪宁维克。"),
            [Drug.Synaprest] = ("synaprest", "injector_black", "塞纳普斯",
                "{4}、{5}、{6}、{7}各取 {0} mL，装入同一只瓶中。可按相同比例加量。",
                "常温即可反应。四种原料各消耗 {5} mL，生成 {2} mL 塞纳普斯。用量不等时按最少的一种转化，多出的留在瓶里。",
                "分离塞纳普斯并蒸干，在化学制剂成型机选择塞纳普斯注射器，每支取 {0}。"),
        };

        private static readonly Dictionary<string, string> reagentNames = new Dictionary<string, string> {
            [Liquids.Nightmare] = "梦魇菇萃取物", [Liquids.Microbe] = "微生物", [Liquids.Dream] = "梦帽菇萃取物",
            [Liquids.Acid] = "酸", [Liquids.Antibiotic] = "噬菌霉素", [Liquids.Plant] = "植物质",
            [Liquids.Caffeine] = "咖啡因", [Liquids.Methylol] = "N-羟甲基碱", [Liquids.Fanta] = "芬太", [Liquids.Immunivax] = "伊缪宁维克"
        };

        private static PaperPageData RecipePage(PaperBookData book, RecipeSpec r)
        {
            var view = pages[r.Item.Drug];
            var spec = ReactionRules.For(r.Item.Drug);
            var tuning = r.Reaction;
            int Ratio(int i) => i < spec.Reagents.Count ? spec.Reagents[i].Consumed : 0;
            string Ingredient(int i)
            {
                if (i >= spec.Reagents.Count) return "";
                string id = spec.Reagents[i].Id;
                return L.T("guide_part_" + id, reagentNames[id]);
            }
            string key = "guide_r_" + view.key;
            string title = r.Item.Drug == Drug.Salve ? Catalog.IngredientName(r) : L.T(key + "_title", view.title);
            string sprite = view.sprite;
            string temperature = L.T("guide_temp_range", "{0}～{1}℃",
                tuning.MinTemperature.ToString("g", L.NumberCulture), tuning.MaxTemperature.ToString("g", L.NumberCulture));
            string materials = L.T(key + "_mat", view.materials, Ratio(0), Ratio(1), Ratio(2), Ratio(3), Ingredient(0), Ingredient(1), Ingredient(2), Ingredient(3));
            string reaction = L.T(key + "_react", view.reaction, temperature,
                tuning.PercentPerTick > 0 ? ReactionRules.BatchSeconds(tuning.PercentPerTick) : 0,
                spec.Yield, title, (tuning.StartUL / 1000m).ToString("g", L.NumberCulture), Ratio(0), Ratio(1), Ingredient(0), Ingredient(1));
            if (r.Item.Drug == Drug.Phagimycin)
                reaction += " " + L.T("guide_rate_catalyst", "每秒按催化剂体积的 {0}% 转化。",
                    (tuning.CatalystPermille / 10m).ToString("g", L.NumberCulture));
            else if (r.Item.Drug == Drug.Oxymo)
                reaction += " " + L.T("guide_rate_pairs", "每秒转化可配对量的 {0}%，从 {1}℃ 起为 {2}%。",
                    tuning.PercentPerTick, tuning.FastTemperature.ToString("g", L.NumberCulture), tuning.FastPercent);
            string forming = L.T(key + "_form", view.forming, L.Millilitres(r.Volume), title);
            var page = new PaperPageData
            {
                name = title, template = Template,
                slots = new Dictionary<string, string>
                {
                    ["title"] = title, ["sprite"] = "items_medical/" + sprite, ["materials"] = materials,
                    ["reaction"] = reaction, ["forming"] = forming
                }
            };
            string header = sprite.StartsWith("injector_", System.StringComparison.Ordinal) ? "injector_header" : "compact_header";
            page.elements.AddRange(book.GetTemplate(header).elements);
            string issuer = BrandCertification.NativeCompany(r.Id);
            if (issuer != null)
            {
                string plate = issuer == CompanyPlates.Pastel
                    ? L.T("guide_plate_pastel", "帕斯泰尔母版")
                    : L.T("guide_plate_carmicheal", "卡迈克尔母版");
                page.slots["certification"] = L.T("guide_cert_body", "可在药品认证机中使用{0}认证。", plate);
                page.elements.AddRange(book.GetTemplate("product_certification").elements);
            }
            return page;
        }

        private static List<(PaperPageData page, string slot, string text)> AppendixSlots(PaperBookData book)
        {
            var result = new List<(PaperPageData, string, string)>();
            var balance = Settings.Current;
            var c = balance.Certifier;
            var baseRatings = new CertifierRatings(balance, 0, 0, 0);
            var maximum = new CertifierRatings(balance, 0, 0, c.EfficiencyCap);
            // Express the per-night performance bonus as the smallest whole-number ratio.
            int divisor = 100, remainder = c.BaseNightGain;
            while (remainder != 0) (divisor, remainder) = (remainder, divisor % remainder);
            foreach (var page in book.pages.Where(p => p.template != Template))
            foreach (var element in page.elements)
            {
                string slot = element.slot;
                string Format(params object[] args) => L.T(slot, element.text, args);
                string Gates(string issuer) => string.Join("\n", MedicineCatalog.Certified.Where(m => m.Company == issuer)
                    .Select(m => "+" + balance.Drugs[m.Drug].CertificationQuality + "%"));
                string text = slot switch {
                    "carmicheal_quality" => Gates(MedicineCatalog.Carmicheal),
                    "pastel_quality" => Gates(MedicineCatalog.Pastel),
                    "guide_p1_trade" => Format(L.QuoteFraction(balance.Trade.PendingPricePercent), L.QuoteFraction(balance.Trade.AnalyzerPricePercent)),
                    "guide_p2_iso_use" => Format(c.ExtractionUL),
                    "guide_p2_iso_cost" => Format(c.ExtractionUL, c.IrradiationUL, c.EfficiencyStep, maximum.IrradiationUL, c.EfficiencyCap),
                    "guide_p2_reg_use" => Format(baseRatings.NightPower, c.BaseNightGain, c.BaseNightGain / divisor, 100 / divisor),
                    "guide_p2_buttons" => Format(baseRatings.BatchPower),
                    "guide_p3_cent_use" => Format((balance.Centrifuge.LimitUL / 1000m).ToString("g", L.NumberCulture), balance.Centrifuge.PowerKJ),
                    "guide_p3_extract" => Format(balance.ExtractionPerformance[MedicineCatalog.Carmicheal], balance.ExtractionPerformance[MedicineCatalog.Pastel]),
                    _ => null
                };
                if (text != null) result.Add((page, slot, text));
            }
            return result;
        }

    }
}
