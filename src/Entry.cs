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
        private bool watchingLocale, sessionPending, sessionReady;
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
        }

        public void OnEnable()
        {
            if (!Enabled)
            {
                Enabled = true;
                Settings.Load();
                MachineMotion.WatchConfig();
                ModHook.OnModItemDirectoryInit += ItemFactories.Register;
                ModHook.OnGameLoadedInit += ChemistUpgrades.RegisterUpgrades;
                ModHook.OnDifficultyApplied += DifficultyApplied;
                ModHook.OnGameLoadedNormal += SessionItems.RememberSavedPurity;
                ModHook.OnGameLoadedLate += OnSessionReady;
                ModHook.OnNewGameStarted += NewGame;
                ModHook.OnNetworkUpgradeUnlocked += Progress.Upgraded;
                ModHook.OnShutterOpenedLate += Progress.Opened;
                ModHook.OnShutterClosedEarly += TradeAdapter.ClearReferences;
                ModHook.OnReturningStoreLate += Progress.Opened;
                ModHook.OnWakingUpLate += Progress.Opened;
                ModHook.OnModAssetsLoaded += AssetsLoaded;
                ModHook.OnModConfigApplied += MachineMotion.ConfigApplied;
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
            if (localizedManifest != null)
            {
                localizedManifest.Name = defaultName;
                localizedManifest = null;
            }
            if (watchingLocale) LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
            if (localeInit.IsValid()) localeInit.Completed -= LocaleInitialized;
            localeInit = default;
            watchingLocale = sessionPending = sessionReady = false;
            SessionItems.Reset();
            Progress.ResetSession();
            StorePatches.Reset();
            IsotopeHighlights.Clear();
            ChipReadout.Clear();
            TradeAdapter.ClearReferences();
            MachineMotion.Clear();
            ModHook.OnModItemDirectoryInit -= ItemFactories.Register;
            ModHook.OnGameLoadedInit -= ChemistUpgrades.RegisterUpgrades;
            ModHook.OnDifficultyApplied -= DifficultyApplied;
            ModHook.OnGameLoadedNormal -= SessionItems.RememberSavedPurity;
            ModHook.OnGameLoadedLate -= OnSessionReady;
            ModHook.OnNewGameStarted -= NewGame;
            ModHook.OnNetworkUpgradeUnlocked -= Progress.Upgraded;
            ModHook.OnShutterOpenedLate -= Progress.Opened;
            ModHook.OnShutterClosedEarly -= TradeAdapter.ClearReferences;
            ModHook.OnReturningStoreLate -= Progress.Opened;
            ModHook.OnWakingUpLate -= Progress.Opened;
            ModHook.OnModAssetsLoaded -= AssetsLoaded;
            ModHook.OnModConfigApplied -= MachineMotion.ConfigApplied;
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
            sessionReady = sessionPending = false;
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
            if (!sessionPending) StorePatches.OnInventoryReady();
            sessionPending = true;
            if (localizedManifest == null || StorePatches.WaitingForLocale) return;

            ChemistryRegistry.EnsureChemistrySynced();
            sessionPending = false;
            IsotopeHighlights.Clear();
            TradeAdapter.ClearReferences();
            Progress.Loaded();
            if (StorePatches.AfterSalesReady) CertificationClaims.Restore();
            PharmaGuide.RefreshOpen();
            SessionItems.ReprojectAllManagedItems();
            if (ModHook.Instance != null && ModHook.Instance.GetComponent<ExpansionTick>() == null)
                ModHook.Instance.gameObject.AddComponent<ExpansionTick>();
            sessionReady = true;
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
            if (sessionPending && !StorePatches.WaitingForLocale) { OnSessionReady(); return; }
            ChemistryRegistry.EnsureChemistrySynced();
            if (!sessionReady || EmporiumEntry.Instance == null) return;
            SessionItems.RefreshLanguage(EmporiumEntry.Instance);
            PharmaGuide.RefreshOpen();
        }

        private void AssetsLoaded(LoadedMod mod)
        {
            if (!Enabled || mod?.Manifest?.ID != Id) return;
            if (localizedManifest == null)
            {
                localizedManifest = mod.Manifest;
                defaultName = localizedManifest.Name;
            }
            WatchLocale();
            localizedManifest.Name = DisplayName;
            CompanyPlates.SizeSprites(mod);
            StorePatches.TryInstallLocalized();
            if (sessionPending && !StorePatches.WaitingForLocale) OnSessionReady();
            else ChemistryRegistry.EnsureChemistrySynced();
        }

        public static bool IsRecipeUnlocked(string itemId)
        {
            return ChemistUpgrades.IsRecipeUnlocked(itemId);
        }

        public static string LockedReason(string itemId)
        {
            return ChemistUpgrades.LockedReason(itemId);
        }
    }
}
