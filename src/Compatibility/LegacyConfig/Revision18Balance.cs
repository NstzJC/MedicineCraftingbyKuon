using System;
using Newtonsoft.Json.Linq;

namespace MedicineCraftingbyKuon
{
    // Defaults used when Newtonsoft populated a Revision 18 recipe with omitted numeric fields.
    internal sealed class Revision18Recipe
    {
        public double MinTemperature = 40, MaxTemperature = 200;
        public int ReactionPerSecond = 1000;
    }

    internal static class Revision18Balance
    {
        internal static JObject Normalize(JObject old)
        {
            if (old["RecipeRevision"] == null && old["Recipes"] == null) return old;
            if ((int?)old["RecipeRevision"] != 18)
                throw new ArgumentException("旧版 Balance.json，请使用新版平衡配置。");
            var converted = new JObject();
            var prices = new JObject();
            var drugs = new JObject();
            var reactions = new JObject();
            converted["Prices"] = prices;
            converted["Drugs"] = drugs;
            converted["Reactions"] = reactions;
            Copy(old, converted, "UpgradeCosts");
            Copy(old, prices, "CertificateMachinePrice");
            foreach (var source in (JArray)old["Recipes"] ?? new JArray())
            {
                string id = (string)source["Id"];
                if (id == "large_purple_injector" || id == MedicineCatalog.LicensedPill) continue;
                if (!MedicineCatalog.TryGetItem(id == "PE_immunivax" ? MedicineCatalog.Immunivax : id, out var item)) continue;
                var drug = new JObject();
                drugs[item.Drug.ToString()] = drug;
                Copy(source, drug, "Volume", "DoseUL");
                if (item.Drug == Drug.Immunivax) Copy(source, drug, "Value");
                var reaction = new JObject();
                if (item.Drug == Drug.Phagimycin || item.Drug == Drug.Immunivax || item.Drug == Drug.Salve)
                {
                    if (source["Input"] != null)
                    {
                        var legacy = source.ToObject<Revision18Recipe>();
                        reaction["MinTemperature"] = legacy.MinTemperature;
                        reaction["MaxTemperature"] = legacy.MaxTemperature;
                        if (item.Drug == Drug.Phagimycin) reaction["CatalystPermille"] = legacy.ReactionPerSecond;
                    }
                    if (item.Drug != Drug.Phagimycin) Copy(source, reaction, "ReactionPercentPerSecond", "PercentPerTick");
                    reactions[item.Drug.ToString()] = reaction;
                }
            }
            return converted;
        }

        private static void Copy(JToken source, JObject target, string key, string name = null)
        {
            if (source[key] != null) target[name ?? key] = source[key].DeepClone();
        }
    }
}
