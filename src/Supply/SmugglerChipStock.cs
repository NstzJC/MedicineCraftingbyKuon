using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    internal static class SmugglerChipStock
    {
        private const string SupplierId = "hypertech_smuggler";
        private static readonly FieldInfo pool = AccessTools.Field(typeof(StoreClientListSupplier), "HYPERTECH_SMUGGLER_STOCK");
        private static readonly FieldInfo onePerVisit = AccessTools.Field(typeof(StoreClientListSupplier), "HYPERTECH_SMUGGLER_ONE_PER_VISIT");

        // The supplier factory binds its stock and report actions. Follow only its own
        // delegates and identify the stock action by the vanilla pool it reads.
        internal static MethodBase TargetMethod()
        {
            var factory = AccessTools.Method(typeof(StoreClientListSupplier), nameof(StoreClientListSupplier.CreateHypertechSmuggler));
            return PatchProcessor.GetOriginalInstructions(factory)
                .Where(i => i.opcode == OpCodes.Ldftn)
                .Select(i => i.operand).OfType<MethodInfo>().Distinct()
                .Single(method => PatchProcessor.GetOriginalInstructions(method).Any(i => i.LoadsField(pool)));
        }

        private static bool CanOfferChip()
        {
            var counter = EmporiumEntry.Instance?.frontInvinvElement;
            if (counter == null || SupplyCounterAdapter.Current?.identifier != SupplierId ||
                PlayerStore.Instance.storeClientManager?.permanentClientTracker == null) return false;

            int visit = StoreClientManager.GetCustomerTotalVisitedCount(SupplierId);
            if (visit <= 0 || ModHelper.GetModDataInt(Entry.Id, SaveKeys.SmugglerChipStockVisit) == visit) return false;

            // One draft per arrival, including a miss or a full counter. Replaying the
            // dialogue after buying, moving or losing a chip must not reroll its slot.
            bool eligible = !SmugglerChipInventory.PlayerHasChip() && !counter.childItems.Any(item =>
                item?.identifier == MedicineCatalog.Chip && item.unitCount > 0 && !GeneralHelper.IsDisplayOnly(item));
            ModHelper.SetModDataInt(Entry.Id, SaveKeys.SmugglerChipStockVisit, visit);
            return eligible;
        }

        private static string[] Stock(string[] normal)
        {
            if (!Entry.Enabled) return normal;
            bool chipSlotAvailable = CanOfferChip();
            var draft = new List<string>(normal.Length + 1);
            foreach (var id in normal)
            {
                if (id == MedicineCatalog.Chip)
                {
                    if (!chipSlotAvailable) continue;
                    chipSlotAvailable = false;
                }
                draft.Add(id);
            }
            if (chipSlotAvailable) draft.Add(MedicineCatalog.Chip);
            return draft.ToArray();
        }

        private static bool IsLimited(HashSet<string> nativeLimits, string id) =>
            (Entry.Enabled && id == MedicineCatalog.Chip) || nativeLimits.Contains(id);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var contains = AccessTools.Method(typeof(HashSet<string>), nameof(HashSet<string>.Contains));
            return new CodeMatcher(instructions)
                .MatchStartForward(new CodeMatch(i => i.LoadsField(pool)))
                .ThrowIfInvalid("Missing Hypertech Smuggler stock pool")
                .Advance(1).InsertAndAdvance(CodeInstruction.Call(typeof(SmugglerChipStock), nameof(Stock)))
                .MatchEndForward(new CodeMatch(i => i.LoadsField(onePerVisit)), new CodeMatch(i => i.IsLdloc()),
                    new CodeMatch(i => i.Calls(contains)))
                .ThrowIfInvalid("Missing Hypertech Smuggler one-per-visit check")
                .Set(OpCodes.Call, AccessTools.Method(typeof(SmugglerChipStock), nameof(IsLimited)))
                .InstructionEnumeration();
        }
    }
}
