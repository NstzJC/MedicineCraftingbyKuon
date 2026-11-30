using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Text;
using DoseCheck = System.Func<GameItem, GameInventory, SlotMarker, bool>;
using DoseAction = System.Action<GameItem, GameInventory, SlotMarker>;
using HarmonyLib;

using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;

[assembly: TargetFramework(".NETStandard,Version=v2.1")]
namespace MedicineCraftingbyKuon
{
	internal static class ChemicalTypeLabel
	{
		private static bool Prefix(string typeConst, ref string __result)
		{
			if (!Entry.Enabled || typeConst != "CHEMICAL")
			{
				return true;
			}
			__result = L.T("type_chemical", "化学试剂");
			return false;
		}
	}
	internal static class Catalog
	{
		private static readonly List<ChemFinisherRecipe> ownedRecipes = new List<ChemFinisherRecipe>();

		private static Liquid nativeSynaprest;
		private static string previousSynaprestName, appliedSynaprestName;
		private static string syncedLocale;
		private static readonly List<Liquid> ownedLiquids = new List<Liquid>();
		private static List<ChemFinisherRecipe> syncedRecipes;

		internal static readonly RecipeSpec[] All = MedicineCatalog.Recipes.Select(item => new RecipeSpec(item)).ToArray();
		private static readonly Dictionary<string, RecipeSpec> byId = All.Concat(new[] {
			new RecipeSpec(MedicineCatalog.LicensedMedicine)
		}).ToDictionary(r => r.Id);
		internal static RecipeSpec Find(string id) => id != null && byId.TryGetValue(id, out var recipe) ? recipe : null;

		// A starting dose may precede the asynchronous asset notification. Only its
		// numeric component is needed here. No recipe or translated label is requested.
		internal static void PrepareDoseIngredient(RecipeSpec recipe)
		{
			if (Liquid.LiquidDict.ContainsKey(recipe.Ingredient)) return;
			EnsureLiquid(recipe.Ingredient);
		}

		internal static void EnsureChemistrySynced()
		{
			var registry = ChemFinisherRecipe.chemFinisherRecipes;
			string locale = L.LocaleCode;
			bool refreshNames = syncedLocale != locale || syncedRecipes != registry;
			ownedRecipes.RemoveAll(row => !registry.Contains(row));
			foreach (var spec in All)
			{
				var liquid = EnsureLiquid(spec.Ingredient);
				if (spec.Ingredient == Liquids.Synaprest)
				{
					if (!ReferenceEquals(nativeSynaprest, liquid))
					{
						nativeSynaprest = liquid;
						previousSynaprestName = liquid.displayName;
					}
					liquid.displayName = appliedSynaprestName = IngredientName(spec);
				}
				else liquid.displayName = IngredientName(spec);

				if (registry.Any(row => row.identifier == spec.Id)) continue;
				var recipe = new ChemFinisherRecipe { identifier = spec.Id, requiredVolume = spec.Volume,
					isRequireDry = true, activeIngredientId = spec.Ingredient };
				registry.Add(recipe);
				ownedRecipes.Add(recipe);
				refreshNames = true;
			}
			if (refreshNames) RefreshFinisherNames();
			syncedRecipes = registry;
			syncedLocale = locale;
		}

		private static void RefreshFinisherNames()
		{
			var ui = ChemFinisherUIManager.Instance;
			var openRows = ui != null && ui.UIPanel != null && ui.UIPanel.activeSelf && ui.LayoutGroup != null
				? ui.LayoutGroup.GetComponentsInChildren<ChemFinishElement>(true) : null;
			// Vanilla caches these names at first use. Both the picker and the selected target read this field.
			// InitRecipes builds a fresh localized list without changing the registered recipes.
			foreach (var native in ChemFinisherRecipe.InitRecipes())
				SetName(ChemFinisherRecipe.GetRecipeById(native.identifier), native.displayName);

			foreach (var recipe in ownedRecipes)
			{
				var spec = Find(recipe.identifier);
				if (spec != null) SetName(recipe, DisplayName(spec));
			}

			void SetName(ChemFinisherRecipe recipe, string name)
			{
				if (recipe == null) return;
				recipe.displayName = name;
				if (openRows == null) return;
				foreach (var row in openRows)
					if (row.identifier == recipe.identifier && row.displayTMP != null) row.displayTMP.text = name;
			}
		}

		internal static void Cleanup()
		{
			foreach (var recipe in ownedRecipes) ChemFinisherRecipe.chemFinisherRecipes.Remove(recipe);
			ownedRecipes.Clear();
			if (nativeSynaprest != null && nativeSynaprest.displayName == appliedSynaprestName)
				nativeSynaprest.displayName = previousSynaprestName;
			nativeSynaprest = null;
			previousSynaprestName = appliedSynaprestName = null;
			foreach (var liquid in ownedLiquids)
			{
				Liquid.Liquids.Remove(liquid);
				if (Liquid.LiquidDict.TryGetValue(liquid.identifier, out var current) && ReferenceEquals(current, liquid))
					Liquid.LiquidDict.Remove(liquid.identifier);
			}
			ownedLiquids.Clear();
			syncedRecipes = null;
			syncedLocale = null;
		}

		private static Liquid EnsureLiquid(string id)
		{
			// The save stores microlitres by currentPart. Keep the same key in both native registries.
			Liquid liquid = Liquid.Liquids.FirstOrDefault(part => part.identifier == id);
			if (liquid == null) Liquid.LiquidDict.TryGetValue(id, out liquid);
			if (liquid == null)
			{
				liquid = new Liquid
				{
					identifier = id,
					displayName = id,
					part = "PART_" + id.ToUpperInvariant(),
					currentPart = Liquids.CurrentPart(id),
					particleSize = 5,
					baseMaxPurityFromMachine = 12,
					basePurifierRemoveAmount = 4000,
					filterMinimumPurity = 0.0,
					filterDurabilityUsage = 2,
					filterVolumeRemoved = 1000,
					color = id == Liquids.Oxymo ? "9f526d" : "a1ac8b"
				};
				ownedLiquids.Add(liquid);
			}
			Liquid.LiquidDict[id] = liquid;
			if (!Liquid.Liquids.Contains(liquid)) Liquid.Liquids.Add(liquid);
			return liquid;
		}

		internal static string DisplayName(RecipeSpec r)
		{
			if (!r.Original)
			{
				return r.Id == MedicineCatalog.Immunivax ? L.T("item_immunivax_name", r.Name) : r.Name;
			}
			string key = "item_" + r.Id + "_name";
			return LocHelper.GetLocalizedOrDefault("Item", key, r.Name);
		}

		internal static string IngredientName(RecipeSpec r)
		{
			return r.Ingredient switch
			{
				Liquids.Antibiotic => L.T("liq_antibiotic", "噬菌霉素"),
				Liquids.Salve => L.T("liq_salve", "南丁格尔软膏"),
				Liquids.Immunivax => L.T("liq_immunivax", "伊缪宁维克"),
				Liquids.Synaprest => L.T("liq_synaprest", "塞纳普斯"),
				Liquids.Oxymo => L.T("liq_oxymo", "奥克西莫"),
				_ => Liquid.GetLiquidFromId(r.Ingredient)?.displayName ?? r.Name,
			};
		}

		internal static void Register(ModItemDirectory directory)
		{
			if (!directory.Has(CertificationSupplies.ChipId)) directory.Add(CertificationSupplies.ChipId, CertificationSupplies.CreateChip);
			if (!directory.Has(Centrifuge.Id)) directory.Add(Centrifuge.Id,Centrifuge.Create);
			if (!directory.Has(Immunivax.ItemId)) directory.Add(Immunivax.ItemId, () => Immunivax.Create(Find(Immunivax.ItemId)));
			if (!directory.Has(MedicineCatalog.CarmichealPlate))
			{
				directory.Add(MedicineCatalog.CarmichealPlate, PharmaCertificate.CreateDocument);
			}
			if (!directory.Has(CompanyPlates.PastelPlate))
				directory.Add(CompanyPlates.PastelPlate, () => CompanyPlates.Create(CompanyPlates.Pastel));
			if (!directory.Has(MedicineCatalog.Certifier))
			{
				directory.Add(MedicineCatalog.Certifier, CertificateMachine.Create);
			}
		}

		internal static void InitializeComposition(GameItem item, RecipeSpec r)
		{
			if (item == null || r == null) return;
			PrepareDoseIngredient(r);
			// The decoder needs the targeting callbacks now and will replace the factory's tags next.
			if (SaveManager.IsDecoding)
				ChemicalHelper.InitChemItem(item, isBlendable: true, isSoluble: true);
			else RestoreComposition(item, r);
		}

		internal static void RestoreComposition(GameItem item, RecipeSpec r)
		{
			if (!item.IsTag("CHEM_ITEM_TAG")) item.EnableTag("CHEM_ITEM_TAG");
			if (ChemicalHelper.GetTotalVolume(item) <= 0)
			{
				// InitChemItem zeros every liquid, so only use it on an empty dose.
				ChemicalHelper.InitChemItem(item, isBlendable: true, isSoluble: true);
				FillMissingDose(item, r);
			}
			RestoreProductGrade(item, r.Ingredient);
			DrugSaleFeedback.EnsureIntent(item, r);
		}

		internal static void RestoreProductGrade(GameItem item, string ingredient)
		{
			if (!ChemicalProductHelper.HasChemicalPurity(item)) item.EnableTag("CHEMICAL_PRODUCT_TAG");
			string active = item.GetTagReadonly("ACTIVATE_INGREDIENT_TAG").GetString();
			if (string.IsNullOrEmpty(active))
			{
				active = ingredient;
				item.ModifyTag("ACTIVATE_INGREDIENT_TAG", tag => tag.Enable().SetString(active));
			}
			// The vanilla grade table localizes itself on first use. Starting items
			// can arrive earlier; session projection attaches their grade after that point.
			if (syncedRecipes == null || StorePatches.WaitingForLocale)
			{
				int volume = ChemicalHelper.GetTotalVolume(item);
				if (volume > 0)
					item.ModifyTag("CHEMICAL_PRODUCT_PURITY_TAG", tag => tag.Enable().SetDouble(
						100d * item.GetTagReadonly(Liquids.CurrentPart(active)).GetInt() / volume));
				return;
			}
			var grade = ChemicalProductHelper.GetChemicalFeature(item);
			var label = grade?.fakeCondition;
			bool relabeled = label != null && label.identifier != grade.realCondition?.identifier;
			// Vanilla grades the actual mixture and writes both conditions on the same feature.
			ChemicalProductHelper.GradeProduct(item);
			if (relabeled) grade.fakeCondition = label;
		}

		internal static void FillMissingDose(GameItem item, RecipeSpec recipe, int? defaultActiveUL = null)
		{
			int? activeUL = defaultActiveUL;
			if (item.IsTag("CHEMICAL_PRODUCT_PURITY_TAG"))
			{
				double saved = item.GetTagReadonly("CHEMICAL_PRODUCT_PURITY_TAG").GetDouble();
				if (saved >= 0 && saved <= 100)
					activeUL = (int)Math.Round(recipe.Volume * saved / 100.0, MidpointRounding.AwayFromZero);
			}
			if (activeUL.HasValue)
			{
				// Purity records the active fraction but cannot identify the original filler.
				ChemicalHelper.SetChemContentUL(item, recipe.Ingredient, activeUL.Value);
				ChemicalHelper.SetChemContentUL(item, "starch", recipe.Volume - activeUL.Value);
			}
			else ChemFinisherRecipe.SetCompositionByPurity(item, 60, 80, recipe.Volume, recipe.Ingredient);
			item.ModifyTag("ACTIVATE_INGREDIENT_TAG", tag => tag.Enable().SetString(recipe.Ingredient));
		}


	}
	internal static class NativeDrugFactories
	{
		internal static IEnumerable<MethodBase> TargetMethods()
		{
			yield return AccessTools.Method(typeof(MedsItemDirectory), "UnlicensedPhagimycinPill");
			yield return AccessTools.Method(typeof(MedsItemDirectory), "PhagimycinPill");
			yield return AccessTools.Method(typeof(MedsItemDirectory), "HealingSalve");
			yield return AccessTools.Method(typeof(MedsItemDirectory), "SynaprestInjector");
		}

		private static void Postfix(GameItem __result)
		{
			if (Entry.Enabled && !TradeAdapter.CreatingReference && __result != null)
			{
				RecipeSpec recipeSpec = Catalog.Find(__result.identifier);
				Catalog.InitializeComposition(__result, recipeSpec);
			}
		}
	}
	internal static class DrugSaleFeedback
	{
		internal static void EnsureIntent(GameItem item, RecipeSpec recipe)
		{
			if (recipe != null && recipe.Id != MedicineCatalog.Pink && ChemicalProductHelper.HasChemicalPurity(item) && ChemicalFeedbackHelper.GetChemicalIntent(item) == ChemicalFeedbackHelper.ChemicalIntent.NONE)
			{
				ChemicalFeedbackHelper.ChemicalIntent intent = ((!(recipe.Id == MedicineCatalog.Black)) ? ChemicalFeedbackHelper.ChemicalIntent.MEDICAL : ChemicalFeedbackHelper.ChemicalIntent.SYNAPREST);
				ChemicalFeedbackHelper.InitChemicalIntentItem(item, intent);
			}
		}

		private static void Postfix(GameItem __result)
		{
			if (Entry.Enabled && __result != null)
			{
				EnsureIntent(__result, Catalog.Find(__result.identifier));
			}
		}
	}
	internal static class SoldBlackInjectorEffect
	{
		private static void Postfix(GameItem item, ref bool __result)
		{
			if (Entry.Enabled && item?.identifier == MedicineCatalog.Black && ChemicalProductHelper.HasChemicalPurity(item))
			{
				__result = SynaprestPurity.HasEffectivePurity(item);
			}
		}
	}
	public sealed class Entry : IMod
	{
		public const string Id = MedicineCatalog.ModId;
		internal static string DisplayName => L.T("mod_name", "专利药制作与认证");

		internal static bool Enabled;
		private static ModLog log;
		private static ILookup<int, ItemFeature> savedPurity;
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
				ModHook.OnModItemDirectoryInit += Catalog.Register;
				ModHook.OnGameLoadedInit += ChemistUpgrades.RegisterUpgrades;
				ModHook.OnDifficultyApplied += DifficultyApplied;
				ModHook.OnGameLoadedNormal += RememberSavedPurity;
				ModHook.OnGameLoadedLate += OnSessionReady;
				ModHook.OnNewGameStarted += NewGame;
				ModHook.OnNetworkUpgradeUnlocked += Progress.Upgraded;
				ModHook.OnShutterOpenedLate += Progress.Opened;
				ModHook.OnShutterClosedEarly += TradeAdapter.ClearReferences;
				ModHook.OnReturningStoreLate += Progress.Opened;
				ModHook.OnWakingUpLate += Progress.Opened;
				ModHook.OnModAssetsLoaded += AssetsLoaded;
				ModHook.OnModConfigApplied += MachineMotion.ConfigApplied;
				ModHook.OnCreateTooltipLate += Tooltip;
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
			savedPurity = null;
			Progress.ResetSession();
			StorePatches.Reset();
			IsotopeHighlights.Clear();
			ChipReadout.Clear();
			TradeAdapter.ClearReferences();
			MachineMotion.Clear();
			ModHook.OnModItemDirectoryInit -= Catalog.Register;
			ModHook.OnGameLoadedInit -= ChemistUpgrades.RegisterUpgrades;
			ModHook.OnDifficultyApplied -= DifficultyApplied;
			ModHook.OnGameLoadedNormal -= RememberSavedPurity;
			ModHook.OnGameLoadedLate -= OnSessionReady;
			ModHook.OnNewGameStarted -= NewGame;
			ModHook.OnNetworkUpgradeUnlocked -= Progress.Upgraded;
			ModHook.OnShutterOpenedLate -= Progress.Opened;
			ModHook.OnShutterClosedEarly -= TradeAdapter.ClearReferences;
			ModHook.OnReturningStoreLate -= Progress.Opened;
			ModHook.OnWakingUpLate -= Progress.Opened;
			ModHook.OnModAssetsLoaded -= AssetsLoaded;
			ModHook.OnModConfigApplied -= MachineMotion.ConfigApplied;
			ModHook.OnCreateTooltipLate -= Tooltip;
			ModHook.OnPaperOpened -= PharmaGuide.Opened;
			ModHook.OnPlaceInventorInventoryItemEarly -= DoctorStock.PlaceMachines;
			ModHook.OnPlaceInventorInventoryItemLate -= DoctorStock.PlaceStock;
			ModHook.OnAfterhourArriveLate -= DoctorStock.Arrived;
			ModHook.OnAfterhourLeaveEarly -= SupplyRetry.LeavingAfterhour;
			ModHook.OnLeavingStoreEarly -= SupplyRetry.CancelRetry;
			ModHook.OnShutterClosedEarly -= SupplyRetry.CancelRetry;
			ChannelPresentation.RestoreNativeRuntime();
			ModHelper.RemoveNetworkUpgrades(Id);
			Catalog.Cleanup();
			if (ModHook.Instance != null)
			{
				var tick = ModHook.Instance.GetComponent<ExpansionTick>();
				if (tick != null) UnityEngine.Object.Destroy(tick);
			}
		}

		private void DifficultyApplied(string _)
		{
			sessionReady = sessionPending = false;
			savedPurity = null;
			Progress.ResetSession();
			MachineMotion.ResetViews();
			StorePatches.OnDifficultyApplied();
			WatchLocale();
		}

		private void NewGame(string _)
		{
			savedPurity = null;
			ChemistUpgrades.RegisterUpgrades();
			OnSessionReady();
		}

		private void OnSessionReady()
		{
			if (!Enabled || sessionReady) return;
			if (!sessionPending) StorePatches.OnInventoryReady();
			sessionPending = true;
			if (localizedManifest == null || StorePatches.WaitingForLocale) return;

			Catalog.EnsureChemistrySynced();
			sessionPending = false;
			IsotopeHighlights.Clear();
			TradeAdapter.ClearReferences();
			Progress.Loaded();
			if (StorePatches.AfterSalesReady) CertificationClaims.Restore();
			PharmaGuide.RefreshOpen();
			ReprojectAllManagedItems();
			if (ModHook.Instance != null && ModHook.Instance.GetComponent<ExpansionTick>() == null)
				ModHook.Instance.gameObject.AddComponent<ExpansionTick>();
			sessionReady = true;
		}

		private static void RememberSavedPurity()
		{
			// LoadGame clears this list before OnGameLoadedLate, including grades it could not attach.
			savedPurity = PlayerStore.Instance.savedItemFeatureList?
				.Where(feature => feature?.category == "CATEGORY_CHEMICAL_PURITY")
				.ToLookup(feature => feature.parentItemUniqueId);
		}

		private static IEnumerable<GameItem> StoreItems(EmporiumEntry store)
		{
			// Vanilla's general inventory walk omits the sold and hireling roots.
			return store.GetAllItems().Concat(GraphUtils.FindAllChildrenType<GameItem>(store.soldElement))
				.Concat(GraphUtils.FindAllChildrenType<GameItem>(store.hirelingInv)).Where(item => item != null).Distinct();
		}

		private static void ReprojectAllManagedItems()
		{
			var grades = savedPurity;
			savedPurity = null;
			var store = EmporiumEntry.Instance;
			if (store == null) return;
			foreach (var item in StoreItems(store))
			{
				var grade = grades?[item.uniqueId].FirstOrDefault();
				if (grade != null && BrandCertification.IsManagedMedicine(item) &&
					!ReferenceEquals(item.FindItemFeatureByCategory(grade.category), grade))
				{
					item.RemoveFeatureByCategory(grade.category);
					item.itemFeatures.Add(grade);
				}
				ReprojectItem(item);
			}
		}

		internal static void ReprojectItem(GameItem item)
		{
			RefreshAppearance(item);
			if (item.identifier == MedicineCatalog.Black)
			{
				if (item.IsGameItemType("NARCOTIC") || item.IsTag("NARCOTIC")) item.RemoveGameItemType("NARCOTIC");
				if (GeneralHelper.IsItemOwned(item)) SynaprestPurity.Bind(item);
			}
			if (item.identifier == Immunivax.NativeItemId) Immunivax.EnsureNativeComposition(item);
			else if (item.identifier == MedicineCatalog.Pink) Oxymo.RestoreGrade(item);
			else if (Catalog.Find(item.identifier) is RecipeSpec spec) Catalog.RestoreComposition(item, spec);
			BrandCertification.Restore(item);
			switch (item.identifier)
			{
				case MedicineCatalog.Certifier:
					CertificationSupplies.SetContraband(item, 2);
					break;
				case MedicineCatalog.Chip:
				case MedicineCatalog.CarmichealPlate:
				case MedicineCatalog.PastelPlate: CertificationSupplies.SetContraband(item, 3); break;
			}
			if (item.identifier == MedicineCatalog.Certifier || item.identifier == MedicineCatalog.Centrifuge)
			{
				var modules = MachineHelper.GetModuleInv(item);
				if (modules != null)
				{
					ModuleEffectHelper.ComputeAllModuleTempStat(modules.childItems);
					ModuleHelper.ComputeModuleEffect(modules.childItems, item);
					ModuleHelper.ApplyBasicModuleEffect(modules, null, item);
				}
				MachineMotion.Track(item);
			}
		}

		private static void RefreshAppearance(GameItem item)
		{
			switch (item.identifier)
			{
				case MedicineCatalog.Certifier: CertificateMachine.Appearance(item); break;
				case MedicineCatalog.Centrifuge: Centrifuge.Appearance(item); break;
				case MedicineCatalog.Chip: CertificationSupplies.ChipAppearance(item); break;
				case MedicineCatalog.CarmichealPlate: CompanyPlates.Appearance(item, CompanyPlates.Carmicheal); break;
				case MedicineCatalog.PastelPlate: CompanyPlates.Appearance(item, CompanyPlates.Pastel); break;
				case MedicineCatalog.Immunivax: Immunivax.Appearance(item); break;
			}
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
			Catalog.EnsureChemistrySynced();
			if (!sessionReady || EmporiumEntry.Instance == null) return;
			foreach (var item in StoreItems(EmporiumEntry.Instance))
			{
				RefreshAppearance(item);
				BrandCertification.RefreshLabel(item);
			}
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
			else Catalog.EnsureChemistrySynced();
		}

		internal static Sprite Art(string key)
		{
			if (string.IsNullOrEmpty(key))
			{
				return null;
			}
			LoadedMod loadedMod = ModLoader.Mods.FirstOrDefault((LoadedMod m) => m.Manifest?.ID == Id);
			if (loadedMod == null || !loadedMod.Sprites.TryGetValue(key, out var value))
			{
				return null;
			}
			return value;
		}

		private static void Tooltip(RichTextBuilder builder, GameItem item)
		{
			if (!Enabled)
			{
				return;
			}
			SynaprestPurity.Tooltip(builder, item);
			if (item?.identifier == CertificationSupplies.ChipId) CertificationSupplies.AddChipTooltip(builder, item);
			if (item?.identifier == CertificateMachine.ItemId) CertificateMachine.AddTrayTooltip(builder, item);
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
	internal sealed class ExpansionTick : MonoBehaviour
	{
		private void Update()
		{
			if (!Entry.Enabled) return;
			if (MachineMotion.NeedsUpdate) MachineMotion.Tick();
			IsotopeHighlights.Tick();
		}

	}
	internal static class DoseComposition
	{
		internal const string ActiveIngredientTag = "ACTIVATE_INGREDIENT_TAG";

		internal static bool Matches(GameItem dose, string ingredient) =>
			dose != null && !string.IsNullOrEmpty(ingredient) && ChemicalProductHelper.HasChemicalPurity(dose) &&
			string.Equals(ingredient, dose.GetTagReadonly(ActiveIngredientTag).GetString(), StringComparison.Ordinal);

		internal static bool Reaches(GameItem dose, double minimum)
		{
			double measured = ChemicalProductHelper.GetPurity(dose);
			return measured >= minimum && !double.IsInfinity(measured);
		}
	}

	internal static class Immunivax
	{
		internal const string ItemId = MedicineCatalog.Immunivax;
		internal const string NativeItemId = MedicineCatalog.NativeImmunivax;

		internal const string Ingredient = Liquids.Immunivax;

		private static double MinimumPurity => Settings.Current.Drugs[Drug.Immunivax].MinimumPurity;

		private static void Postfix(GameItem __result)
		{
			if (!Entry.Enabled || TradeAdapter.CreatingReference || __result == null) return;
			if (!SaveManager.IsDecoding) EnsureNativeComposition(__result);
		}

		internal static void EnsureNativeComposition(GameItem item)
		{
			if (!Entry.Enabled) return;
			var recipe = Catalog.Find(ItemId);
			Catalog.PrepareDoseIngredient(recipe);
			if (!item.IsTag("CHEM_ITEM_TAG")) item.EnableTag("CHEM_ITEM_TAG");
			if (ChemicalHelper.GetTotalVolume(item) <= 0)
				Catalog.FillMissingDose(item, recipe);
			Catalog.RestoreProductGrade(item, Ingredient);
		}

		internal static GameItem Create(RecipeSpec recipe)
		{
			GameItem gameItem = ItemDirectory.CreateEmptyItem(MedicineCatalog.Immunivax).SetSpriteAndShape("Items/items_medical", "injector_purple_large");
			if (!SaveManager.IsDecoding) Appearance(gameItem);
			gameItem.unitValue = recipe.Value;
			gameItem.SetGameItemType("MEDICAL");
			AudioHelper.InitInjectorAudio(gameItem);
			InsInjectorHelper.Init(gameItem);
			gameItem.ModifyTag("INJECTOR_BODY", delegate(TagState tag)
			{
				tag.Enable().SetInt(0);
			});
			gameItem.ModifyTag("INJECTOR_INDICATOR", delegate(TagState tag)
			{
				tag.Enable().SetInt(0);
			});
			gameItem.ModifyTag("INJECTOR_COLOR", delegate(TagState tag)
			{
				tag.Enable().SetInt(-1);
			});
			gameItem.ModifyTag("INJECTOR_COMPANY", delegate(TagState tag)
			{
				tag.Enable().SetString(L.T("immunivax_self_batch", "自制批次"));
			});
			gameItem.ModifyTag("INJECTOR_MODEL", delegate(TagState tag)
			{
				tag.Enable().SetString("Immunivax");
			});
			Catalog.InitializeComposition(gameItem, recipe);
			gameItem.canActivateSlotItemFunc = (GameItem dose, GameInventory _, SlotMarker __) => CanUse(dose);
			gameItem.mayActivateSlotItemFunc = (GameItem dose, GameInventory _, SlotMarker __) => CanUse(dose);
			gameItem.onActivateSlotItemFunc = delegate(GameItem dose, GameInventory _, SlotMarker __)
			{
				Activate(dose);
			};

			ModHelper.SetSource(gameItem, Entry.Id, Entry.DisplayName);
			return gameItem;
		}

		internal static void Appearance(GameItem item)
		{
			item.name = L.T("item_immunivax_name", "免疫宁注射器");
			item.shortDescription = L.T("item_immunivax_desc", "暂时抑制哨兵崩溃综合征的症状。真实纯度达到{0}%时可使用。", MinimumPurity.ToString("g", L.NumberCulture));
			item.useSpriteFromMod = false;
			item.SetSprite("Items/items_medical", "injector_purple_large");
		}

		private static bool IsEffective(GameItem item) =>
			DoseComposition.Matches(item, Ingredient) && DoseComposition.Reaches(item, MinimumPurity);

		private static bool CanUse(GameItem item)
		{
			if (!Entry.Enabled || !PlayerStore.HasInstance || item?.identifier != ItemId) return false;
			var player = PlayerStore.Instance;
			if (player.healthData == null || player.startingPerks == null) return false;
			if (item.parentInventory == null || item.unitCount < 1 || !GeneralHelper.IsItemEffectivelyOwned(item))
				return false;
			return HealthData.CanUseImmunivax() && IsEffective(item);
		}

		private static void Activate(GameItem item)
		{
			if (CanUse(item))
			{
				HealthData healthData = PlayerStore.Instance.healthData;
				int daysSinceSentinelInjection = healthData.daysSinceSentinelInjection;
				string key = ((daysSinceSentinelInjection >= 10) ? "health_immunivax_feel_much_better" : ((daysSinceSentinelInjection >= 7) ? "health_immunivax_feel_better" : ((daysSinceSentinelInjection >= 2) ? "health_immunivax_feel_slightly" : "health_immunivax_feel_none")));
				healthData.daysSinceSentinelInjection = 0;
				if (item.unitCount > 1)
				{
					item.SetUnitCount(item.unitCount - 1);
				}
				else
				{
					item.Destroy();
				}
				StoreUIManager.Instance?.Notify(LocHelper.GetLocalizedMechanic("health_immunivax_smooth") + LocHelper.GetLocalizedMechanic(key));
			}
		}
	}
	internal static class ImmunivaxInspection
	{
		private static bool Prefix(GameItem gameItem, ref bool __result)
		{
			if (gameItem?.identifier != MedicineCatalog.Immunivax)
			{
				return true;
			}
			__result = false;
			return false;
		}
	}
	internal static class PharmaCertificate
	{
		internal const string DocumentId = MedicineCatalog.CarmichealPlate;
		internal const string DocumentTag = SaveKeys.Plate;
		internal const string PillId = MedicineCatalog.LoosePill;

		internal static GameItem CreateDocument() => CompanyPlates.Create(CompanyPlates.Carmicheal);
	}
	internal static class CertificateLabelProtection
	{
		private static bool Prefix(ItemFeature __0, ref bool __result)
		{
			if (!BrandCertification.IsDefect(__0) && __0?.identifier != BrandCertification.PendingFeatureId && __0?.identifier != BrandCertification.CertifiedFeatureId)
			{
				return true;
			}
			__result = false;
			return false;
		}
	}
	internal static class CertificateStackProtection
	{
		private static void Postfix(GameItem __instance, GameItem otherItem, ref bool __result)
		{
			if (__result && Entry.Enabled) __result = BrandCertification.CanStack(__instance, otherItem);
		}
	}
	internal static class ProductionGuards
	{
		internal static bool Applies(string id)
		{
			return Catalog.Find(id) != null;
		}

		internal static bool CanSelect(string id)
		{
			if (Applies(id))
			{
				if (Entry.Enabled)
				{
					return ChemistUpgrades.IsRecipeUnlocked(id);
				}
				return false;
			}
			return true;
		}

		internal static void RefreshChoices(ChemFinisherUIManager manager)
		{
			if (manager == null || manager.LayoutGroup == null)
			{
				return;
			}
			ChemFinishElement[] componentsInChildren = manager.LayoutGroup.GetComponentsInChildren<ChemFinishElement>(includeInactive: true);
			foreach (ChemFinishElement chemFinishElement in componentsInChildren)
			{
				if (Catalog.Find(chemFinishElement.identifier) == null)
				{
					continue;
				}
				if (chemFinishElement.identifier == MedicineCatalog.LicensedPill)
				{
					chemFinishElement.gameObject.SetActive(value: false);
					continue;
				}
				bool flag = CanSelect(chemFinishElement.identifier);
				Button[] componentsInChildren2 = chemFinishElement.GetComponentsInChildren<Button>(includeInactive: true);
				for (int j = 0; j < componentsInChildren2.Length; j++)
				{
					componentsInChildren2[j].interactable = flag;
				}
				if (chemFinishElement.dryTMP != null && !flag)
				{
					chemFinishElement.dryTMP.text = (Entry.Enabled ? ChemistUpgrades.LockedReason(chemFinishElement.identifier) : L.T("mod_disabled_restart", "专利药制作与认证已停用，请重启游戏。"));
				}
			}
		}
	}
	internal static class FinisherOptionsGuard
	{
		private static void Postfix(ChemFinisherUIManager __instance)
		{
			ProductionGuards.RefreshChoices(__instance);
		}
	}
	internal static class FinisherSelectionGuard
	{
		private static bool Prefix(string identifier)
		{
			return ProductionGuards.CanSelect(identifier);
		}
	}
	internal static class FinisherElementGuard
	{
		private static bool Prefix(ChemFinishElement __instance)
		{
			return ProductionGuards.CanSelect(__instance.identifier);
		}
	}
	internal static class FinisherOutputMarking
	{
		private static void Postfix(GameItem chem)
		{
			if (!Entry.Enabled || chem == null || !ProductionGuards.Applies(chem.identifier))
			{
				return;
			}
			RecipeSpec recipe = Catalog.Find(chem.identifier);
			if (recipe != null)
			{
				ChemicalProductHelper.InitChemicalProduct(chem, recipe.Ingredient);
			}
			BrandCertification.MarkOutput(chem);
		}
	}
	internal static class FinisherRecipeGuard
	{
		private static bool Prefix(ChemFinisherRecipe __instance, GameItem container, ref bool __result)
		{
			if (!Entry.Enabled || !ProductionGuards.Applies(__instance.identifier))
			{
				return true;
			}
			if (ProductionGuards.CanSelect(__instance.identifier))
			{
				return true;
			}
			__result = false;
			return false;
		}
	}
	internal static class SynaprestPurity
	{
		private sealed class DoseControls
		{
			private DoseCheck can, may;
			private DoseAction activate;

			// Each replacement closes over the delegate it found. If another mod chains our
			// older delegate, that chain still reaches its original end after a later rebind.
			private static T Install<T>(T current, ref T installed, Func<T, T> wrap) where T : Delegate
			{
				if (installed == null || current != installed)
					installed = wrap(current);
				return installed;
			}

			internal void Attach(GameItem item)
			{
				item.canActivateSlotItemFunc = Install(item.canActivateSlotItemFunc, ref can, GuardCheck);
				item.mayActivateSlotItemFunc = Install(item.mayActivateSlotItemFunc, ref may, GuardCheck);
				item.onActivateSlotItemFunc = Install(item.onActivateSlotItemFunc, ref activate, GuardAction);
			}

			private static DoseCheck GuardCheck(DoseCheck previous) =>
				(item, inventory, slot) => IsBlackInjector(item) ? CanUse(item) : previous?.Invoke(item, inventory, slot) == true;

			private static DoseAction GuardAction(DoseAction previous) => (item, inventory, slot) =>
			{
				if (IsBlackInjector(item)) UseDose(item);
				else previous?.Invoke(item, inventory, slot);
			};
		}

		private static void UseDose(GameItem item)
		{
			var reason = DisabledReason(item);
			if (reason != null)
			{
				StoreUIManager.Instance?.Notify(L.T("synaprest_cannot_use", "无法使用黑针：{0}", reason), "sec");
				return;
			}
			PlayerStore.Instance.healthData.RemoveOneRandomAddiction();
			if (item.unitCount > 1) item.SetUnitCount(item.unitCount - 1);
			else item.Destroy();
		}

		private const string ItemId = MedicineCatalog.Black;

		private static double MinimumPurity => Settings.Current.Drugs[Drug.Synaprest].MinimumPurity;

		private static readonly ConditionalWeakTable<GameItem, DoseControls> bindings = new ConditionalWeakTable<GameItem, DoseControls>();

		private static void Postfix(GameItem gameItem)
		{
			if (Entry.Enabled && !TradeAdapter.CreatingReference && gameItem != null)
			{
				Bind(gameItem);
			}
		}

		private static bool IsBlackInjector(GameItem item)
		{
			return item?.identifier == MedicineCatalog.Black;
		}

		internal static void Bind(GameItem item) => bindings.GetOrCreateValue(item).Attach(item);

		private static bool HasPlayer()
		{
			if (!PlayerStore.HasInstance) return false;
			var player = PlayerStore.Instance;
			return player.healthData != null && player.startingPerks != null;
		}

		private static bool CanUse(GameItem item)
		{
			return DisabledReason(item) == null;
		}

		internal static bool HasRecipeComposition(GameItem item) =>
			item?.IsTag(DoseComposition.ActiveIngredientTag) == true &&
			DoseComposition.Matches(item, Catalog.Find(ItemId)?.Ingredient);

		internal static bool HasEffectivePurity(GameItem item) =>
			HasRecipeComposition(item) && DoseComposition.Reaches(item, MinimumPurity);

		private static string DisabledReason(GameItem item)
		{
			if (!IsBlackInjector(item))
			{
				return L.T("synaprest_err_not_black", "不是黑针。");
			}
			if (!Entry.Enabled)
			{
				return L.T("synaprest_err_disabled", "专利药制作与认证已停用，请重启游戏后再使用黑针。");
			}
			if (!HasPlayer())
			{
				return L.T("synaprest_err_no_save", "尚未进入有效存档。");
			}
			if (item.unitCount <= 0 || item.parentInventory == null)
			{
				return L.T("synaprest_err_not_in_inv", "药品不在可用库存中。");
			}
			if (!GeneralHelper.IsItemOwned(item))
			{
				return L.T("synaprest_err_not_owned", "需要先拥有这份药品。");
			}
			if (!HasRecipeComposition(item))
			{
				return L.T("synaprest_err_no_comp", "缺少塞纳普斯成分或纯度记录。");
			}
			if (!DoseComposition.Reaches(item, MinimumPurity))
			{
				return L.T("synaprest_err_low_purity", "纯度不足{0}%。", MinimumPurity.ToString("g", L.NumberCulture));
			}
			if (!HealthData.CanUseSynaprest())
			{
				return L.T("synaprest_err_no_addiction", "当前没有可治疗的成瘾。");
			}
			return null;
		}

		internal static void Tooltip(RichTextBuilder builder, GameItem item)
		{
			if (builder == null || !IsBlackInjector(item) || (!Entry.Enabled && !bindings.TryGetValue(item, out var _)))
			{
				return;
			}
			builder.AddLine(L.T("synaprest_tip_effect", "纯度至少{0}%时，可随机解除一项现有成瘾；每次消耗1份。", MinimumPurity.ToString("g", L.NumberCulture)));
			if (HasRecipeComposition(item))
			{
				double purity = ChemicalProductHelper.GetPurity(item);
				if (!double.IsNaN(purity) && !double.IsInfinity(purity))
				{
					builder.AddLine(L.T("synaprest_tip_purity", "当前纯度：{0}%", purity.ToString("0.##", L.NumberCulture)));
				}
			}
			string text = DisabledReason(item);
			if (text != null)
			{
				builder.AddLine(L.T("synaprest_tip_blocked", "无法使用：{0}", text));
			}
		}
	}
	internal static class Oxymo
	{
		private static void Postfix(GameItem __result, string ability)
		{
			if (Entry.Enabled && !TradeAdapter.CreatingReference && ability == MedicineCatalog.Pink && __result != null)
			{
				Catalog.InitializeComposition(__result, Catalog.Find(MedicineCatalog.Pink));
			}
		}

		private static void MigrateNativeDoseTags(TagSystem tags)
		{
			Dictionary<string, TagState> dict = tags.dict;
			string text = tags.GetTag("ACTIVATE_INGREDIENT_TAG").GetString();
			if ((string.IsNullOrEmpty(text) || text == Liquids.Dream) && dict.TryGetValue(Liquids.DreamPart, out var value) && value.GetInt() > 0)
			{
				TagState tag = tags.GetTag(Liquids.OxymoPart);
				long num = (long)tag.GetInt() + (long)value.GetInt();
				if (num <= int.MaxValue)
				{
					tag.Enable().SetInt((int)num);
					dict.Remove(Liquids.DreamPart);
				}
			}
			tags.EnableTag("CHEM_ITEM_TAG").EnableTag("BLENDABLE_TAG").EnableTag("SOLUBLE_TAG")
				.EnableTag("CHEMICAL_PRODUCT_TAG");
			tags.GetTag("ACTIVATE_INGREDIENT_TAG").Enable().SetString(Liquids.Oxymo);
			if (dict.TryGetValue("CHEMICAL_INTENT_TAG", out var value2) && value2.GetInt() == 3)
			{
				dict.Remove("CHEMICAL_INTENT_TAG");
			}
		}

		internal static void RestoreGrade(GameItem item)
		{
			if (!Entry.Enabled || item?.identifier != MedicineCatalog.Pink)
			{
				return;
			}
			// A vanilla injector first loaded with the mod needs its chemical composition.
			if (!item.state.IsTag("CHEMICAL_PRODUCT_TAG") || item.state.GetTag("ACTIVATE_INGREDIENT_TAG").GetString() != Liquids.Oxymo || ChemicalHelper.GetTotalVolume(item) <= 0)
			{
				MigrateNativeDoseTags(item.state);
				item.ValidateShapeState();
			}
			if (ChemicalHelper.GetTotalVolume(item) <= 0)
			{
				var recipe = Catalog.Find(MedicineCatalog.Pink);
				Catalog.FillMissingDose(item, recipe, defaultActiveUL: recipe.Volume * 7 / 10);
			}
			Catalog.RestoreProductGrade(item, Liquids.Oxymo);
		}
	}
	internal static class OxymoReaction
	{
		private static void Postfix(GameItem container, ref int __result)
		{
			if (BottleReaction.Tick(container, Drug.Oxymo)) __result = 1;
		}
	}

	internal static class PhagimycinReaction
	{
		private static void Postfix(GameItem container, ref int __result)
		{
			if (BottleReaction.Tick(container, Drug.Phagimycin)) __result = Math.Max(1, __result);
		}
	}

	internal static class PhagimycinLiquidChanged
	{
		internal static void Postfix(GameItem __0)
		{
			if (!Entry.Enabled) return;
			BottleReaction.LiquidChanged(__0, Drug.Phagimycin);
			BottleReaction.LiquidChanged(__0, Drug.Immunivax);
			BottleReaction.LiquidChanged(__0, Drug.Salve);
		}
	}

	internal static class ImmunivaxReaction
	{
		private static void Postfix(GameItem container, ref int __result)
		{
			if (BottleReaction.Tick(container, Drug.Immunivax)) __result = Math.Max(1, __result);
		}
	}
}
