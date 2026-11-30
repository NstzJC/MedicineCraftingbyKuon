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
        private static bool gameplayInstalled, inventoryInstalled, localizedInstalled;
        private static string targetLocale;
        private static Harmony Owner => ModLoader.Mods?.Find(mod => mod.Manifest?.ID == Entry.Id && mod.IsEnabled)?.HarmonyInstance;

        internal static void OnDifficultyApplied()
        {
            Install(ref gameplayInstalled, RegisterGameplay);
            Catalog.InstallChemistry();
            if (!localizedInstalled)
            {
                targetLocale = LocHelper.ResolveStartupLocale();
                TryInstallLocalized(namesAlreadyRefreshed: true);
            }
        }

        internal static void OnInventoryReady()
        {
            Install(ref gameplayInstalled, RegisterGameplay); // Retry before restoring inventory.
            Install(ref inventoryInstalled, RegisterInventory);
            var ui = ChemFinisherUIManager.Instance;
            if (ui != null && ui.UIPanel != null && ui.UIPanel.activeSelf)
                ProductionGuards.RefreshChoices(ui);
        }

        internal static void OnLocaleChanged()
        {
            if (targetLocale == null)
            {
                if (Catalog.ChemistryInstalled) Catalog.RefreshFinisherNames();
                return;
            }
            // The player may have chosen another saved language while initialization was pending.
            targetLocale = LocHelper.ResolveStartupLocale();
            TryInstallLocalized();
        }

        internal static void TryInstallLocalized(bool namesAlreadyRefreshed = false)
        {
            // Compiling these wrappers initializes vanilla water-grade names.
            if (targetLocale == null || !LocalizationSettings.InitializationOperation.IsDone ||
                !string.Equals(LocHelper.GetCurrentLocaleCode(), targetLocale, StringComparison.OrdinalIgnoreCase)) return;

            var owner = Owner;
            if (owner == null) return;
            targetLocale = null;
            Install(ref localizedInstalled, RegisterLocalized, owner);
            // Unity can finish initializing without firing another SelectedLocaleChanged event.
            if (!namesAlreadyRefreshed && Catalog.ChemistryInstalled) Catalog.RefreshFinisherNames();
        }

        internal static void Reset()
        {
            // The loader removes this owner's patches after OnDisable.
            gameplayInstalled = inventoryInstalled = localizedInstalled = false;
            targetLocale = null;
        }

        private static void RegisterGameplay(PatchBatch batch)
        {
            batch.Add(typeof(DirectoryMaster), nameof(DirectoryMaster.Item), typeof(OriginalMedicineFactory), new[] { typeof(string), typeof(bool) });
            batch.Add(typeof(InsInjectorHelper), nameof(InsInjectorHelper.SetCounterfeit), typeof(CounterfeitImmunivaxOrigin));
            batch.Add(typeof(ContrabandHelper), nameof(ContrabandHelper.ApplyContrabandFeature), typeof(UncertifiedPrice), hooks: Hooks.Prefix);
            batch.Add(typeof(StoreClient), nameof(StoreClient.CanClientExposeThisFeature), typeof(CertificationInspection));
            batch.Add(typeof(StoreClient), nameof(StoreClient.ClientExposeFeature), typeof(CustomerExposedMedicine));
            batch.Add(typeof(ItemFeature), nameof(ItemFeature.GetCurrentValueMod), typeof(UnlicensedQuote));
            batch.Add(SmugglerChipStock.TargetMethod(), typeof(SmugglerChipStock), hooks: Hooks.Transpiler);
            batch.Add(typeof(SoldItem), nameof(SoldItem.TrackItem), typeof(CertificationSale), hooks: Hooks.Prefix);
            batch.Add(typeof(SoldItem), nameof(SoldItem.SelectEligibleChemicalItem), typeof(CertificateFeedbackSelection), hooks: Hooks.Prefix | Hooks.Finalizer);
            batch.Add(typeof(ChemicalFeedbackHelper), nameof(ChemicalFeedbackHelper.GetItemFeedbackLevel), typeof(CertificateFeedbackWeight));
            batch.Add(typeof(ChemicalFeedbackHelper), nameof(ChemicalFeedbackHelper.GenerateReaction), typeof(CertificateFeedback), hooks: Hooks.Transpiler | Hooks.Finalizer);
            batch.Add(typeof(StoreClientListSpec), nameof(StoreClientListSpec.CreateChemicalFeedbackClient), typeof(CertificationRefundAmount), hooks: Hooks.Transpiler);
            batch.Add(typeof(GameItem), nameof(GameItem.GetSplitItem), typeof(SplitCertifiedBatch));
            batch.Add(typeof(TypeHelper), "GetTypeDisplayName", typeof(ChemicalTypeLabel), hooks: Hooks.Prefix);
            foreach (var factory in NativeDrugFactories.TargetMethods())
                batch.Add(factory, typeof(NativeDrugFactories));
            batch.Add(typeof(SoldItem), "GetGameItem", typeof(DrugSaleFeedback));
            batch.Add(typeof(ChemicalFeedbackHelper), "IsSynaprest", typeof(SoldBlackInjectorEffect));
            batch.Add(typeof(StoreClientListSpec), "CreateRetiredChemist", typeof(RetiredChemistExpansion));
            batch.Add(typeof(MedsItemDirectory), "ImmunivaxInjector", typeof(Immunivax));
            batch.Add(typeof(GameItem), "MayStack", typeof(CertificateStackProtection));
            batch.Add(typeof(ChemFinisherUIManager), "OnChemRecipeSelected", typeof(FinisherSelectionGuard), hooks: Hooks.Prefix);
            batch.Add(typeof(ChemFinishElement), "OnButtonClick", typeof(FinisherElementGuard), hooks: Hooks.Prefix);
            batch.Add(typeof(MachineChemFinisher), nameof(MachineChemFinisher.IntroduceImpurity), typeof(FinisherOutputMarking));
            batch.Add(typeof(ChemFinisherRecipe), "CanOutput", typeof(FinisherRecipeGuard), hooks: Hooks.Prefix);
            batch.Add(typeof(ConsumableHelper), "InitSynaprest", typeof(SynaprestPurity));
            batch.Add(typeof(MedsItemDirectory), "Injector", typeof(Oxymo));
            batch.Add(typeof(ChemicalHelper), "HandleDreamCapExtractDegradation", typeof(OxymoReaction));
            batch.Add(typeof(ChemicalHelper), "HandleNightmareCapExtractDegradation", typeof(PhagimycinReaction));
            batch.Add(typeof(ChemicalHelper), "HandleMethylolHeatReaction", typeof(ImmunivaxReaction));
            batch.Add(typeof(StoreClient), "IsClientRefusingItem", typeof(MedicineRefusal), new[] { typeof(GameItem), typeof(bool) }, hooks: Hooks.Prefix | Hooks.Postfix);
            batch.Add(typeof(StoreClient), "IsClientBuyingThisItem", typeof(MedicineBuyer), new[] { typeof(GameItem), typeof(bool) }, hooks: Hooks.Prefix);
            batch.Add(AccessTools.PropertyGetter(typeof(StoreClient), nameof(StoreClient.willAcceptItem)), typeof(MedicineBuyerDialogue));
            batch.Add(typeof(ChemicalHelper), nameof(ChemicalHelper.HandleProteinPrecipitation), typeof(SalveReaction));
            batch.Add(typeof(ChemicalHelper), nameof(ChemicalHelper.HandleMicrobeHeat), typeof(SynaprestReaction), hooks: Hooks.Prefix | Hooks.Postfix);
        }

        private static void RegisterInventory(PatchBatch batch)
        {
            batch.Add(typeof(GameItemElement), "GetTooltipBasic", typeof(MedicineTooltipHeader), hooks: Hooks.Transpiler);
            batch.Add(typeof(MaterialDirectory), nameof(MaterialDirectory.CanIngotTarget), typeof(CertifierIngotTarget));
            batch.Add(typeof(GameItemElement), nameof(GameItemElement.Destroy), typeof(RemoveIsotopeFrame));
            batch.Add(typeof(MachineryHelper), nameof(MachineryHelper.AddTooltipModuleBonus), typeof(MachineBonusTooltip), hooks: Hooks.Prefix);
            batch.Add(typeof(InspectionUIManager), "CanOpenConfrontPanel", typeof(ImmunivaxInspection), hooks: Hooks.Prefix);
            batch.Add(typeof(LabelerHelper), "CanEditLabel", typeof(CertificateLabelProtection), hooks: Hooks.Prefix);
            batch.Add(typeof(ChemFinisherUIManager), "OpenUI", typeof(FinisherOptionsGuard));
            batch.Add(typeof(GameItemElement), "ValidateSelectLocked", typeof(InventoryItemAppearance));
        }

        private static void RegisterLocalized(PatchBatch batch)
        {
            batch.Add(typeof(WaterFeatureHelper), nameof(WaterFeatureHelper.OnLiquidContainerPourOutOf), typeof(PhagimycinLiquidChanged));
            batch.Add(typeof(WaterFeatureHelper), nameof(WaterFeatureHelper.OnLiquidChanged), typeof(PhagimycinLiquidChanged));
            batch.Add(typeof(ItemFeature), nameof(ItemFeature.CreateCustomerConfrontDialog), typeof(BrandConfrontation), hooks: Hooks.Prefix);
        }

        private static void Install(ref bool installed, Action<PatchBatch> register, Harmony owner = null)
        {
            if (installed) return;
            var harmony = owner ?? Owner;
            if (harmony == null) return;

            var batch = new PatchBatch(harmony);
            try
            {
                register(batch);
                installed = true;
            }
            catch (Exception error)
            {
                Entry.Warn("Could not install " + register.Method.Name + ": " + error);
                batch.RollBack();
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
                if (original.DeclaringType != originalType) throw new MissingMethodException(originalType.FullName, method);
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
                // The three groups have disjoint targets. Leave other owners intact.
                foreach (var original in targets)
                    harmony.Unpatch(original, HarmonyPatchType.All, harmony.Id);
            }
        }
    }
}
