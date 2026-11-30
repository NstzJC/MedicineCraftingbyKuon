using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MedicineCraftingbyKuon
{
    // Defaults used when Newtonsoft populated a Revision 18 recipe with omitted numeric fields.
    internal sealed class Revision18Recipe
    {
        public int ReagentDivisor = 1, RawVolume = 20000, PrecursorVolume = 20000, WaterVolume = 5000;
        public double MinTemperature = 40, MaxTemperature = 200;
        public int YieldPercent = 100, ReactionPerSecond = 1000;
    }

    // The embedded and editable documents are compiled/copied from the same source file.
    internal static class Settings
    {
        private static readonly JObject defaults = ReadDefaults();
        internal static BalanceTuning Current = Parse(defaults);
        private static JObject ReadDefaults()
        {
            using (var stream = typeof(Settings).Assembly.GetManifestResourceStream("MedicineCraftingbyKuon.Balance.json"))
            using (var reader = new StreamReader(stream))
                return JObject.Parse(reader.ReadToEnd());
        }

        internal static void Load()
        {
            try { Current = Read(ModHelper.ReadModFileText(Entry.Id, "Balance.json")); }
            catch (Exception ex)
            {
                Current = Parse(defaults);
                Entry.Warn("配置无效，使用默认值：" + ex.Message);
            }
        }

        internal static BalanceTuning Read(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Parse(defaults);
            var input = JObject.Parse(text);
            if (input["RecipeRevision"] != null || input["Recipes"] != null)
            {
                if ((int?)input["RecipeRevision"] != 18)
                    throw new ArgumentException("旧版 Balance.json，请使用新版平衡配置。");
                input = ReadRevision18(input);
            }
            var merged = (JObject)defaults.DeepClone();
            merged.Merge(input, new Newtonsoft.Json.Linq.JsonMergeSettings {
                MergeArrayHandling = MergeArrayHandling.Replace, MergeNullValueHandling = MergeNullValueHandling.Merge
            });
            return Parse(merged);
        }

        private static JObject ReadRevision18(JObject old)
        {
            var converted = new JObject();
            var prices = new JObject();
            var drugs = new JObject();
            var reactions = new JObject();
            converted["Prices"] = prices;
            converted["Drugs"] = drugs;
            converted["Reactions"] = reactions;
            Copy(old, converted, "UpgradeCosts");
            foreach (var key in new[] { "ReducingAgentPrice", "CaffeinePrice", "StabilizerPrice",
                "FantaPrice", "FatPrice", "CertificateMachinePrice" }) Copy(old, prices, key);
            Copy(old, prices, "ReducingAgentVolume", "ReducingAgentVolumeUL");
            foreach (var source in (JArray)old["Recipes"] ?? new JArray())
            {
                if (!MedicineCatalog.TryGetItem((string)source["Id"], out var item) ||
                    item.Id == MedicineCatalog.LicensedPill || item.Id == MedicineCatalog.NativeImmunivax) continue;
                var drug = new JObject();
                drugs[item.Drug.ToString()] = drug;
                Copy(source, drug, "Volume", "DoseUL");
                Copy(source, drug, "RawVolume", "RawVolumeUL");
                Copy(source, drug, "RawPrice");
                Copy(source, drug, "Contraband", "RawContraband");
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

        private static int Number(JToken value, int min = 0, int max = int.MaxValue)
        {
            if (value?.Type != JTokenType.Integer || (long)value < min || (long)value > max)
                throw new ArgumentException("数值超出范围：" + value?.Path);
            return (int)value;
        }

        private static double Real(JToken value, double min, double max)
        {
            if (value?.Type != JTokenType.Integer && value?.Type != JTokenType.Float)
                throw new ArgumentException("缺少数值：" + value?.Path);
            double number = (double)value;
            if (!(number >= min && number <= max)) throw new ArgumentException("数值超出范围：" + value.Path);
            return number;
        }

        private static BalanceTuning Parse(JObject root)
        {
            var p = root["Prices"];
            int Price(string key) => Number(p[key], 1);
            var prices = new PricesTuning(Price("CaffeinePrice"), Price("StabilizerPrice"), Price("FantaPrice"), Price("FatPrice"),
                Price("ReducingAgentPrice"), Number(p["ReducingAgentVolumeUL"], 100, 250000), Number(p["SupplyVolumeUL"], 1, 250000),
                Price("CertificateMachinePrice"), Price("CentrifugePrice"), Price("ChipPrice"), Price("CarmichealPlatePrice"),
                Price("PastelPlatePrice"), Price("LicensedPillValue"));
            var t = root["Trade"];
            var trade = new TradeTuning(Number(t["PendingPricePercent"], 0, 100), Number(t["AnalyzerPricePercent"], 0, 100),
                Number(t["ReputationLimit"], int.MinValue, 0), Number(t["RefundPercent"], 0, 100));
            var c = root["Certifier"];
            var cert = new CertifierTuning(Number(c["BatchPowerKJ"], 1), Number(c["NightPowerKJ"], 1), Number(c["BaseNightGain"], 1),
                Number(c["ExtractionUL"], 1), Number(c["IrradiationUL"], 1), Number(c["EfficiencyStep"], 1), Number(c["EfficiencyCap"]));
            if (cert.ExtractionUL < cert.IrradiationUL || cert.IrradiationUL <= cert.EfficiencyCap / cert.EfficiencyStep ||
                (cert.ExtractionUL == cert.IrradiationUL && cert.EfficiencyCap < cert.EfficiencyStep))
                throw new ArgumentException("辐照和提取量不匹配");
            c = root["Centrifuge"];
            var spin = new CentrifugeTuning(Number(c["LimitUL"]), Number(c["LimitPerPerformanceUL"]), Number(c["ParticleThreshold"]),
                Number(c["QualityPerParticle"], 1), Number(c["PowerKJ"], 1));
            var costs = ((JArray)root["UpgradeCosts"]).Select(n => Number(n, 1)).ToArray();
            if (costs.Length != 3) throw new ArgumentException("需要三个升级费用");
            var gates = MedicineCatalog.Issuers.ToDictionary(i => i.Id, i => Number(root["ExtractionPerformance"][i.Id]));
            var drugs = new Dictionary<Drug, DrugTuning>();
            var reactions = new Dictionary<Drug, ReactionTuning>();
            foreach (var item in MedicineCatalog.Guide)
            {
                var d = root["Drugs"][item.Drug.ToString()];
                drugs.Add(item.Drug, new DrugTuning(Number(d["DoseUL"], 100, 50000), Number(d["RawVolumeUL"], 100, 250000),
                    Number(d["RawPrice"], item.Drug == Drug.Oxymo ? 0 : 1), Number(d["RawContraband"] ?? 0, 0, 3), Number(d["Value"] ?? 0, item.Drug == Drug.Immunivax ? 1 : 0),
                    Number(d["CertificationQuality"] ?? 0), Real(d["MinimumPurity"] ?? 0, 0, 100)));
                if (item.Drug == Drug.Synaprest) { reactions.Add(item.Drug, default); continue; }
                var r = root["Reactions"][item.Drug.ToString()];
                double min = Real(r["MinTemperature"], 26, 200);
                double max = Real(r["MaxTemperature"], min, 200);
                reactions.Add(item.Drug, new ReactionTuning(min, max,
                    item.Drug == Drug.Oxymo ? Real(r["FastTemperature"], min, max) : 0,
                    item.Drug == Drug.Phagimycin ? 0 : Number(r["PercentPerTick"], 1, 100),
                    item.Drug == Drug.Oxymo ? Number(r["FastPercent"], 1, 100) : 0,
                    item.Drug == Drug.Oxymo ? Number(r["MinimumStepUL"], 1) : 0,
                    item.Drug == Drug.Phagimycin ? Number(r["StartUL"], 1) : 0,
                    item.Drug == Drug.Phagimycin ? Number(r["CatalystPermille"], 1, 20000) : 0));
            }
            return new BalanceTuning(prices, trade, cert, spin, costs, drugs, reactions, gates);
        }
    }

    // Game-facing finisher view. Tuning is read when used, including by early registered factories.
    internal sealed class RecipeSpec
    {
        internal readonly MedicineIdentity Item;
        internal RecipeSpec(MedicineIdentity item) { Item = item; }
        internal DrugTuning Numbers => Settings.Current.Drugs[Item.Drug];
        internal ReactionTuning Reaction => Settings.Current.Reactions[Item.Drug];
        public string Id => Item.Id;
        public string Ingredient => Item.Ingredient;
        public int Tier => Item.Tier;
        public int Volume => Numbers.DoseUL;
        internal bool Original => Id != MedicineCatalog.Immunivax;
        internal int RawPrice => Numbers.RawPrice;
        internal int RawVolume => Numbers.RawVolumeUL;
        internal int Contraband => Numbers.RawContraband;
        internal int Value => Numbers.Value;
        internal string Name => Id switch {
            MedicineCatalog.LoosePill => "无证噬菌霉素片", MedicineCatalog.LicensedPill => "正规药认证",
            MedicineCatalog.Pink => "奥克西莫", MedicineCatalog.Black => "黑针", MedicineCatalog.Salve => "南丁格尔软膏",
            _ => "免疫宁注射器"
        };
    }
}
