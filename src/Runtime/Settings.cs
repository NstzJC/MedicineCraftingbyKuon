using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MedicineCraftingbyKuon
{
    // The embedded and editable documents are compiled/copied from the same source file.
    internal static partial class Settings
    {
        private static readonly JObject defaults = ReadDefaults();
        private static readonly BalanceTuning builtIn = Parse(defaults);
        private static BalanceTuning? loaded;

        internal static BalanceTuning Current
        {
            get
            {
                EnsureLoaded();
                return loaded ?? builtIn;
            }
        }

        internal static void Reset() => loaded = null;

        private static JObject ReadDefaults()
        {
            using (var stream = typeof(Settings).Assembly.GetManifestResourceStream("MedicineCraftingbyKuon.Balance.json"))
            using (var reader = new StreamReader(stream))
                return JObject.Parse(reader.ReadToEnd());
        }

        internal static void EnsureLoaded()
        {
            // OnEnable can precede registration. Leave the read pending until the
            // host can resolve our ID, even if a factory asks for a value first.
            if (loaded.HasValue || !Entry.Enabled || ModLoader.Mods?.Exists(m => m?.Manifest?.ID == Entry.Id) != true) return;
            loaded = builtIn;
            try
            {
                string text = ModHelper.ReadModFileText(Entry.Id, "Balance.json");
                if (text == null)
                    Entry.Warn("未找到 Balance.json，使用内置默认值。");
                else
                    loaded = Read(text);
            }
            catch (Exception ex)
            {
                Entry.Warn("Balance.json 读取或校验失败，使用内置默认值：" + ex.Message);
            }
        }

        internal static BalanceTuning Read(string text)
        {
            var input = JObject.Parse(text, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            RejectObsoleteFormat(input);
            var overrides = KnownOverrides(input, defaults);
            var merged = (JObject)defaults.DeepClone();
            merged.Merge(overrides, new Newtonsoft.Json.Linq.JsonMergeSettings {
                MergeArrayHandling = MergeArrayHandling.Replace, MergeNullValueHandling = MergeNullValueHandling.Merge
            });
            return Parse(merged);
        }

        static partial void RejectObsoleteFormat(JObject input);

        private static JObject KnownOverrides(JObject input, JObject schema)
        {
            var result = new JObject();
            foreach (var property in input.Properties())
            {
                var expected = schema.Property(property.Name, StringComparison.Ordinal);
                if (expected == null)
                    Entry.Warn("未知 Balance.json 配置项，已忽略：" + property.Path);
                else
                    result.Add(property.Name, expected.Value is JObject section && property.Value is JObject supplied
                        ? KnownOverrides(supplied, section) : property.Value.DeepClone());
            }
            return result;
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
            var prices = new PricesTuning(Price("CertificateMachinePrice"), Price("CentrifugePrice"), Price("ChipPrice"),
                MedicineCatalog.Issuers.ToDictionary(i => i.Id, i => Price(i.PlatePriceKey)), Price("LicensedPillValue"));
            var t = root["Trade"];
            var trade = new TradeTuning(Number(t["PendingPricePercent"], 0, 100), Number(t["AnalyzerPricePercent"], 0, 100));
            var c = root["Certifier"];
            var cert = new CertifierTuning(Number(c["BatchPowerKJ"], 1), Number(c["NightPowerKJ"], 1), Number(c["BaseNightGain"], 1), Number(c["NightGainPerPerformance"]),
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
            foreach (var item in MedicineCatalog.Recipes)
            {
                var d = root["Drugs"][item.Drug.ToString()];
                drugs.Add(item.Drug, new DrugTuning(Number(d["DoseUL"], 100, item.Drug == Drug.BlueBlood ? 200000 : 50000),
                    item.Drug == Drug.Immunivax ? Number(d["Value"], 1) : 0,
                    item.Company != null ? Number(d["CertificationQuality"]) : 0,
                    item.Drug == Drug.Immunivax || item.Drug == Drug.Synaprest ? Real(d["MinimumPurity"], 0, 100) : 0));
                if (item.Drug == Drug.Synaprest) { reactions.Add(item.Drug, default); continue; }
                var r = root["Reactions"][item.Drug.ToString()];
                double min = Real(r["MinTemperature"], 26, 200);
                double max = Real(r["MaxTemperature"], min, 200);
                reactions.Add(item.Drug, new ReactionTuning(min, max,
                    item.Drug == Drug.Oxymo ? Real(r["FastTemperature"], min, max) : 0,
                    item.Drug is Drug.Phagimycin or Drug.Naloxgone or Drug.BlueBlood ? 0 : Number(r["PercentPerTick"], 1, 100),
                    item.Drug == Drug.Oxymo ? Number(r["FastPercent"], 1, 100) : 0,
                    item.Drug == Drug.Oxymo ? Number(r["MinimumStepUL"], 1) : 0,
                    item.Drug is Drug.Phagimycin or Drug.Naloxgone ? Number(r["StartUL"], 1) : 0,
                    item.Drug == Drug.Phagimycin ? Number(r["CatalystPermille"], 1, 20000) : 0));
            }
            return new BalanceTuning(prices, trade, cert, spin, costs, drugs, reactions, gates);
        }
    }
}
