using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    [HarmonyPatch(typeof(StoreClient), nameof(StoreClient.CanClientExposeThisFeature))]
    internal static class CertificationInspection
    {
        internal static bool Detects(StoreClient client, Certification status)
        {
            if (client == null) return false;
            switch (status)
            {
                case Certification.Wrong: return true;
                case Certification.WrongIsotope:
                case Certification.Flawed: return client.CanExposeChem;
                case Certification.Poor: return client.canClientExposeFeature?.Invoke(new ItemFeature("CATEGORY_GENUINE_CIGARETTE"), client) == true;
                default: return false;
            }
        }
        private static void Postfix(StoreClient __instance, ItemFeature itemFeature, ref bool __result)
        {
            if (!Entry.Enabled || !BrandCertification.IsDefect(itemFeature)) return;
            var grade = itemFeature.identifier == BrandCertification.FeatureId ? Certification.Wrong
                : itemFeature.identifier == BrandCertification.WrongIsotopeFeature ? Certification.WrongIsotope
                : itemFeature.identifier == BrandCertification.FlawedFeature ? Certification.Flawed
                : Certification.Poor;
            __result = !itemFeature.isDisabled && !itemFeature.IsExposed() && Detects(__instance, grade);
        }
    }

    [HarmonyPatch(typeof(StoreClient), nameof(StoreClient.ClientExposeFeature))]
    internal static class CustomerExposedMedicine
    {
        // Vanilla enumerates the feature list while showing the dialog and applying reputation.
        // Removing its feature inside that enumeration would invalidate the enumerator.
        private static void Postfix(GameItem __0)
        {
            if (Entry.Enabled && BrandCertification.CanLoad(__0) &&
                __0.itemFeatures.Any(f => BrandCertification.IsDefect(f) && f.IsExposed()))
            {
                BrandCertification.RemovePrint(__0);
                NegociationUIManager.Instance?.RefreshUI();
            }
        }
    }

    [HarmonyPatch(typeof(ItemFeature), nameof(ItemFeature.GetCurrentValueMod))]
    internal static class UnlicensedQuote
    {
        private static void Postfix(ItemFeature __instance, ref int __result)
        {
            if (!Entry.Enabled || __instance.identifier != BrandCertification.PendingFeatureId || !PlayerStore.HasInstance) return;
            var buyer = PlayerStore.Instance.currentClientInstance?.GetClientBlueprint();
            if (buyer != null && !buyer.isSecurity && buyer.clientFaction != "FACTION_UPPER_LEVEL" && buyer.CanExposeChem &&
                (buyer.IsClientBuying() || buyer.clientIntent == StoreClient.ClientIntent.BARTER)) __result = -25;
        }
    }

    [HarmonyPatch]
    internal static class SmugglerChipStock
    {
        private static readonly FieldInfo pool = AccessTools.Field(typeof(StoreClientListSupplier), "HYPERTECH_SMUGGLER_STOCK");

        // The supplier factory binds its stock and report actions. Follow only its own
        // delegates and identify the stock action by the vanilla pool it reads.
        private static MethodBase TargetMethod()
        {
            var factory = AccessTools.Method(typeof(StoreClientListSupplier), nameof(StoreClientListSupplier.CreateHypertechSmuggler));
            return PatchProcessor.GetOriginalInstructions(factory)
                .Where(i => i.opcode == OpCodes.Ldftn)
                .Select(i => i.operand).OfType<MethodInfo>().Distinct()
                .Single(method => PatchProcessor.GetOriginalInstructions(method).Any(i => i.LoadsField(pool)));
        }

        private static string[] Stock(string[] normal) => Entry.Enabled && !normal.Contains(CertificationSupplies.ChipId)
            ? normal.Concat(new[] { CertificationSupplies.ChipId }).ToArray() : normal;
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var i in instructions)
            {
                yield return i;
                if (i.LoadsField(pool))
                    yield return CodeInstruction.Call(typeof(SmugglerChipStock), nameof(Stock));
            }
        }
    }

    [HarmonyPatch(typeof(SoldItem), nameof(SoldItem.TrackItem))]
    internal static class CertificationSale
    {
        internal const string Sale = "PE_CERT_SALE";
        internal const string Done = "PE_CERT_SALE_SETTLED";
        internal const string NoEvidence = "PE_CERT_NO_EVIDENCE";
        private static void Prefix(GameItem __0, StoreClient __1, int __2)
        {
            if (!Entry.Enabled || !BrandCertification.CanLoad(__0) || __1 == null) return;
            var grade = BrandCertification.Status(__0);
            if (!CertificationInspection.Detects(__1, grade)) return;
            // The sold bag serializes this exact item. SoldItem stores its ID, buyer, faction and actual price.
            __0.ModifyTag(Sale, t => t.Enable().SetInt(__0.unitCount).SetString(grade.ToString()));
            __0.DisableTag(Done, true);
            if (__1.isNoContributeToEvidence) __0.EnableTag(NoEvidence, true);
            else __0.DisableTag(NoEvidence, true);
        }
        internal static bool Pending(GameItem item) => item != null && item.IsTag(Sale) && !item.IsTag(Done);
    }

    [HarmonyPatch(typeof(SoldItem), nameof(SoldItem.SelectEligibleChemicalItem))]
    internal static class CertificateFeedbackSelection
    {
        [ThreadStatic] internal static bool Selecting;
        private static void Prefix() => Selecting = true;
        private static void Finalizer() => Selecting = false;
    }
    [HarmonyPatch(typeof(ChemicalFeedbackHelper), nameof(ChemicalFeedbackHelper.GetItemFeedbackLevel))]
    internal static class CertificateFeedbackWeight
    {
        private static void Postfix(GameItem __0, ref int __result)
        {
            if (Entry.Enabled && CertificateFeedbackSelection.Selecting && CertificationSale.Pending(__0))
                __result = Math.Max(1, __result);
        }
    }

    [HarmonyPatch(typeof(ChemicalFeedbackHelper), nameof(ChemicalFeedbackHelper.GenerateReaction))]
    internal static class CertificateFeedback
    {
        [ThreadStatic] internal static SoldItem RefundSale;
        [ThreadStatic] private static bool reportable;
        private static void Finalizer() { RefundSale = null; reportable = false; }

        private static void Merge(GameItem item, SoldItem sale, List<string> lines, ref bool mayVisit,
            ref bool compensation, ref bool returnsToBuy, ref int reputation)
        {
            if (!Entry.Enabled || !CertificationSale.Pending(item)) return;
            reportable = !item.IsTag(CertificationSale.NoEvidence) && ChemicalFeedbackHelper.CanReport(item, sale);
            var record = item.GetTagReadonly(CertificationSale.Sale);
            string grade = record.GetString();
            string defect = grade == Certification.Wrong.ToString() ? L.T("sale_defect_wrong", "厂标与专利企业不符")
                : grade == Certification.WrongIsotope.ToString() ? L.T("sale_defect_wrong_iso", "同位素与专利厂牌不符")
                : grade == Certification.Poor.ToString() ? L.T("sale_defect_poor", "包装仅有仿印厂标，缺乏有效认证")
                : L.T("sale_defect_flawed", "企业认证记录不全");
            lines.Add(L.T("sale_feedback_line", "{0}（{1}件）{2}。", sale.itemName, record.GetInt(), defect));
            item.EnableTag(CertificationSale.Done);
            BrandCertification.RemovePrint(item);
            RefundSale = sale;
            mayVisit = sale.CanReturn;
            compensation = false;
            returnsToBuy = false;
            reputation = Math.Min(reputation, -4);
        }

        private static void Note(List<string> lines, SoldItem sale, int reputation)
        {
            ChemicalFeedbackHelper.QueueHandnoteFeedback(lines, sale, reputation);
            if (!ReferenceEquals(sale, RefundSale) || !reportable) return;
            var sec = PlayerStore.Instance.secData;
            var category = sale.GetGameItem().IsGameItemType("SUBSTANCE") ? "DRUG_TRAFFICKING" : "CONTRABAND_TRAFFICKING";
            sec.CommitCrime(category, sec.ApplyCrimeModifier(sale.factionId, sale.soldPrice));
        }

        // Join vanilla after it has evaluated the actual medicine, just before it selects note/return/visit.
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var locals = original?.GetMethodBody()?.LocalVariables;
            if (locals == null || locals.Count <= 6 ||
                locals[0].LocalType != typeof(List<string>) ||
                locals[3].LocalType != typeof(bool) || locals[4].LocalType != typeof(bool) ||
                locals[5].LocalType != typeof(bool) || locals[6].LocalType != typeof(int))
                throw new InvalidOperationException("原版药物售后局部变量布局已变化");
            var code = instructions.ToList();
            int branch = code.FindIndex(i => i.LoadsField(AccessTools.Field(typeof(SoldItem), nameof(SoldItem.CanReturnAsBuyer)))) - 3;
            if (branch < 0 || !code[branch].IsLdloc() || code[branch + 2].opcode != OpCodes.Ldarg_1)
                throw new InvalidOperationException("未找到原版药物售后分流");
            var visit = AccessTools.Method(typeof(ChemicalFeedbackHelper), nameof(ChemicalFeedbackHelper.QueueFeedbackClient));
            var note = AccessTools.Method(typeof(ChemicalFeedbackHelper), nameof(ChemicalFeedbackHelper.QueueHandnoteFeedback));
            for (int n = 0; n < code.Count; n++)
            {
                var i = code[n];
                if (n == branch)
                {
                    var first = new CodeInstruction(OpCodes.Ldarg_0);
                    i.MoveLabelsTo(first);
                    yield return first;
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Ldloc_0);
                    for (byte index = 3; index <= 6; index++) yield return new CodeInstruction(OpCodes.Ldloca_S, index);
                    yield return CodeInstruction.Call(typeof(CertificateFeedback), nameof(Merge));
                }
                if (i.Calls(visit)) i.operand = AccessTools.Method(typeof(CertificationClaims), nameof(CertificationClaims.Queue));
                if (i.Calls(note)) i.operand = AccessTools.Method(typeof(CertificateFeedback), nameof(Note));
                yield return i;
            }
        }
    }

    // The vanilla feedback queue holds live dialogues and is excluded from ES3 serialization.
    // Only outstanding certification claims are stored; the callbacks are reconstructed on load.
    internal static class CertificationClaims
    {
        private const string Prefix = "certificate_refund_v2_";
        private sealed class Claim
        {
            public SoldItem Sale;
            public int Units, Reputation;
            public List<string> Lines;
            internal string Key => Prefix + Sale.itemUniqueId;
        }
        private static readonly ConditionalWeakTable<StoreClient, Claim> live = new ConditionalWeakTable<StoreClient, Claim>();

        internal static void Queue(SoldItem sale, List<SoldItem> related, List<string> lines, bool compensation, int reputation)
        {
            if (!ReferenceEquals(CertificateFeedback.RefundSale, sale))
            {
                ChemicalFeedbackHelper.QueueFeedbackClient(sale, related, lines, compensation, reputation);
                return;
            }
            var claim = new Claim { Sale = sale, Units = sale.GetGameItem().unitCount, Reputation = reputation, Lines = lines };
            if (ModHelper.HasModData(Entry.Id, claim.Key)) return;
            var client = Create(claim);
            ModHelper.SetModData(Entry.Id, claim.Key, JsonConvert.SerializeObject(claim));
            PlayerStore.Instance.storeClientManager.chemicalFeedbackStack.Add(client);
        }

        private static StoreClient Create(Claim claim)
        {
            var prior = CertificateFeedback.RefundSale;
            try
            {
                CertificateFeedback.RefundSale = claim.Sale;
                var client = StoreClientListSpec.CreateChemicalFeedbackClient(claim.Sale, new List<SoldItem>(), claim.Lines, false, claim.Reputation);
                live.Add(client, claim);
                client.OnDismiss += () => ModHelper.RemoveModData(Entry.Id, claim.Key);
                return client;
            }
            finally { CertificateFeedback.RefundSale = prior; }
        }

        internal static Action GuardDecision(Action original, SoldItem sale)
        {
            if (original == null || !ReferenceEquals(CertificateFeedback.RefundSale, sale)) return original;
            string key = Prefix + sale.itemUniqueId;
            return () => { if (ModHelper.RemoveModData(Entry.Id, key)) original(); };
        }

        internal static void Restore()
        {
            if (!PlayerStore.HasInstance) return;
            var store = PlayerStore.Instance;
            var manager = store.storeClientManager;
            if (manager?.clientStack == null || manager.chemicalFeedbackStack == null) return;
            var existing = new HashSet<string>();
            foreach (var client in manager.clientStack.Concat(manager.chemicalFeedbackStack)
                .Concat(new[] { store.currentClientInstance?.GetClientBlueprint() }))
                if (client != null && live.TryGetValue(client, out var record)) existing.Add(record.Key);
            foreach (string key in ModHelper.GetModDataKeys(Entry.Id).Where(k => k.StartsWith(Prefix, StringComparison.Ordinal)))
            {
                if (existing.Contains(key)) continue;
                Claim claim;
                try { claim = JsonConvert.DeserializeObject<Claim>(ModHelper.GetModData(Entry.Id, key)); }
                catch (JsonException ex)
                {
                    Entry.Warn("无法读取售后记录 " + key + "：" + ex.Message);
                    continue;
                }
                if (claim?.Sale == null || claim.Lines == null || claim.Key != key) continue;
                var client = Create(claim);
                if (store.storeState == PlayerStore.StoreState.OPEN) manager.AddClient(client);
                else manager.chemicalFeedbackStack.Add(client);
            }
        }
    }

    [HarmonyPatch(typeof(StoreClientListSpec), nameof(StoreClientListSpec.CreateChemicalFeedbackClient))]
    internal static class CertificationRefundAmount
    {
        private static int Amount(int normal, SoldItem sale) => ReferenceEquals(CertificateFeedback.RefundSale, sale)
            ? (int)Math.Round(sale.soldPrice / 2.0, MidpointRounding.ToEven) : normal;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            // The dialog, affordability check and cash transfer all read this captured amount.
            var setEndAction = AccessTools.Method(typeof(Dialogue), nameof(Dialogue.SetEndAction));
            string lastDialogueKey = null;
            int guarded = 0;
            foreach (var i in instructions)
            {
                if (i.opcode == OpCodes.Ldstr && i.operand is string key) lastDialogueKey = key;
                if (i.Calls(setEndAction) &&
                    (lastDialogueKey == "dialog_chem_feedback_goodbye" || lastDialogueKey == "dialog_chem_feedback_refuse_client"))
                {
                    guarded++;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return CodeInstruction.Call(typeof(CertificationClaims), nameof(CertificationClaims.GuardDecision));
                }
                if (i.opcode == OpCodes.Stfld && i.operand is FieldInfo field && field.Name == "refundAmount")
                {
                    var sale = new CodeInstruction(OpCodes.Ldarg_0);
                    i.MoveLabelsTo(sale);
                    yield return sale;
                    yield return CodeInstruction.Call(typeof(CertificationRefundAmount), nameof(Amount));
                }
                yield return i;
            }
            if (guarded != 2) throw new InvalidOperationException("未找到原版药物售后退款决策回调");
        }
    }
}
