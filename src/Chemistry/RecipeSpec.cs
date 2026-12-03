using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    // Game-facing finisher view. Tuning is read when used, including by early registered factories.
    internal sealed class RecipeSpec
    {
        internal static readonly RecipeSpec[] All = MedicineCatalog.Recipes.Select(item => new RecipeSpec(item)).ToArray();
        private static readonly Dictionary<string, RecipeSpec> byId = All.Concat(new[] {
            new RecipeSpec(MedicineCatalog.LicensedMedicine)
        }).ToDictionary(r => r.Id);
        internal static RecipeSpec Find(string id) => id != null && byId.TryGetValue(id, out var recipe) ? recipe : null;

        internal readonly MedicineIdentity Item;
        internal RecipeSpec(MedicineIdentity item) { Item = item; }
        internal DrugTuning Numbers => Settings.Current.Drugs[Item.Drug];
        internal ReactionTuning Reaction => Settings.Current.Reactions[Item.Drug];
        public string Id => Item.Id;
        public string Ingredient => Item.Ingredient;
        public int Volume => Numbers.DoseUL;
        internal int Value => Numbers.Value;
        internal string Name => Id switch {
            MedicineCatalog.LoosePill => "无证噬菌霉素片", MedicineCatalog.LicensedPill => "正规药认证",
            MedicineCatalog.Pink => "奥克西莫", MedicineCatalog.Black => "黑针", MedicineCatalog.Salve => "南丁格尔软膏",
            MedicineCatalog.White => "纳洛通注射器", MedicineCatalog.BlueBlood => "一袋“蓝血”",
            _ => "免疫宁注射器"
        };

        internal string DisplayName
        {
            get
            {
                return LocHelper.GetLocalizedOrDefault("Item", "item_" + Id + "_name", Name);
            }
        }

        internal string IngredientName => Ingredient switch
        {
            Liquids.Antibiotic => L.T("liq_antibiotic", "噬菌霉素"),
            Liquids.Salve => L.T("liq_salve", "南丁格尔软膏"),
            Liquids.Immunivax => L.T("liq_immunivax", "伊缪宁维克"),
            Liquids.Synaprest => L.T("liq_synaprest", "塞纳普斯"),
            Liquids.Oxymo => L.T("liq_oxymo", "奥克西莫"),
            Liquids.Biogel => L.T("liq_biogel", "“蓝血”"),
            Liquids.Naloxgone => L.T("liq_naloxgone", "纳洛通"),
            _ => Liquid.GetLiquidFromId(Ingredient)?.displayName ?? Name
        };
    }
}
