using System;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

[assembly: System.Runtime.Versioning.TargetFramework(".NETStandard,Version=v2.1")]

namespace MedicineCraftingbyKuon
{
    public sealed class Entry : IMod
    {
        public const string Id = MedicineCatalog.ModId;
        internal static string DisplayName => L.T("mod_name", "专利药制作与认证");

        internal static bool Enabled;
        private static ModLog log;
        private ModManifest localizedManifest;
        private string defaultName;
        private bool watchingLocale, sessionReady, itemsRestored, gradesReady, recheckScheduled;
        private bool startupLocaleAccepted;
        private string lastLocaleFailure;
        internal static bool ChemistryFailed { get; private set; }
        private int enableGeneration;

        internal static void Warn(string message)
        {
            if (log != null) log.Warning(message);
            else UnityEngine.Debug.LogWarning("[专利药制作与认证] " + message);
        }

        public void Init(ModManifest manifest)
        {
            if (manifest != null) log = new ModLog(manifest);
            MachineMotion.Configure();
            MachineModuleSettings.Configure();
            MedicinePuritySettings.Configure();
            CertificationSettings.Configure();
            ReactionYieldSettings.Configure();
        }

        public void OnEnable()
        {
            if (!Enabled)
            {
                Enabled = true;
                Settings.EnsureLoaded();
                MachineModuleSettings.Read();
                MedicinePuritySettings.Read();
                CertificationSettings.Read();
                MachineMotion.WatchConfig();
                ModHook.OnModItemDirectoryInit += ItemFactories.Register;
                ModHook.OnGameLoadedInit += ChemistUpgrades.RegisterUpgrades;
                ModHook.OnDifficultyApplied += DifficultyApplied;
                ModHook.OnGameLoadedNormal += SessionItems.RememberSavedFeatures;
                ModHook.OnGameLoadedLate += OnSessionReady;
                ModHook.OnNewGameStarted += NewGame;
                ModHook.OnNetworkUpgradeUnlocked += Progress.Upgraded;
                ModHook.OnShutterOpenedLate += Progress.Opened;
                ModHook.OnReturningStoreLate += Progress.Opened;
                ModHook.OnWakingUpLate += Progress.Opened;
                ModHook.OnModAssetsLoaded += AssetsLoaded;
                ModHook.OnModConfigApplied += MachineMotion.ConfigApplied;
                ModHook.OnModConfigApplied += MachineModuleSettings.Applied;
                ModHook.OnModConfigApplied += MedicinePuritySettings.Applied;
                ModHook.OnModConfigApplied += CertificationSettings.Applied;
                ModHook.OnModConfigApplied += ReactionYieldSettings.Applied;
                ModHook.OnCreateTooltipLate += ItemPresentation.Tooltip;
                ModHook.OnPaperOpened += PharmaGuide.Opened;
                ModHook.OnPlaceInventorInventoryItemEarly += DoctorStock.PlaceMachines;
                ModHook.OnPlaceInventorInventoryItemLate += DoctorStock.PlaceStock;
                ModHook.OnAfterhourArriveLate += DoctorStock.Arrived;
                ModHook.OnAfterhourLeaveEarly += SupplyRetry.LeavingAfterhour;
                ModHook.OnLeavingStoreEarly += SupplyRetry.CancelRetry;
                ModHook.OnShutterClosedEarly += SupplyRetry.CancelRetry;
            }
        }

        public void OnDisable()
        {
            Enabled = false;
            Settings.Reset();
            DoseActivationBindings.Reset();
            if (localizedManifest != null)
            {
                localizedManifest.Name = defaultName;
                localizedManifest = null;
            }
            if (watchingLocale) LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
            startupLocaleAccepted = false;
            lastLocaleFailure = null;
            enableGeneration++;
            watchingLocale = sessionReady = itemsRestored = gradesReady = recheckScheduled = false;
            SessionItems.Reset();
            Progress.ResetSession();
            StorePatches.Reset();
            IsotopeHighlights.Clear();
            ChipReadout.Clear();
            MachineMotion.Clear();
            ModHook.OnModItemDirectoryInit -= ItemFactories.Register;
            ModHook.OnGameLoadedInit -= ChemistUpgrades.RegisterUpgrades;
            ModHook.OnDifficultyApplied -= DifficultyApplied;
            ModHook.OnGameLoadedNormal -= SessionItems.RememberSavedFeatures;
            ModHook.OnGameLoadedLate -= OnSessionReady;
            ModHook.OnNewGameStarted -= NewGame;
            ModHook.OnNetworkUpgradeUnlocked -= Progress.Upgraded;
            ModHook.OnShutterOpenedLate -= Progress.Opened;
            ModHook.OnReturningStoreLate -= Progress.Opened;
            ModHook.OnWakingUpLate -= Progress.Opened;
            ModHook.OnModAssetsLoaded -= AssetsLoaded;
            ModHook.OnModConfigApplied -= MachineMotion.ConfigApplied;
            ModHook.OnModConfigApplied -= MachineModuleSettings.Applied;
            ModHook.OnModConfigApplied -= MedicinePuritySettings.Applied;
            ModHook.OnModConfigApplied -= CertificationSettings.Applied;
            ModHook.OnModConfigApplied -= ReactionYieldSettings.Applied;
            ModHook.OnCreateTooltipLate -= ItemPresentation.Tooltip;
            ModHook.OnPaperOpened -= PharmaGuide.Opened;
            ModHook.OnPlaceInventorInventoryItemEarly -= DoctorStock.PlaceMachines;
            ModHook.OnPlaceInventorInventoryItemLate -= DoctorStock.PlaceStock;
            ModHook.OnAfterhourArriveLate -= DoctorStock.Arrived;
            ModHook.OnAfterhourLeaveEarly -= SupplyRetry.LeavingAfterhour;
            ModHook.OnLeavingStoreEarly -= SupplyRetry.CancelRetry;
            ModHook.OnShutterClosedEarly -= SupplyRetry.CancelRetry;
            ChannelPresentation.RestoreNativeRuntime();
            ModHelper.RemoveNetworkUpgrades(Id);
            if (ChemistryRegistry.IngredientsReady) ChemistryRegistry.Cleanup();
            if (ModHook.Instance != null)
            {
                var tick = ModHook.Instance.GetComponent<ExpansionTick>();
                if (tick != null) UnityEngine.Object.Destroy(tick);
            }
        }

        private void DifficultyApplied(string _)
        {
            sessionReady = itemsRestored = gradesReady = false;
            SessionItems.Reset();
            Progress.ResetSession();
            MachineMotion.ResetViews();
            StorePatches.OnDifficultyApplied();
            WatchLocale();
        }

        private void NewGame(string _)
        {
            ChemistUpgrades.RegisterUpgrades();
            OnSessionReady();
        }

        private void OnSessionReady()
        {
            if (!Enabled || sessionReady) return;
            // The host has cleared its saved feature list. Reattach existing evidence
            // before another save, even if reconstructing a missing grade must wait.
            SessionItems.PreserveLoadedFeatures();
            StorePatches.OnInventoryReady();
            IsotopeHighlights.Clear();
            if (ModHook.Instance != null && ModHook.Instance.GetComponent<ExpansionTick>() == null)
                ModHook.Instance.gameObject.AddComponent<ExpansionTick>();
            sessionReady = true;
            WatchLocale();
        }

        private void WatchLocale()
        {
            if (!watchingLocale)
            {
                LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
                watchingLocale = true;
            }
            RefreshChemistry();
        }

        private void OnLocaleChanged(UnityEngine.Localization.Locale _) => RefreshChemistry();

        private void RefreshChemistry(string confirmedCode = null, AsyncOperationHandle<LocalizationSettings> confirmedOperation = default)
        {
            if (!Enabled || ChemistryFailed) return;
            try
            {
                if (!CanReadChemistryTables(confirmedCode, confirmedOperation)) return;
            }
            catch (Exception error)
            {
                // A locale change can release the operation/table before the next access.
                // A later attempt starts with the host's current handles again.
                if (ReportLocaleFailure("reading the current tables", error)) ScheduleRecheck();
                return;
            }
            try { ApplyChemistry(); }
            catch (TypeInitializationException error) when (error.TypeName == "Liquid" || error.TypeName == "ChemFinisherRecipe")
            {
                ChemistryFailed = true;
                Warn("Native chemistry initialization failed in this game process: " + error);
            }
        }

        private bool CanReadChemistryTables(string confirmedCode, AsyncOperationHandle<LocalizationSettings> confirmedOperation)
        {
            var current = LocalizationSettings.InitializationOperation;
            if (!current.IsValid() || !current.IsDone)
            {
                ScheduleRecheck();
                return false;
            }
            if (current.Status != AsyncOperationStatus.Succeeded)
            {
                ReportLocaleFailure("initialization", current.OperationException);
                return false;
            }
            var locale = LocalizationSettings.SelectedLocale;
            if (locale == null) { ScheduleRecheck(); return false; }
            string code = locale.Identifier.Code;
            if (string.IsNullOrEmpty(code)) { ScheduleRecheck(); return false; }
            if (!startupLocaleAccepted && !string.Equals(code, LocHelper.ResolveStartupLocale(), StringComparison.OrdinalIgnoreCase) &&
                (!confirmedOperation.Equals(current) || confirmedCode != code))
            {
                ScheduleRecheck(code, current);
                return false;
            }

            // Both native static constructors fetch translations on their first access.
            var database = LocalizationSettings.StringDatabase;
            if (database == null) { ScheduleRecheck(); return false; }
            var mechanic = database.GetTableAsync("Mechanic", locale);
            var item = database.GetTableAsync("Item", locale);
            if (!mechanic.IsValid() || !item.IsValid() || !mechanic.IsDone || !item.IsDone)
            {
                ScheduleRecheck();
                return false;
            }
            if (mechanic.Status != AsyncOperationStatus.Succeeded || mechanic.Result == null)
            {
                ReportLocaleFailure("Mechanic (" + code + ")", mechanic.OperationException);
                return false;
            }
            if (item.Status != AsyncOperationStatus.Succeeded || item.Result == null)
            {
                ReportLocaleFailure("Item (" + code + ")", item.OperationException);
                return false;
            }
            lastLocaleFailure = null;
            startupLocaleAccepted = true;
            return true;
        }

        private bool ReportLocaleFailure(string source, Exception error)
        {
            string message = "Waiting for localization: " + source + " " + error;
            if (lastLocaleFailure == message) return false;
            lastLocaleFailure = message;
            Warn(message);
            return true;
        }

        private void ScheduleRecheck(string code = null, AsyncOperationHandle<LocalizationSettings> operation = default)
        {
            if (recheckScheduled) return;
            int generation = enableGeneration;
            recheckScheduled = true;
            if (ModHelper.Delay(Id, 0.5f, () =>
            {
                if (!Enabled || generation != enableGeneration) return;
                recheckScheduled = false;
                RefreshChemistry(code, operation);
            }) == null) recheckScheduled = false;
        }

        private void ApplyChemistry()
        {
            if (!ChemistryRegistry.IngredientsReady) ChemistryRegistry.PrepareDoseIngredients();
            if (localizedManifest != null)
            {
                localizedManifest.Name = DisplayName;
                ChemistryRegistry.EnsureChemistrySynced();
            }
            StorePatches.InstallLocalized();
            SessionItems.FinishFactoryDoses();
            if (!sessionReady) return;
            if (!itemsRestored)
            {
                SessionItems.ReprojectAllManagedItems();
                Progress.Loaded();
                itemsRestored = true;
            }
            if (localizedManifest == null) return;
            if (!gradesReady)
            {
                SessionItems.FinishGrades();
                gradesReady = true;
            }
            if (EmporiumEntry.Instance != null) SessionItems.RefreshLanguage(EmporiumEntry.Instance);
            PharmaGuide.RefreshOpen();
        }

        private void AssetsLoaded(LoadedMod mod)
        {
            if (!Enabled || mod?.Manifest?.ID != Id) return;
            Settings.EnsureLoaded();
            bool firstAssets = localizedManifest == null;
            if (firstAssets)
            {
                localizedManifest = mod.Manifest;
                defaultName = localizedManifest.Name;
            }
            bool retryGuide = firstAssets && itemsRestored;
            CompanyPlates.SizeSprites(mod);
            WatchLocale();
            if (retryGuide) Progress.Loaded(); // A previously unavailable guide can now be delivered.
        }

        // False means this mod has no jurisdiction over the caller's recipe.
        public static bool TryGetCraftingBlockReason(string itemId, out string reason) =>
            ProductionGuards.TryGetBlockReason(itemId, out reason);
    }
}
