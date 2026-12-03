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
        private bool watchingLocale, sessionReady, gradesReady, recheckScheduled;
        private int sessionNumber;
        private AsyncOperationHandle<LocalizationSettings> localeInit;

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
        }

        public void OnEnable()
        {
            if (!Enabled)
            {
                Enabled = true;
                Settings.EnsureLoaded();
                MachineModuleSettings.Read();
                MedicinePuritySettings.Read();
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
            if (localeInit.IsValid()) localeInit.Completed -= LocaleInitialized;
            localeInit = default;
            sessionNumber++;
            watchingLocale = sessionReady = gradesReady = recheckScheduled = false;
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
            ChemistryRegistry.Cleanup();
            if (ModHook.Instance != null)
            {
                var tick = ModHook.Instance.GetComponent<ExpansionTick>();
                if (tick != null) UnityEngine.Object.Destroy(tick);
            }
        }

        private void DifficultyApplied(string _)
        {
            sessionNumber++;
            sessionReady = gradesReady = recheckScheduled = false;
            SessionItems.Reset();
            Progress.ResetSession();
            MachineMotion.ResetViews();
            StorePatches.OnDifficultyApplied();
            WatchLocale();
        }

        private void NewGame(string _)
        {
            SessionItems.Reset();
            ChemistUpgrades.RegisterUpgrades();
            OnSessionReady();
        }

        private void OnSessionReady()
        {
            if (!Enabled || sessionReady) return;
            StorePatches.OnInventoryReady();
            ChemistryRegistry.PrepareDoseIngredients();
            IsotopeHighlights.Clear();
            SessionItems.ReprojectAllManagedItems();
            Progress.Loaded();
            if (ModHook.Instance != null && ModHook.Instance.GetComponent<ExpansionTick>() == null)
                ModHook.Instance.gameObject.AddComponent<ExpansionTick>();
            sessionReady = true;
            if (localizedManifest != null) ChemistryRegistry.EnsureChemistrySynced();
            RefreshLocalizedSession();
        }

        private void WatchLocale()
        {
            if (watchingLocale) return;
            watchingLocale = true;
            LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
            localeInit = LocalizationSettings.InitializationOperation;
            if (!localeInit.IsDone) localeInit.Completed += LocaleInitialized;
        }

        private void LocaleInitialized(AsyncOperationHandle<LocalizationSettings> _) => OnLocaleChanged(null);

        private void OnLocaleChanged(UnityEngine.Localization.Locale _)
        {
            if (!Enabled) return;
            StorePatches.TryInstallLocalized();
            if (localizedManifest == null) return;
            localizedManifest.Name = DisplayName;
            ChemistryRegistry.EnsureChemistrySynced();
            RefreshLocalizedSession();
        }

        private void RefreshLocalizedSession()
        {
            if (!sessionReady || localizedManifest == null) return;
            if (StorePatches.WaitingForLocale)
            {
                // Startup can briefly select English before the saved locale arrives. A
                // command-line/third-party override may legitimately keep a different locale.
                if (localeInit.IsDone && !recheckScheduled)
                {
                    recheckScheduled = true;
                    int generation = sessionNumber;
                    ModHelper.Delay(Id, 0.5f, () =>
                    {
                        if (!Enabled || sessionNumber != generation || !StorePatches.WaitingForLocale) return;
                        StorePatches.TryInstallLocalized(acceptCurrent: true);
                        RefreshLocalizedSession();
                    });
                }
                return;
            }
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
            WatchLocale();
            localizedManifest.Name = DisplayName;
            CompanyPlates.SizeSprites(mod);
            StorePatches.TryInstallLocalized();
            ChemistryRegistry.EnsureChemistrySynced();
            RefreshLocalizedSession();
            if (firstAssets && sessionReady) Progress.Loaded(); // A previously unavailable guide can now be delivered.
        }

        // False means this mod has no jurisdiction over the caller's recipe.
        public static bool TryGetCraftingBlockReason(string itemId, out string reason) =>
            ProductionGuards.TryGetBlockReason(itemId, out reason);
    }
}
