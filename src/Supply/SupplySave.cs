using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MedicineCraftingbyKuon
{
    internal sealed class SupplyReceipt
    {
        public bool CertificationGuideDelivered;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool GuideDeliveryUnverified;
        public DoctorMachineOffer CentrifugeSale = new DoctorMachineOffer();
        public DoctorMachineOffer CertifierSale = new DoctorMachineOffer();
        public int ChipOfferedDay = -1;
        [System.ComponentModel.DefaultValue(-1), JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public int ChipDeferredDay = -1;
        public int StockDay = -1;
        public int StockVisit = -1;
        [System.ComponentModel.DefaultValue(-1), JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public int DeferredStockDay = -1;
        [System.ComponentModel.DefaultValue(-1), JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public int DeferredStockVisit = -1;
        public int StockTier;
        public List<string> StockItemIds = new List<string>();
        public List<string> StockOfferedIds = new List<string>();
        public List<string> StockCancelledIds = new List<string>();
        public bool StockDone;

        [JsonExtensionData] private IDictionary<string, JToken> Extra { get; set; }
        public bool ShouldSerializeStockCancelledIds() => StockCancelledIds.Count > 0;
    }

    internal sealed class DoctorMachineOffer
    {
        public int Day = -1;
        public bool Offer;
        public bool Placed;
        [System.ComponentModel.DefaultValue(-1), JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public int DeferredDay = -1;
        [JsonExtensionData] private IDictionary<string, JToken> Extra { get; set; }

        internal void Prepare(int day, bool owned, int slotId, int machineSeed)
        {
            if (Day == day) return;
            // Reopening a save from just before the visit must yield the same stock, too.
            Offer = SupplyRules.OfferMachine(day, owned, slotId, machineSeed);
            Placed = false;
            Day = day;
        }
    }

    internal static partial class SupplySave
    {
        private static bool reportedUnreadable;
        internal static void ResetWarnings() { reportedUnreadable = false; ResetMigration(); }
        static partial void ResetMigration();

        internal static SupplyReceipt Read()
        {
            bool pending = false;
            CheckPendingMigration(ref pending);
            if (pending) return null;
            string json = ModHelper.GetModData(Entry.Id, SaveKeys.SupplierReceipts);
            if (json == null) return new SupplyReceipt();
            try
            {
                var record = ReceiptData.Parse(json);
                if (!ReceiptData.Valid(record))
                {
                    ReceiptData.Archive("supplier_receipt_unreadable", json);
                    record = ReceiptData.Recover(record, null, false, out _);
                    ReceiptData.Write(SaveKeys.SupplierReceipts, record.ToString(Formatting.None));
                    Entry.Warn("供货回执存在无法核实的记录，已保留原文并暂缓相应的本次供货。");
                }
                var state = record.ToObject<SupplyReceipt>();
                reportedUnreadable = false;
                return state;
            }
            catch (JsonException error)
            {
                if (!reportedUnreadable) Entry.Warn("进度记录无法读取，已保留原记录：" + error.Message);
                reportedUnreadable = true;
                return null;
            }
        }

        static partial void CheckPendingMigration(ref bool pending);
        internal static void Save(SupplyReceipt state) =>
            ModHelper.SetModData(Entry.Id, SaveKeys.SupplierReceipts, JsonConvert.SerializeObject(state));

    }
}
