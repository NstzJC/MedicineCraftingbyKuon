using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine.Localization.Settings;

namespace MedicineCraftingbyKuon
{
    // The loader runs PatchAll before IMod.Init. Only the network definitions
    // and the main-menu settings window use class-level HarmonyPatch attributes.
    internal static class StorePatches
    {
        private static readonly HashSet<string> installed = new HashSet<string>(StringComparer.Ordinal);
        private static bool inGame;
        internal static bool MarkingFailed { get; private set; }
        internal static bool WaitingForLocale { get; private set; }
        private static Harmony Owner => ModLoader.Mods?.Find(mod => mod.Manifest?.ID == Entry.Id && mod.IsEnabled)?.HarmonyInstance;

        internal static void OnDifficultyApplied()
        {
            inGame = true;
            WaitingForLocale = true;
            // The native finisher caches localized names before the inventory exists.
            ChemistryRegistry.RememberNativeNames();
            InstallEarlyGroups();
            TryInstallLocalized();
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
            Install(FinisherWindow);
            var ui = ChemFinisherUIManager.Instance;
            if (ui != null && ui.UIPanel != null && ui.UIPanel.activeSelf)
                ProductionGuards.RefreshChoices(ui);
        }

        internal static void TryInstallLocalized(bool acceptCurrent = false)
        {
            if (!inGame) return;
            if (WaitingForLocale)
            {
                if (!LocalizationSettings.InitializationOperation.IsDone) return;
                string actual = LocHelper.GetCurrentLocaleCode();
                if (string.IsNullOrWhiteSpace(actual) || (!acceptCurrent &&
                    !string.Equals(actual, LocHelper.ResolveStartupLocale(), StringComparison.OrdinalIgnoreCase))) return;
                WaitingForLocale = false;
            }
            Install(LiquidChanges);
            Install(Confrontation);
        }

        internal static void Reset()
        {
            // The loader removes this owner's patches after OnDisable.
            installed.Clear();
            MarkingFailed = inGame = WaitingForLocale = false;
        }

        private static void InstallEarlyGroups()
        {
            Install(ChemicalType);
            Install(Stacking);
            Install(OriginalFactories);
            InstallIngredientFactories();
            Install(DrugEffects);
            Install(Trade);
            Install(Chemist);
            Install(ChemistPrice);
            Install(SmugglerStock);
            Install(OutputEligibility);
            Install(FinisherSelection);
            bool marked = Install(OutputMarking);
            // A visible recipe must not emit an unmarked item that looks factory-made.
            MarkingFailed = !marked;
            if (MarkingFailed) ChemistryRegistry.RemoveUnmarkedPatentRecipes();
            InstallReactions();
            Install(ConsumeSynaprest);
        }

        private static void ChemicalType(PatchBatch batch) =>
            batch.Add(typeof(TypeHelper), "GetTypeDisplayName", typeof(ChemicalTypeLabel), hooks: Hooks.Prefix);

        private static void Stacking(PatchBatch batch)
        {
            batch.Add(typeof(GameItem), "MayStack", typeof(CertificateStackProtection));
            batch.Add(typeof(GameItem), nameof(GameItem.GetSplitItem), typeof(SplitCertifiedBatch));
        }

        private static void OriginalFactories(PatchBatch batch)
        {
            batch.Add(typeof(DirectoryMaster), nameof(DirectoryMaster.Item), typeof(OriginalMedicineFactory), new[] { typeof(string), typeof(bool) });
            batch.Add(typeof(InsInjectorHelper), nameof(InsInjectorHelper.SetCounterfeit), typeof(CounterfeitImmunivaxOrigin));
        }

        private static void InstallIngredientFactories()
        {
            Install("Factory.UnlicensedPhagimycinPill", b => b.Add(typeof(MedsItemDirectory), "UnlicensedPhagimycinPill", typeof(NativeDrugFactories)));
            Install("Factory.PhagimycinPill", b => b.Add(typeof(MedsItemDirectory), "PhagimycinPill", typeof(NativeDrugFactories)));
            Install("Factory.HealingSalve", b => b.Add(typeof(MedsItemDirectory), "HealingSalve", typeof(NativeDrugFactories)));
            Install("Factory.SynaprestInjector", b => b.Add(typeof(MedsItemDirectory), "SynaprestInjector", typeof(NativeDrugFactories)));
            Install("Factory.ImmunivaxInjector", b => b.Add(typeof(MedsItemDirectory), "ImmunivaxInjector", typeof(Immunivax)));
            Install("Factory.Injector", b => b.Add(typeof(MedsItemDirectory), "Injector", typeof(Oxymo)));
        }

        private static void DrugEffects(PatchBatch batch)
        {
            batch.Add(typeof(SoldItem), "GetGameItem", typeof(DrugSaleFeedback));
            batch.Add(typeof(ChemicalFeedbackHelper), "IsSynaprest", typeof(SoldBlackInjectorEffect));
        }

        private static void Trade(PatchBatch batch)
        {
            batch.Add(typeof(ContrabandHelper), nameof(ContrabandHelper.ApplyContrabandFeature), typeof(UncertifiedPrice), hooks: Hooks.Prefix);
            batch.Add(typeof(StoreClient), nameof(StoreClient.CanClientExposeThisFeature), typeof(CertificationInspection));
            batch.Add(typeof(StoreClient), nameof(StoreClient.ClientExposeFeature), typeof(CustomerExposedMedicine));
            batch.Add(typeof(ItemFeature), nameof(ItemFeature.GetCurrentValueMod), typeof(UnlicensedQuote));
            var args = new[] { typeof(GameItem), typeof(bool) };
            batch.Add(typeof(StoreClient), "IsClientRefusingItem", typeof(MedicineRefusal), args, Hooks.Prefix);
            batch.Add(typeof(StoreClient), "IsClientBuyingThisItem", typeof(MedicineBuyer), args, Hooks.Prefix);
            batch.Add(AccessTools.PropertyGetter(typeof(StoreClient), nameof(StoreClient.willAcceptItem)), typeof(MedicineBuyerDialogue));
        }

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
        private static void FinisherWindow(PatchBatch batch) =>
            batch.Add(typeof(ChemFinisherUIManager), "OpenUI", typeof(FinisherOptionsGuard));

        private static void LiquidChanges(PatchBatch batch)
        {
            batch.Add(typeof(WaterFeatureHelper), nameof(WaterFeatureHelper.OnLiquidContainerPourOutOf), typeof(PhagimycinLiquidChanged));
            batch.Add(typeof(WaterFeatureHelper), nameof(WaterFeatureHelper.OnLiquidChanged), typeof(PhagimycinLiquidChanged));
        }
        private static void Confrontation(PatchBatch batch) =>
            batch.Add(typeof(ItemFeature), nameof(ItemFeature.CreateCustomerConfrontDialog), typeof(BrandConfrontation), hooks: Hooks.Prefix);

        private static bool Install(Action<PatchBatch> register) => Install(register.Method.Name, register);

        private static bool Install(string group, Action<PatchBatch> register)
        {
            if (installed.Contains(group)) return true;
            var harmony = Owner;
            if (harmony == null) return false;
            var batch = new PatchBatch(harmony);
            try
            {
                register(batch);
                installed.Add(group);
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
            private readonly List<MethodBase> targets = new List<MethodBase>();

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
                targets.Add(original);
                harmony.Patch(original, Hook(Hooks.Prefix), Hook(Hooks.Postfix), Hook(Hooks.Transpiler), Hook(Hooks.Finalizer));
            }

            internal void RollBack()
            {
                // Groups have disjoint targets. Leave other owners intact.
                foreach (var original in targets)
                    harmony.Unpatch(original, HarmonyPatchType.All, harmony.Id);
            }
        }
    }
}
