using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal static class PharmaGuide
    {
        private const string BookId = "certification_guide";
        internal const string ItemId = Entry.Id + "_" + BookId;
        private const string Template = "medicine_recipe";
        private static readonly string[] RecipeIds =
            { "unlicensed_phagimycin_pill", "pink_injector", "salve", Immunivax.ItemId, "black_injector" };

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
            var recipes = RecipeIds.Select(Catalog.Find).Where(r => r.Tier <= tier).Select(r => RecipePage(source, r)).ToList();
            var existing = source.pages.Where(p => p.template == Template).ToList();
            if (existing.Count == recipes.Count && existing.Zip(recipes, SameRecipe).All(same => same)) return source;

            var edition = source.Clone();
            edition.pages.RemoveAll(p => p.template == Template);
            edition.pages.InsertRange(0, recipes);
            if (!L.IsChinese)
                ScaleEnglishBodyText(edition);
            return edition;
        }

        private static void ScaleEnglishBodyText(PaperBookData book)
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

        private static PaperPageData RecipePage(PaperBookData book, RecipeSpec r)
        {
            string dose = (r.Volume / 1000m).ToString("0.###", CultureInfo.InvariantCulture) + " mL";
            string temperature = L.IsChinese ? $"{r.MinTemperature:g}～{r.MaxTemperature:g}℃" : $"{r.MinTemperature:g}–{r.MaxTemperature:g}°C";
            string title, sprite, materials, reaction, forming;
            switch (r.Id)
            {
                case "unlicensed_phagimycin_pill":
                    title = L.T("guide_r_pill_title", "噬菌霉素片");
                    sprite = "pill2";
                    materials = L.T("guide_r_pill_mat", "将梦魇菇搅成糊，加入菇糊体积五倍的酒精，在 40～50℃ 萃取。分离出梦魇菇萃取物。");
                    reaction = L.T("guide_r_pill_react", "在同一瓶中放入梦魇菇萃取物和微生物，各至少 2 mL。在 {0} 保温，萃取物逐渐转为噬菌霉素。微生物可留作下一批使用。", temperature);
                    forming = L.T("guide_r_pill_form", "分离噬菌霉素，蒸去挥发成分，在化学制剂成型机压片，每片取 {0}。成品为无证药片。", dose);
                    break;
                case "pink_injector":
                    title = L.T("guide_r_oxymo_title", "奥克西莫");
                    sprite = "injector_pink";
                    materials = L.T("guide_r_oxymo_mat", "将梦帽菇搅成糊，加入菇糊体积五倍的酒精，在 40～50℃ 萃取。分离出梦帽菇萃取物。");
                    reaction = L.T("guide_r_oxymo_react", "在 {0}～{1}℃ 保温。每消耗 1 mL 梦帽菇萃取物和 1 mL 酸，生成 2 mL 奥克西莫。", OxymoReaction.MinTemperature, OxymoReaction.MaxTemperature);
                    forming = L.T("guide_r_oxymo_form", "分离奥克西莫并蒸干，在化学制剂成型机装成注射器，每支取 {0}。", dose);
                    break;
                case "salve":
                    title = Catalog.IngredientName(r);
                    sprite = "salve";
                    materials = L.T("guide_r_salve_mat", "取 1 份噬菌霉素、{0} 份植物质，装入同一只瓶中。", r.ReagentDivisor);
                    reaction = L.T("guide_r_salve_react", "在 {0} 保温约 {1} 秒，制得 {2} 份{3}。", temperature, BatchSeconds(r), 1 + r.ReagentDivisor, title);
                    forming = L.T("guide_r_salve_form", "分离{0}并蒸干，在化学制剂成型机分装，每份取 {1}。软膏制成后即可出售。", title, dose);
                    break;
                case Immunivax.ItemId:
                    title = L.T("guide_r_immunivax_title", "免疫宁");
                    sprite = "injector_purple_large";
                    materials = L.T("guide_r_immunivax_mat", "取 {0} 份咖啡因、1 份 N-羟甲基碱和 1 份噬菌霉素，装入同一只瓶中。", r.ReagentDivisor);
                    reaction = L.T("guide_r_immunivax_react", "在 {0} 保温约 {1} 秒，合成 {2} 份伊缪宁维克。", temperature, BatchSeconds(r), r.ReagentDivisor + 2);
                    forming = L.T("guide_r_immunivax_form", "蒸去挥发成分后，在化学制剂成型机选择免疫宁，每支取 {0}。要提高纯度，可先用离心机分离伊缪宁维克。", dose);
                    break;
                case "black_injector":
                    title = L.T("guide_r_synaprest_title", "塞纳普斯");
                    sprite = "injector_black";
                    materials = L.T("guide_r_synaprest_mat", "芬太、伊缪宁维克、微生物、梦魇菇萃取物各取 1 mL，装入同一只瓶中。可按相同比例加量。");
                    reaction = L.T("guide_r_synaprest_react", "常温即可反应。四种原料各消耗 1 mL，生成 4 mL 塞纳普斯。用量不等时按最少的一种转化，多出的留在瓶里。");
                    forming = L.T("guide_r_synaprest_form", "分离塞纳普斯并蒸干，在化学制剂成型机选择塞纳普斯注射器，每支取 {0}。", dose);
                    break;
                default:
                    throw new System.ArgumentOutOfRangeException(nameof(r), r.Id, "未知配方");
            }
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

        private static int BatchSeconds(RecipeSpec r) => (100 + r.ReactionPercentPerSecond - 1) / r.ReactionPercentPerSecond;
    }
}
