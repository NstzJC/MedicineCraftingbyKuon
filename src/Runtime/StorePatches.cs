using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    // The loader runs PatchAll before IMod.Init. Only the network definitions
    // and the main-menu settings window use class-level HarmonyPatch attributes.
    internal static class StorePatches
    {
        private static readonly Dictionary<string, PatchBatch> installed = new Dictionary<string, PatchBatch>(StringComparer.Ordinal);
        private static bool inGame, inventoryReady;
        internal static bool SplitFailed { get; private set; }
        internal static bool StackFailed { get; private set; }
        private static bool buyerFailed, inspectionFailed, priceFailed;
        internal static bool MarkingFailed { get; private set; }
        internal static bool WaitingForLocale { get; private set; }
        private static Harmony Owner => ModLoader.Mods?.Find(mod => mod.Manifest?.ID == Entry.Id && mod.IsEnabled)?.HarmonyInstance;

        internal static void OnDifficultyApplied()
        {
            inGame = true;
            inventoryReady = false;
            WaitingForLocale = true;
            InstallEarlyGroups();
        }

        internal static void OnInventoryReady()
        {
            if (!inGame) OnDifficultyApplied();
            InstallEarlyGroups(); // Retry unavailable targets once the inventory exists.
            Install(Tooltip);
            Install(Expansion);
            Install(InventoryViews);
            Install(ModuleTooltip);
            Install(Inspection);
            Install(LabelProtection);
            // Install independently: rolling back a broken selector must leave checkout protected.
            Install(ExchangePaymentGuard);
            Install(ExchangePreviewGuard);
            Install(ImmunivaxExchange);
            inventoryReady = true;
            if (!WaitingForLocale) InstallFinisherWindow();
        }

        private static void InstallFinisherWindow()
        {
            Install(FinisherWindow);
            var ui = ChemFinisherUIManager.Instance;
            if (ui != null && ui.UIPanel != null && ui.UIPanel.activeSelf)
                ProductionGuards.RefreshChoices(ui);
        }

        internal static void InstallLocalized()
        {
            if (!inGame) return;
            if (inventoryReady && WaitingForLocale) InstallFinisherWindow();
            WaitingForLocale = false;
            // Installing this prefix alone runs the native recipe type initializer on Mono.
            bool recipePermit = Install(OutputEligibility);
            Fallback(!recipePermit, MachinePermit, "saved finisher selections can bypass recipe permission");
            // Rev13 安装水质补丁时就会缓存原版水质名称，提前安装会让中文或俄文开局沿用英文。
            Install(LiquidChanges);
            Install(Confrontation);
            // Patching the labeler's option builder can initialize the shared localized grade table.
            Install(PurityPricing);
            Install(PurityDisplay);
        }

        internal static void Reset()
        {
            // The loader removes this owner's patches after OnDisable.
            installed.Clear();
            SplitFailed = StackFailed = buyerFailed = inspectionFailed = priceFailed = false;
            MarkingFailed = inGame = inventoryReady = WaitingForLocale = false;
        }

        private static void InstallEarlyGroups()
        {
            Install(SavedEquipmentAppearance);
            Install(ChemicalType);
            // 拆堆和合堆分开回滚。即使拆堆时无法复制批次，合堆检查仍要拦住不同批次。
            StackFailed = !Install(Stacking);
            SplitFailed = !Install(Splitting);
            Fallback(StackFailed || SplitFailed, Transfer, "inventory transfer may change a medicine batch");
            Fallback(StackFailed, FastStack, "fast stacking can merge different medicine batches");
            Install(OriginalFactories);
            Install(CounterfeitOrigin);
            InstallIngredientFactories();
            Install(DrugEffects);
            bool refusal = Install(Refusal);
            bool purchase = Install(Purchase);
            bool dialogue = Install(BuyerDialogue);
            buyerFailed = !refusal || !purchase || !dialogue;
            inspectionFailed = !Install(InspectionRules);
            priceFailed = !Install(Pricing);
            bool tradeFault = buyerFailed || inspectionFailed || priceFailed;
            Fallback(tradeFault, SaleEligibility, "a medicine offer can reach the checkout");
            Fallback(tradeFault, SaleCommit, "direct medicine sales can change cash and ownership");
            Install(Chemist);
            Install(ChemistPrice);
            Install(SmugglerStock);
            Install(FinisherSelection);
            bool marked = Install(OutputMarking);
            // A visible recipe must not emit an unmarked item that looks factory-made.
            MarkingFailed = !marked;
            if (MarkingFailed) ChemistryRegistry.RemoveUnmarkedPatentRecipes();
            InstallReactions();
            Install("Blender.GelMash", b => b.Add(GelBlender.ProcessingLoop(), typeof(GelBlender), hooks: Hooks.Transpiler));
            Install(ConsumeSynaprest);
        }

        private static void SavedEquipmentAppearance(PatchBatch batch) =>
            batch.Add(typeof(SaveManager), "DecodeNodesInternal", typeof(SavedEquipmentSprite), hooks: Hooks.Transpiler);

        private static void ChemicalType(PatchBatch batch) =>
            batch.Add(typeof(TypeHelper), "GetTypeDisplayName", typeof(ChemicalTypeLabel), hooks: Hooks.Prefix);

        private static void Stacking(PatchBatch batch) =>
            batch.Add(typeof(GameItem), "MayStack", typeof(CertificateStackProtection));
        private static void Splitting(PatchBatch batch) =>
            batch.Add(typeof(GameItem), nameof(GameItem.GetSplitItem), typeof(SplitMedicineBatch));
        private static void Transfer(PatchBatch batch) =>
            batch.Add(typeof(SlotMarker), nameof(SlotMarker.TryAcceptOnce), typeof(InventoryTransferGuard), hooks: Hooks.Transpiler);
        private static void FastStack(PatchBatch batch) =>
            batch.Add(typeof(GameGridScrollableInventory), "FastStackUnchecked", typeof(FastStackGuard), hooks: Hooks.Transpiler);
        private static void MachinePermit(PatchBatch batch) =>
            batch.Add(typeof(MachineChemFinisher), nameof(MachineChemFinisher.CanOutput), typeof(MachinePermitGuard), hooks: Hooks.Prefix);

        private static void OriginalFactories(PatchBatch batch) =>
            batch.Add(typeof(DirectoryMaster), nameof(DirectoryMaster.Item), typeof(OriginalMedicineFactory), new[] { typeof(string), typeof(bool) });
        private static void CounterfeitOrigin(PatchBatch batch) =>
            batch.Add(typeof(InsInjectorHelper), nameof(InsInjectorHelper.SetCounterfeit), typeof(CounterfeitImmunivaxOrigin));

        private static void InstallIngredientFactories()
        {
            Install("Factory.ImmunivaxInjector", b => b.Add(typeof(MedsItemDirectory), "ImmunivaxInjector", typeof(Immunivax)));
            Install("Factory.Injector", b => b.Add(typeof(MedsItemDirectory), "Injector", typeof(Oxymo)));
        }

        private static void DrugEffects(PatchBatch batch)
        {
            batch.Add(typeof(SoldItem), "GetGameItem", typeof(DrugSaleFeedback));
            batch.Add(typeof(ChemicalFeedbackHelper), "IsSynaprest", typeof(SoldBlackInjectorEffect));
        }

        internal static bool TradeBlocked(GameItem item)
        {
            if ((!buyerFailed && !inspectionFailed && !priceFailed) || !TradeAdapter.IsOfferedMedicine(item)) return false;
            if (buyerFailed) return true;
            if (!BrandCertification.CanLoad(item)) return false;
            var status = BrandCertification.Status(item);
            return priceFailed && status == Certification.Pending ||
                inspectionFailed && status != Certification.Pending && status != Certification.Correct;
        }

        private static void Pricing(PatchBatch batch)
        {
            batch.Add(typeof(ContrabandHelper), nameof(ContrabandHelper.ApplyContrabandFeature), typeof(PendingContrabandPremium), hooks: Hooks.Prefix);
            batch.Add(typeof(ItemFeature), nameof(ItemFeature.GetCurrentValueMod), typeof(PendingMedicineQuote));
        }
        private static void PurityPricing(PatchBatch batch)
        {
            batch.Add(typeof(ChemicalProductHelper), nameof(ChemicalProductHelper.SetPurityFeature), typeof(PurityFeatureOwner),
                new[] { typeof(GameItem), typeof(ItemCondition), typeof(ItemCondition) });
            batch.Add(typeof(ItemFeature), nameof(ItemFeature.GetCurrentValueMod), typeof(MedicinePurityPricing));
        }

        private static void PurityDisplay(PatchBatch batch)
        {
            batch.Add(typeof(ItemFeature), nameof(ItemFeature.GetActualValueModifier), typeof(PurityActualDisplay));
            batch.Add(typeof(ItemFeature), nameof(ItemFeature.GetFakeValueModifier), typeof(PurityPublicDisplay));
            batch.Add(typeof(ItemFeature), nameof(ItemFeature.GetFormattedActualModifier), typeof(PurityDirectActualDisplay), hooks: Hooks.Transpiler);
            batch.Add(typeof(ItemFeature), nameof(ItemFeature.GetExposedString), typeof(PurityDirectActualDisplay), hooks: Hooks.Transpiler);
            batch.Add(typeof(LabelerElement), nameof(LabelerElement.InitElement), typeof(PurityLabelerDisplay), hooks: Hooks.Transpiler);
            batch.Add(typeof(LabelerElement), nameof(LabelerElement.CreateOptionList), typeof(PurityLabelerDisplay), hooks: Hooks.Transpiler);
        }
        private static void InspectionRules(PatchBatch batch)
        {
            batch.Add(typeof(StoreClient), nameof(StoreClient.CanClientExposeThisFeature), typeof(CertificationInspection));
            batch.Add(typeof(StoreClient), nameof(StoreClient.ClientExposeFeature), typeof(CustomerExposedMedicine));
        }
        private static readonly Type[] offerArgs = { typeof(GameItem), typeof(bool) };
        private static void Refusal(PatchBatch batch) =>
            batch.Add(typeof(StoreClient), "IsClientRefusingItem", typeof(MedicineRefusal), offerArgs, Hooks.Prefix);
        private static void Purchase(PatchBatch batch) =>
            batch.Add(typeof(StoreClient), "IsClientBuyingThisItem", typeof(MedicineBuyer), offerArgs, Hooks.Prefix);
        private static void BuyerDialogue(PatchBatch batch) =>
            batch.Add(AccessTools.PropertyGetter(typeof(StoreClient), nameof(StoreClient.willAcceptItem)), typeof(MedicineBuyerDialogue));
        private static void SaleEligibility(PatchBatch batch) =>
            batch.Add(typeof(PlayerStore), nameof(PlayerStore.CanSellThisItem), typeof(SaleEligibilityGuard), hooks: Hooks.Prefix);
        private static void SaleCommit(PatchBatch batch) =>
            batch.Add(typeof(PlayerStore), nameof(PlayerStore.SellItem), typeof(SaleCommitGuard), hooks: Hooks.Prefix);

        private static void Chemist(PatchBatch batch) =>
            batch.Add(typeof(StoreClientListSpec), "CreateRetiredChemist", typeof(RetiredChemistExpansion));
        private static void ChemistPrice(PatchBatch batch) =>
            batch.Add(typeof(GameItem), nameof(GameItem.GetNegociatedValue), typeof(ChemistOfferPrice));

        private static void SmugglerStock(PatchBatch batch) =>
            batch.Add(SmugglerChipStock.TargetMethod(), typeof(SmugglerChipStock), hooks: Hooks.Transpiler);

        private static void OutputEligibility(PatchBatch batch) =>
            batch.Add(typeof(ChemFinisherRecipe), "CanOutput", typeof(FinisherRecipeGuard), hooks: Hooks.Prefix);

        private static void FinisherSelection(PatchBatch batch)
        {
            batch.Add(typeof(ChemFinisherUIManager), "OnChemRecipeSelected", typeof(FinisherSelectionGuard), hooks: Hooks.Prefix);
            batch.Add(typeof(ChemFinishElement), "OnButtonClick", typeof(FinisherElementGuard), hooks: Hooks.Prefix);
        }

        private static void OutputMarking(PatchBatch batch) =>
            batch.Add(typeof(MachineChemFinisher), nameof(MachineChemFinisher.IntroduceImpurity), typeof(FinisherOutputMarking));
        private static void ConsumeSynaprest(PatchBatch batch) =>
            batch.Add(typeof(ConsumableHelper), "InitSynaprest", typeof(SynaprestPurity));

        private static void InstallReactions()
        {
            // Rev13 的热处理会消耗塞纳普斯所需的微生物，中和反应会消耗奥西莫所需的酸。
            // 把反应统一移到步进末尾会改变产量，还会晚于原版 OnLiquidChanged 通知。
            Install("Reaction.Oxymo", b => b.Add(typeof(ChemicalHelper), "HandleDreamCapExtractDegradation", typeof(OxymoReaction)));
            Install("Reaction.Phagimycin", b => b.Add(typeof(ChemicalHelper), "HandleNightmareCapExtractDegradation", typeof(PhagimycinReaction)));
            Install("Reaction.Immunivax", b => b.Add(typeof(ChemicalHelper), "HandleMethylolHeatReaction", typeof(ImmunivaxReaction)));
            Install("Reaction.Salve", b => b.Add(typeof(ChemicalHelper), nameof(ChemicalHelper.HandleProteinPrecipitation), typeof(SalveReaction)));
            Install("Reaction.Synaprest", b => b.Add(typeof(ChemicalHelper), nameof(ChemicalHelper.HandleMicrobeHeat), typeof(SynaprestReaction), hooks: Hooks.Prefix | Hooks.Postfix));
        }

        private static void Tooltip(PatchBatch batch) =>
            batch.Add(typeof(GameItemElement), "GetTooltipBasic", typeof(MedicineTooltipHeader), hooks: Hooks.Transpiler);
        private static void Expansion(PatchBatch batch) =>
            batch.Add(typeof(MaterialDirectory), nameof(MaterialDirectory.CanIngotTarget), typeof(CertifierIngotTarget));
        private static void InventoryViews(PatchBatch batch) =>
            batch.Add(typeof(GameItemElement), nameof(GameItemElement.Destroy), typeof(InventoryViewDestroyed));
        private static void ModuleTooltip(PatchBatch batch) =>
            batch.Add(typeof(MachineryHelper), nameof(MachineryHelper.AddTooltipModuleBonus), typeof(MachineBonusTooltip), hooks: Hooks.Prefix);
        private static void Inspection(PatchBatch batch) =>
            batch.Add(typeof(InspectionUIManager), "CanOpenConfrontPanel", typeof(ImmunivaxInspection), hooks: Hooks.Prefix);
        private static void LabelProtection(PatchBatch batch) =>
            batch.Add(typeof(LabelerHelper), "CanEditLabel", typeof(CertificateLabelProtection), hooks: Hooks.Prefix);
        internal static bool ExchangeFiltersReady =>
            installed.TryGetValue(nameof(ImmunivaxExchange), out var batch) && batch.StillInstalled();

        // 1.0.1 split payment from preview. A missing selection method alone cannot
        // establish that this is a legacy host.
        private static bool SeparatePayment =>
            AccessTools.DeclaredMethod(typeof(ExchangeBarter), "TryAccept") != null ||
            AccessTools.DeclaredMethod(typeof(ExchangeBarter), "CanPay") != null ||
            AccessTools.DeclaredMethod(typeof(ExchangeBarter), "FindPayment") != null;

        private static void ExchangePaymentGuard(PatchBatch batch)
        {
            bool split = SeparatePayment;
            var args = split ? new[] { typeof(bool) } : Type.EmptyTypes;
            batch.Add(typeof(ExchangeBarter), split ? "TryAccept" : nameof(ExchangeBarter.Accept),
                typeof(ImmunivaxPaymentGuard), args, Hooks.Prefix);
            batch.Add(typeof(ExchangeBarter), split ? "CanPay" : nameof(ExchangeBarter.CanAccept),
                typeof(ImmunivaxPaymentGuard), args, Hooks.Prefix);
        }

        private static void ExchangePreviewGuard(PatchBatch batch) =>
            batch.Add(typeof(ExchangeBarter), nameof(ExchangeBarter.GetRequiredItems), typeof(ImmunivaxPreviewGuard), hooks: Hooks.Prefix);

        private static void ImmunivaxExchange(PatchBatch batch)
        {
            if (SeparatePayment)
                batch.Add(typeof(ExchangeBarter), "FindPayment", typeof(ImmunivaxBarter), new[] { typeof(bool) }, Hooks.Transpiler);
            batch.Add(typeof(ExchangeBarter), nameof(ExchangeBarter.GetRequiredItems), typeof(ImmunivaxBarter), hooks: Hooks.Transpiler);
        }
        private static void FinisherWindow(PatchBatch batch) =>
            batch.Add(typeof(ChemFinisherUIManager), "OpenUI", typeof(FinisherOptionsGuard));

        private static void LiquidChanges(PatchBatch batch)
        {
            // 原版倒液时通知来源瓶，反应后则走 OnLiquidChanged。漏掉任一路径都可能留下旧批次余量。
            batch.Add(typeof(WaterFeatureHelper), nameof(WaterFeatureHelper.OnLiquidContainerPourOutOf), typeof(ReactionBatchContentsChanged));
            batch.Add(typeof(WaterFeatureHelper), nameof(WaterFeatureHelper.OnLiquidChanged), typeof(ReactionBatchContentsChanged));
        }
        private static void Confrontation(PatchBatch batch) =>
            batch.Add(typeof(ItemFeature), nameof(ItemFeature.CreateCustomerConfrontDialog), typeof(BrandConfrontation), hooks: Hooks.Prefix);

        private static bool Install(Action<PatchBatch> register) => Install(register.Method.Name, register);

        private static void Fallback(bool needed, Action<PatchBatch> register, string risk)
        {
            if (needed)
            {
                if (!Install(register)) Entry.Warn("Unavailable protection: " + risk);
            }
            else if (installed.TryGetValue(register.Method.Name, out var batch))
            {
                batch.RollBack();
                installed.Remove(register.Method.Name);
            }
        }

        private static bool Install(string group, Action<PatchBatch> register)
        {
            if (installed.TryGetValue(group, out var previous))
            {
                if (previous.StillInstalled()) return true;
                previous.RollBack();
                installed.Remove(group);
            }
            var harmony = Owner;
            if (harmony == null) return false;
            var batch = new PatchBatch(harmony);
            try
            {
                register(batch);
                installed.Add(group, batch);
                return true;
            }
            catch (Exception error)
            {
                Entry.Warn("Could not install " + group + ": " + error);
                batch.RollBack();
                return false;
            }
        }

        [Flags]
        private enum Hooks { Prefix = 1, Postfix = 2, Transpiler = 4, Finalizer = 8 }

        private sealed class PatchBatch
        {
            private readonly Harmony harmony;
            private readonly List<(MethodBase target, HarmonyMethod prefix, HarmonyMethod postfix,
                HarmonyMethod transpiler, HarmonyMethod finalizer)> bindings = new();

            internal PatchBatch(Harmony harmony) => this.harmony = harmony;

            internal void Add(Type originalType, string method, Type patch, Type[] parameters = null, Hooks hooks = Hooks.Postfix)
            {
                var original = ModReflect.Target(originalType, method, parameters);
                if (original?.DeclaringType != originalType) throw new MissingMethodException(originalType.FullName, method);
                Add(original, patch, hooks);
            }

            internal void Add(MethodBase original, Type patch, Hooks hooks = Hooks.Postfix)
            {
                if (original == null) throw new MissingMethodException("Missing target for " + patch.FullName);
                HarmonyMethod Hook(Hooks kind) => (hooks & kind) == 0 ? null :
                    new HarmonyMethod((MethodInfo)ModReflect.Target(patch, kind.ToString()));
                var prefix = Hook(Hooks.Prefix);
                var postfix = Hook(Hooks.Postfix);
                var transpiler = Hook(Hooks.Transpiler);
                var finalizer = Hook(Hooks.Finalizer);
                bindings.Add((original, prefix, postfix, transpiler, finalizer));
                harmony.Patch(original, prefix, postfix, transpiler, finalizer);
            }

            internal bool StillInstalled()
            {
                foreach (var binding in bindings)
                {
                    var info = Harmony.GetPatchInfo(binding.target);
                    if (info == null) return false;
                    if (!Present(binding.prefix, info.Prefixes) || !Present(binding.postfix, info.Postfixes) ||
                        !Present(binding.transpiler, info.Transpilers) || !Present(binding.finalizer, info.Finalizers)) return false;
                }
                return true;
            }

            private bool Present(HarmonyMethod expected, IEnumerable<Patch> patches)
            {
                if (expected == null) return true;
                foreach (var patch in patches)
                    if (patch.owner == harmony.Id && patch.PatchMethod == expected.method) return true;
                return false;
            }

            internal void RollBack()
            {
                foreach (var binding in bindings)
                {
                    var info = Harmony.GetPatchInfo(binding.target);
                    if (info == null) continue;
                    // Pricing and PurityPricing share a target and owner. Remove only this group's callbacks.
                    void Remove(HarmonyMethod hook, IEnumerable<Patch> patches)
                    {
                        if (hook != null && Present(hook, patches)) harmony.Unpatch(binding.target, hook.method);
                    }
                    // Postfixes and finalizers can read __state supplied by the prefix.
                    Remove(binding.finalizer, info.Finalizers);
                    Remove(binding.postfix, info.Postfixes);
                    Remove(binding.transpiler, info.Transpilers);
                    Remove(binding.prefix, info.Prefixes);
                }
            }
        }
    }
}
