using System;

namespace MedicineCraftingbyKuon
{
    internal static partial class CertificationContraband
    {
        private const string Key = SaveKeys.ContrabandProjection;
        private const string ItemTag = "CONTRABAND_ITEM_TAG", Level = "CONTRABAND_LEVEL", Type = "CONTRABAND";
        private static readonly string[] ranks = {
            "CONTRABAND_LEVEL_NONE", "CONTRABAND_LEVEL_LOW", "CONTRABAND_LEVEL_MID",
            "CONTRABAND_LEVEL_HIGH", "CONTRABAND_LEVEL_CRITICAL"
        };

        // Saved together: previous native level string and integer, and the rank we wrote.
        private static TagState Record(GameItem item) => item.state.IsTag(Key) ? item.state.dict[Key] : null;
        private static void Forget(GameItem item)
        {
            // SaveItemNode retains disabled tags whose string or numeric payload is nonempty.
            item.state.dict.Remove(Key);
            item.modifiedState.dict.Remove(Key);
        }
        private static bool HasNativeShape(GameItem item) =>
            item.state.IsTag(ItemTag) && item.state.IsTag(Level) && item.state.IsTag(Type) && item.itemTypes.Contains(Type);

        private static bool Matches(GameItem item, TagState record)
        {
            if (record == null || !HasNativeShape(item)) return false;
            long applied = record.GetLong();
            if (applied < 1 || applied >= ranks.Length || Array.IndexOf(ranks, record.GetString()) < 0) return false;
            var native = item.state.dict[Level];
            return native.GetString() == ranks[applied] && native.GetInt() == applied &&
                item.IsTag(ItemTag) && item.GetTagReadonly(Level).GetString() == ranks[applied] &&
                item.GetTagReadonly(Level).GetInt() == applied;
        }

        internal static bool SameRecord(GameItem left, GameItem right)
        {
            var a = Record(left);
            var b = Record(right);
            return a == null || b == null ? a == b :
                a.GetInt() == b.GetInt() && a.GetLong() == b.GetLong() && a.GetString() == b.GetString();
        }

        private static void RepairIncompleteStatus(GameItem item, int required)
        {
            // A type alone is invisible to ContrabandHelper.IsContraband. Finish the native
            // legal shape without claiming an ambiguous old/foreign restriction for removal.
            string native = item.state.IsTag(Level) ? item.state.dict[Level].GetString() : "";
            string effective = item.IsTag(Level) ? item.GetTagReadonly(Level).GetString() : "";
            int nativeRank = Array.IndexOf(ranks, native);
            int effectiveRank = Array.IndexOf(ranks, effective);
            if ((!string.IsNullOrEmpty(native) && nativeRank < 0) || (!string.IsNullOrEmpty(effective) && effectiveRank < 0))
            {
                // An unknown level may have another owner's semantics. Make the boolean
                // restriction effective while leaving its string and integer payload intact.
                item.SetGameItemType(Type);
                item.EnableTag(ItemTag);
                return;
            }
            if (nativeRank >= required && effectiveRank <= nativeRank)
            {
                item.SetGameItemType(Type);
                item.EnableTag(ItemTag);
                return;
            }
            ContrabandHelper.InitContrabandItem(item, Math.Max(required, effectiveRank));
        }

        internal static void Project(GameItem item, int required)
        {
            var previous = Record(item);
            if (Matches(item, previous))
            {
                if (previous.GetLong() == required) return;
                Release(item);
            }
            else if (previous != null) Forget(item);

            string prior = ranks[0];
            int priorInt = 0;
            bool hasStatus = item.state.IsTag(ItemTag) || item.state.IsTag(Type) || item.itemTypes.Contains(Type) ||
                item.state.IsTag(Level) || item.IsTag(ItemTag) || item.IsTag(Level) || item.IsTag(Type);
            if (hasStatus)
            {
                if (!HasNativeShape(item))
                {
                    RepairIncompleteStatus(item, required);
                    return;
                }
                var native = item.state.dict[Level];
                int rank = Array.IndexOf(ranks, native.GetString());
                if (rank < 1 || item.GetTagReadonly(Level).GetString() != native.GetString())
                {
                    RepairIncompleteStatus(item, required);
                    return;
                }
                if (rank > required) return;
                // The vanilla loose-pill factory initializes the ordinary medium legal restriction.
                // Converting this particular medicine consumes that baseline along with its old ID.
                bool looseBaseline = item.identifier == MedicineCatalog.LoosePill && rank == 2 && native.GetInt() == 2;
                if (rank == required && !looseBaseline) return;
                if (!looseBaseline) { prior = native.GetString(); priorInt = native.GetInt(); }
            }
            ContrabandHelper.InitContrabandItem(item, required);
            item.ModifyTag(Key, t => t.Enable().SetString(prior).SetInt(priorInt).SetLong(required), true);
        }

        internal static void Release(GameItem item)
        {
            // 旧档没有归属记录时，违禁可能来自其他 MOD。有记录也要核对当前等级，保留后来写入的限制。
            var record = Record(item);
            if (record == null) return;
            if (Matches(item, record))
            {
                int prior = Array.IndexOf(ranks, record.GetString());
                if (prior == 0) ContrabandHelper.RemoveContrabandStatus(item);
                else
                {
                    ContrabandHelper.InitContrabandItem(item, prior);
                    item.ModifyTag(Level, t => t.SetInt(record.GetInt()), true);
                }
            }
            Forget(item);
        }

        internal static bool SuppressPremium(GameItem item)
        {
            if (item.identifier == MedicineCatalog.LoosePill && BrandCertification.Source(item) == MedicineOrigin.Unlicensed) return false;
            var record = Record(item);
            return Matches(item, record) && record.GetString() == ranks[0];
        }

        internal static void RemoveLoosePillPremium(GameItem item)
        {
            var record = Record(item);
            if (!Matches(item, record) || record.GetString() != ranks[0] || record.GetLong() != 2) return;
            var markup = item.FindItemFeatureByID("contrabandMidMarkUp");
            if (markup == null || markup.category != "contrabandMarkUp" || !PlayerStore.HasInstance) return;
            // Keep a replacement, a modified rate or a foreign feature in the same category.
            var standard = ItemFeatureList.ContrabandMidMarkUp();
            if (markup.featureType == standard.featureType && markup.GetValueStage() == standard.GetValueStage() &&
                !markup.isDisabled && !markup.useCondition && markup.customIntValue1 == 0 &&
                markup.GetActualValueModifier() == standard.GetActualValueModifier() &&
                markup.GetFakeValueModifier() == standard.GetFakeValueModifier() &&
                markup.GetPublicDisplay() == standard.GetPublicDisplay() && markup.GetActualDisplay() == standard.GetActualDisplay())
                item.itemFeatures.Remove(markup);
        }
    }
}
