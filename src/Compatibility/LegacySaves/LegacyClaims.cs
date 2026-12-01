using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MedicineCraftingbyKuon
{
    internal static class LegacyClaims
    {
        private const string Prefix = "certificate_refund_v2_", Sale = "PE_CERT_SALE";
        private static readonly string[] saleText = { "itemName", "clientId", "clientName", "clientSprite", "factionId" };
        private static readonly string[] saleFlags = { "isPersonalUse", "isClientAddict", "CanReturn", "CanReturnAsBuyer", "alwaysFeedback" };

        internal static void Retire(IEnumerable<GameItem> items, ISet<int> duplicate)
        {
            var unresolved = new HashSet<int>();
            foreach (var key in ModHelper.GetModDataKeys(Entry.Id).Where(k => k.StartsWith(Prefix, StringComparison.Ordinal)).ToArray())
            {
                string tail = key.Substring(Prefix.Length);
                if (!int.TryParse(tail, NumberStyles.None, CultureInfo.InvariantCulture, out int uid) || uid <= 0 ||
                    tail != uid.ToString(CultureInfo.InvariantCulture)) continue;
                if (!duplicate.Contains(uid) && OriginalClaim(ModHelper.GetModData(Entry.Id, key), uid))
                    ModHelper.RemoveModData(Entry.Id, key);
                else
                {
                    unresolved.Add(uid);
                    Entry.Warn("旧索赔无法核实，保留原文 #" + uid);
                }
            }
            foreach (var item in items)
            {
                if (duplicate.Contains(item.uniqueId) || unresolved.Contains(item.uniqueId) || !item.state.dict.TryGetValue(Sale, out var record) ||
                    record.GetInt() <= 0 || !KnownGrade(record.GetString()) ||
                    !(MedicineCatalog.TryGetItem(item.identifier, out _) || PublishedItems.IsOwned(item))) continue;
                PublishedItems.ClearTag(item, Sale);
                PublishedItems.ClearTag(item, "PE_CERT_SALE_SETTLED");
                PublishedItems.ClearTag(item, "PE_CERT_NO_EVIDENCE");
            }
        }

        private static bool KnownGrade(string value) => value == "Poor" || value == "Flawed" ||
            value == "Wrong" || value == "WrongIsotope";

        private static bool OriginalClaim(string json, int uid)
        {
            if (string.IsNullOrEmpty(json)) return false;
            try
            {
                var row = JObject.Parse(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (row.Properties().Any(p => p.Name != "Sale" && p.Name != "Lines" && p.Name != "Reputation" && p.Name != "Units") ||
                    !(row["Sale"] is JObject sale) || !(row["Lines"] is JArray lines) ||
                    lines.Any(l => l.Type != JTokenType.String)) return false;
                string id = sale["itemId"]?.Type == JTokenType.String ? (string)sale["itemId"] : null;
                if (sale.Count != saleText.Length + saleFlags.Length + 4 ||
                    saleText.Any(key => sale[key]?.Type != JTokenType.String && sale[key]?.Type != JTokenType.Null) ||
                    saleFlags.Any(key => sale[key]?.Type != JTokenType.Boolean)) return false;
                bool Number(JToken t, out int n)
                {
                    n = 0;
                    return t?.Type == JTokenType.Integer && int.TryParse(t.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                }
                return Number(sale["feedbackLevel"], out _) && Number(sale["itemUniqueId"], out int number) && number == uid &&
                    Number(sale["soldPrice"], out int price) && price >= 0 && Number(row["Units"], out int units) &&
                    units > 0 && Number(row["Reputation"], out _) &&
                    (MedicineCatalog.TryGetItem(id, out _) || id == November2026Save.CraftedInjector);
            }
            catch (JsonException) { return false; }
        }
    }
}
