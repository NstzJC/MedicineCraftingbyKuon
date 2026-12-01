using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MedicineCraftingbyKuon
{
    internal static class ReceiptData
    {
        internal static readonly string[] Visit = { "StockDay", "StockVisit", "StockTier", "StockItemIds", "StockOfferedIds",
            "StockCancelledIds", "StockDone", "DeferredStockDay", "DeferredStockVisit" };
        private static readonly string[] Guide = { "CertificationGuideDelivered", "GuideDeliveryUnverified" };
        private static readonly string[] Chip = { "ChipOfferedDay", "ChipDeferredDay" };
        private static readonly string[][] Groups = { Guide, new[] { "CentrifugeSale" }, new[] { "CertifierSale" }, Chip, Visit };
        private static readonly JsonLoadSettings Strict = new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error };

        internal static JObject Parse(string raw)
        {
            if (raw == null) return null;
            try { return JObject.Parse(raw, Strict); }
            catch (JsonException) { return null; }
        }
        private static bool Bool(JToken t) => t?.Type == JTokenType.Boolean;
        private static bool True(JToken t) => Bool(t) && (bool)t;
        private static bool Int(JToken t, int min = -1) => t?.Type == JTokenType.Integer && int.TryParse(t.ToString(), out int n) && n >= min;
        private static bool OptionalInt(JToken t) => t == null || Int(t);
        private static bool Strings(JToken t) => t is JArray a && a.All(x => x.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)x));
        internal static bool Known(string key) => Groups.Any(g => g.Contains(key));
        internal static bool Valid(JObject data) => data != null && Groups.All(g => ValidGroup(data, g));
        internal static bool ValidVisit(JObject j) => ValidGroup(j, Visit);

        private static bool ValidGroup(JObject j, string[] group)
        {
            if (j == null) return false;
            if (group == Guide) return Bool(j[Guide[0]]) && (j[Guide[1]] == null || Bool(j[Guide[1]]));
            if (group == Chip) return Int(j[Chip[0]]) && OptionalInt(j[Chip[1]]);
            if (group != Visit) return j[group[0]] is JObject d && Int(d["Day"]) && Bool(d["Offer"]) &&
                Bool(d["Placed"]) && OptionalInt(d["DeferredDay"]);
            if (!Int(j["StockDay"]) || !Int(j["StockVisit"]) || !Int(j["StockTier"], 0) || (int)j["StockTier"] > 4 ||
                !Bool(j["StockDone"]) || !Strings(j["StockItemIds"]) || !Strings(j["StockOfferedIds"]) ||
                j["StockCancelledIds"] != null && !Strings(j["StockCancelledIds"]) ||
                !OptionalInt(j["DeferredStockDay"]) || !OptionalInt(j["DeferredStockVisit"])) return false;
            var remaining = j["StockItemIds"].Values<string>().ToList();
            return j["StockOfferedIds"].Values<string>().Concat(j["StockCancelledIds"]?.Values<string>() ??
                Enumerable.Empty<string>()).All(remaining.Remove);
        }

        // Each group has a different consequence for an uncertain operation. Retain all verifiable receipts,
        // defer only the affected visit/day and leave the raw evidence intact for repair.
        internal static JObject Recover(JObject current, JObject prior, bool compare, out bool conflict)
        {
            bool damaged = false;
            var result = (JObject)(current ?? prior ?? new JObject()).DeepClone();
            if (current != null && prior != null)
                foreach (var p in prior.Properties().Where(p => !Known(p.Name)))
                    if (result[p.Name] == null) result[p.Name] = p.Value.DeepClone();
                    else if (!JToken.DeepEquals(result[p.Name], p.Value)) damaged = true;
            var defaults = JObject.FromObject(new SupplyReceipt());
            foreach (var group in Groups)
            {
                bool hasCurrent = ValidGroup(current, group), hasPrior = ValidGroup(prior, group);
                bool absentFromEarlierFormat = prior != null && group.All(k => prior[k] == null);
                bool agree = hasCurrent && (!compare || absentFromEarlierFormat ||
                    hasPrior && group.All(k => JToken.DeepEquals(current[k], prior[k])));
                var best = hasCurrent ? current : hasPrior ? prior : defaults;
                foreach (var key in group)
                {
                    result.Remove(key);
                    if (best[key] != null) result[key] = best[key].DeepClone();
                }
                if (agree) continue;
                damaged = true;
                int day = SupplyCounterAdapter.Day;
                if (group == Guide)
                {
                    bool delivered = True(current?[Guide[0]]) || True(prior?[Guide[0]]);
                    result[Guide[0]] = delivered;
                    result[Guide[1]] = !delivered;
                }
                else if (group == Chip)
                {
                    if (hasPrior && hasCurrent) result[Chip[0]] = Math.Max((int)current[Chip[0]], (int)prior[Chip[0]]);
                    result[Chip[1]] = day;
                }
                else if (group == Visit)
                {
                    if (hasCurrent && hasPrior && (int)current["StockDay"] == (int)prior["StockDay"] &&
                        (int)current["StockVisit"] == (int)prior["StockVisit"]) MergeVisitEvidence(result, prior);
                    result["DeferredStockDay"] = day;
                    result["DeferredStockVisit"] = SupplyCounterAdapter.VisitCount;
                }
                else
                {
                    string key = group[0];
                    if (hasCurrent && hasPrior && (int)prior[key]["Day"] >= (int)current[key]["Day"] &&
                        True(prior[key]["Placed"])) result[key] = prior[key].DeepClone();
                    result[key]["DeferredDay"] = day;
                }
            }
            conflict = damaged;
            return result;
        }

        private static void MergeVisitEvidence(JObject result, JObject prior)
        {
            // Both copies describe the same visit. Two identical delivered entries are one fact.
            // A disagreement about cancellation never cancels a verifiable delivery.
            var delivered = result["StockOfferedIds"].Values<string>().ToList();
            var plan = result["StockItemIds"].Values<string>().ToList();
            delivered.AddRange(SupplyRules.Remaining(prior["StockOfferedIds"].Values<string>(), delivered));
            plan.AddRange(SupplyRules.Remaining(prior["StockItemIds"].Values<string>(), plan));
            var left = SupplyRules.Remaining(plan, delivered);
            var cancelled = result["StockCancelledIds"]?.Values<string>().ToList() ?? new List<string>();
            cancelled.AddRange(SupplyRules.Remaining(prior["StockCancelledIds"]?.Values<string>() ?? Enumerable.Empty<string>(), cancelled));
            result["StockOfferedIds"] = new JArray(delivered);
            result["StockItemIds"] = new JArray(plan);
            result["StockCancelledIds"] = new JArray(cancelled.Where(left.Remove));
        }

        internal static void Archive(string prefix, string original)
        {
            for (int i = 0; ; ++i)
            {
                string key = prefix + "_" + i;
                string existing = ModHelper.GetModData(Entry.Id, key);
                if (existing == original) return;
                if (existing == null) { Write(key, original); return; }
            }
        }

        internal static void Write(string key, string value)
        {
            ModHelper.SetModData(Entry.Id, key, value);
            if (ModHelper.GetModData(Entry.Id, key) != value) throw new InvalidOperationException("无法写入供货回执 " + key);
        }
    }
}
