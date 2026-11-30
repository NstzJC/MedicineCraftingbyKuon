using System.Collections.Generic;
using Newtonsoft.Json;

namespace MedicineCraftingbyKuon
{
    internal sealed class SupplyReceipt
    {
        public bool CertificationGuideDelivered;
        public DoctorMachineOffer CentrifugeSale = new DoctorMachineOffer();
        public DoctorMachineOffer CertifierSale = new DoctorMachineOffer();
        public int ChipOfferedDay = -1;
        public int StockDay = -1;
        public int StockVisit = -1;
        public int StockTier;
        public List<string> StockItemIds = new List<string>();
        public List<string> StockOfferedIds = new List<string>();
        public bool StockDone;
    }

    internal sealed class DoctorMachineOffer
    {
        public int Day = -1;
        public bool Offer;
        public bool Placed;

        internal void Prepare(int day, bool owned, int slotId, int machineSeed)
        {
            if (Day == day) return;
            // Reopening a save from just before the visit must yield the same stock, too.
            Offer = SupplyRules.OfferMachine(day, owned, slotId, machineSeed);
            Placed = false;
            Day = day;
        }
    }

    internal static class SupplySave
    {
        private static bool reportedUnreadable;
        internal static void ResetWarnings() => reportedUnreadable = false;

        internal static SupplyReceipt Read()
        {
            string json = ModHelper.GetModData(Entry.Id, SaveKeys.ChemistProgress);
            if (json == null) return new SupplyReceipt();
            try
            {
                var state = JsonConvert.DeserializeObject<SupplyReceipt>(json);
                if (state == null) throw new JsonSerializationException("Empty progress record");
                state.StockItemIds ??= new List<string>();
                state.StockOfferedIds ??= new List<string>();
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

        internal static void Save(SupplyReceipt state) =>
            ModHelper.SetModData(Entry.Id, SaveKeys.ChemistProgress, JsonConvert.SerializeObject(state));

    }
}
