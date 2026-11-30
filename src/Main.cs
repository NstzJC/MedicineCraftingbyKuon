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
using Newtonsoft.Json.Linq;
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

		private static string previousSynaprestName;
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
					previousSynaprestName ??= liquid.displayName;
					liquid.displayName = L.IsChinese ? IngredientName(spec) : previousSynaprestName;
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
			if (previousSynaprestName != null)
			{
				var liquid = Liquid.GetLiquidFromId(Liquids.Synaprest);
				if (liquid?.displayName == "塞纳普斯" || liquid?.displayName == L.T("liq_synaprest", "塞纳普斯")) liquid.displayName = previousSynaprestName;
			}
			previousSynaprestName = null;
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
			if (StorePatches.WaitingForLocale)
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

		internal static string Roman(int tier)
		{
			return tier switch
			{
				3 => "III", 
				2 => "II", 
				_ => "IV", 
			};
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
			if (Entry.Enabled && !MedicineBuyer.CreatingReference && __result != null)
			{
				RecipeSpec recipeSpec = Catalog.Find(__result.identifier);
				Catalog.InitializeComposition(__result, recipeSpec);
			}
		}
	}
	internal static class ChannelPresentation
	{
		internal const string Group = Entry.Id + ".Chemist";

		internal const string Label = "化学家";

		private static int Tier(string id)
		{
			return id switch
			{
				"RETIRED_CHEMIST" => 1, 
				MedicineCatalog.UpgradeII => 2,
				MedicineCatalog.UpgradeIII => 3,
				MedicineCatalog.UpgradeIV => 4,
				_ => 0, 
			};
		}

		internal static void Apply(NetworkUpgrade upgrade)
		{
			if (!Entry.Enabled || upgrade == null)
			{
				return;
			}
			int tier = Tier(upgrade.id);
			if (tier != 0)
			{
				upgrade.subtitle = Group;
				upgrade.subtitleProvider = () => L.T("channel_chemist", "化学家");
				upgrade.tab = "";
				upgrade.titleProvider = () => L.T("channel_chemist_tier", "化学家 {0}", (tier == 1) ? "I" : Catalog.Roman(tier));
				upgrade.iconKey = "RETIRED_CHEMIST";
				upgrade.recommended = false;
			}
		}

		internal static void Refresh(Dictionary<string, NetworkUpgrade> upgrades)
		{
			if (upgrades == null || !Entry.Enabled) return;
			foreach (var upgrade in upgrades.Values) Apply(upgrade);
		}

		internal static void RestoreNativeRuntime()
		{
			if (PlayerStore.HasInstance && PlayerStore.Instance.networkUpgrade != null && PlayerStore.Instance.networkUpgrade.TryGetValue("RETIRED_CHEMIST", out var value) && value.subtitle == Group)
			{
				value.subtitle = "Referral";
				value.subtitleProvider = null;
				value.titleProvider = null;
				value.tab = "";
				value.iconKey = null;
			}
		}
	}
	[HarmonyPatch(typeof(NetworkUpgrade), "InitUpgradeDict")]
	internal static class ChemistChannelDefinitions
	{
		private static void Postfix(Dictionary<string, NetworkUpgrade> __result) =>
			ChannelPresentation.Refresh(__result);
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
		public const string Id = "MedicineCraftingbyKuon";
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
				ModHook.OnModItemDirectoryInit += Catalog.Register;
				ModHook.OnGameLoadedInit += Progress.RegisterUpgrades;
				ModHook.OnDifficultyApplied += DifficultyApplied;
				ModHook.OnGameLoadedNormal += RememberSavedPurity;
				ModHook.OnGameLoadedLate += OnSessionReady;
				ModHook.OnNewGameStarted += NewGame;
				ModHook.OnNetworkUpgradeUnlocked += Progress.Upgraded;
				ModHook.OnShutterOpenedLate += Progress.Opened;
				ModHook.OnShutterClosedEarly += MedicineBuyer.ClearReferences;
				ModHook.OnReturningStoreLate += Progress.Opened;
				ModHook.OnWakingUpLate += Progress.Opened;
				ModHook.OnModAssetsLoaded += AssetsLoaded;
				ModHook.OnCreateTooltipLate += Tooltip;
				ModHook.OnPaperOpened += PharmaGuide.Opened;
				ModHook.OnPlaceInventorInventoryItemEarly += Progress.DoctorMachineStock;
				ModHook.OnPlaceInventorInventoryItemLate += Progress.DoctorStock;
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
			MedicineBuyer.ClearReferences();
			MachineMotion.Clear();
			ModHook.OnModItemDirectoryInit -= Catalog.Register;
			ModHook.OnGameLoadedInit -= Progress.RegisterUpgrades;
			ModHook.OnDifficultyApplied -= DifficultyApplied;
			ModHook.OnGameLoadedNormal -= RememberSavedPurity;
			ModHook.OnGameLoadedLate -= OnSessionReady;
			ModHook.OnNewGameStarted -= NewGame;
			ModHook.OnNetworkUpgradeUnlocked -= Progress.Upgraded;
			ModHook.OnShutterOpenedLate -= Progress.Opened;
			ModHook.OnShutterClosedEarly -= MedicineBuyer.ClearReferences;
			ModHook.OnReturningStoreLate -= Progress.Opened;
			ModHook.OnWakingUpLate -= Progress.Opened;
			ModHook.OnModAssetsLoaded -= AssetsLoaded;
			ModHook.OnCreateTooltipLate -= Tooltip;
			ModHook.OnPaperOpened -= PharmaGuide.Opened;
			ModHook.OnPlaceInventorInventoryItemEarly -= Progress.DoctorMachineStock;
			ModHook.OnPlaceInventorInventoryItemLate -= Progress.DoctorStock;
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
			StorePatches.OnDifficultyApplied();
			WatchLocale();
		}

		private void NewGame(string _)
		{
			savedPurity = null;
			Progress.RegisterUpgrades();
			OnSessionReady();
		}

		private void OnSessionReady()
		{
			if (!Enabled || sessionReady) return;
			StorePatches.OnInventoryReady();
			sessionPending = true;
			if (localizedManifest == null || StorePatches.WaitingForLocale) return;

			Catalog.EnsureChemistrySynced();
			sessionPending = false;
			sessionReady = true;
			IsotopeHighlights.Clear();
			MedicineBuyer.ClearReferences();
			Progress.Loaded();
			CertificationClaims.Restore();
			PharmaGuide.RefreshOpen();
			ReprojectAllManagedItems();
			if (ModHook.Instance != null && ModHook.Instance.GetComponent<ExpansionTick>() == null)
				ModHook.Instance.gameObject.AddComponent<ExpansionTick>();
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
				case MedicineCatalog.Certifier: CertificationSupplies.SetContraband(item, 2); break;
				case MedicineCatalog.Chip:
				case MedicineCatalog.CarmichealPlate:
				case MedicineCatalog.PastelPlate: CertificationSupplies.SetContraband(item, 3); break;
			}
			MachineMotion.Track(item);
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
			return Progress.IsRecipeUnlocked(itemId);
		}

		public static string LockedReason(string itemId)
		{
			return Progress.LockedReason(itemId);
		}
	}
	internal sealed class ExpansionTick : MonoBehaviour
	{
		private float next;

		private void Update()
		{
			if (Entry.Enabled)
			{
				MachineMotion.Tick();
				IsotopeHighlights.Tick();
			}
			if (Entry.Enabled && !(Time.unscaledTime < next))
			{
				next = Time.unscaledTime + 0.5f;
				Progress.Tick();
				Progress.TickDoctorStock();
			}
		}
	}
	internal static class RetiredChemistExpansion
	{
		private static void Postfix(StoreClient __result)
		{
			if (Entry.Enabled && __result != null)
			{
				Progress.ConfigureClient(__result);
			}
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
			if (!Entry.Enabled || MedicineBuyer.CreatingReference || __result == null) return;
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
					return Progress.IsRecipeUnlocked(id);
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
					chemFinishElement.dryTMP.text = (Entry.Enabled ? Progress.LockedReason(chemFinishElement.identifier) : L.T("mod_disabled_restart", "专利药制作与认证已停用，请重启游戏。"));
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
	internal static class Progress
	{
		private sealed class State
		{

			
			public bool CertificationGuideDelivered;

			public DoctorMachineOffer CentrifugeSale = new DoctorMachineOffer();

			public DoctorMachineOffer CertifierSale = new DoctorMachineOffer();

			public int ChipOfferedDay = -1;

			public int StockDay = -1;

			public int StockVisit = -1;

			public int StockTier;

			public List<string> StockItemIds = new List<string>();

			public List<string> StockOfferedIds = new List<string>();

			public bool StockDone;

			[JsonIgnore]
			public bool Invalid;

			internal State Clone() => new State
			{
				CertificationGuideDelivered = CertificationGuideDelivered,
				CentrifugeSale = CentrifugeSale?.Clone() ?? new DoctorMachineOffer(),
				CertifierSale = CertifierSale?.Clone() ?? new DoctorMachineOffer(),
				ChipOfferedDay = ChipOfferedDay,
				StockDay = StockDay,
				StockVisit = StockVisit,
				StockTier = StockTier,
				StockItemIds = StockItemIds != null ? new List<string>(StockItemIds) : new List<string>(),
				StockOfferedIds = StockOfferedIds != null ? new List<string>(StockOfferedIds) : new List<string>(),
				StockDone = StockDone,
				Invalid = Invalid
			};
		}

		private sealed class Visit
		{
			public bool Started;
		}

		internal const string StateKey = SaveKeys.ChemistProgress;

		private const string NativeUpgrade = "RETIRED_CHEMIST";

		private static readonly string[] ChemistUpgrades = { NativeUpgrade, MedicineCatalog.UpgradeII, MedicineCatalog.UpgradeIII, MedicineCatalog.UpgradeIV };

		private static readonly string[] Roman = new string[5] { "", "I", "II", "III", "IV" };

		private static ConditionalWeakTable<StoreClient, Visit> visits = new ConditionalWeakTable<StoreClient, Visit>();

		private static bool ticking;

		private static string lastInvalidState;
		private static string cachedRaw;
		private static State cachedState;

		internal static void ResetSession()
		{
			cachedRaw = lastInvalidState = null;
			cachedState = null;
		}

		private static bool Active
		{
			get
			{
				if (Entry.Enabled)
				{
					return PlayerStore.HasInstance;
				}
				return false;
			}
		}

		private static int Day
		{
			get
			{
				if (StoreStation.Instance != null)
				{
					return StoreStation.Instance.dayCounter;
				}
				return 0;
			}
		}

		private static StoreClient Current
		{
			get
			{
				if (!PlayerStore.HasInstance)
				{
					return null;
				}
				return PlayerStore.Instance.currentClientInstance?.GetClientBlueprint();
			}
		}

		private static int VisitCount
		{
			get
			{
				var tracker = PlayerStore.HasInstance ? PlayerStore.Instance.storeClientManager?.permanentClientTracker : null;
				return tracker != null && tracker.TryGetValue("retired_chemist", out int visit) ? visit : 0;
			}
		}

		internal static int Tier
		{
			get
			{
				if (!Active) return 0;
				int unlocked = 0;
				foreach (var upgrade in ChemistUpgrades)
				{
					if (!HasUpgrade(upgrade)) break;
					unlocked++;
				}
				return unlocked;
			}
		}

		private static State Read()
		{
			string data = ModHelper.GetModData(Entry.Id, StateKey);
			if (data == null)
			{
				cachedRaw = null;
				cachedState = null;
				return new State();
			}
			if (cachedState != null && string.Equals(data, cachedRaw, StringComparison.Ordinal))
			{
				return cachedState.Clone();
			}
			State parsed = ParseState(data);
			cachedRaw = data;
			cachedState = parsed;
			return parsed.Clone();
		}

		private static State ParseState(string modData)
		{
			State state = null;
			try
			{
				JObject document = JObject.Parse(modData);
				if (new string[]
				{
					"StockDay", "StockVisit", "StockTier",
					"StockItemIds", "StockOfferedIds", "StockDone"
				}.All((string name) => document.Property(name) != null))
				{
					state = document.ToObject<State>();
				}
			}
			catch (Exception)
			{
			}
			if (state == null || state.StockItemIds == null || state.StockOfferedIds == null || state.StockItemIds.Any(string.IsNullOrEmpty) || state.StockOfferedIds.Any((string id) => !state.StockItemIds.Contains(id)))
			{
				if (lastInvalidState != modData)
				{
					Entry.Warn("进度记录无法读取，已保留原记录并暂停交付与收费。");
				}
				lastInvalidState = modData;
				return new State
				{
					Invalid = true
				};
			}
			return state;
		}

		private static void Save(State state)
		{
			if (!state.Invalid)
			{
				string json = JsonConvert.SerializeObject(state);
				ModHelper.SetModData(Entry.Id, StateKey, json);
				cachedRaw = json;
				cachedState = state.Clone();
			}
		}

		private static bool HasUpgrade(string id)
		{
			if (PlayerStore.HasInstance && PlayerStore.Instance.networkUpgrade != null && PlayerStore.Instance.networkUpgrade.TryGetValue(id, out var value) && value != null)
			{
				return value.IsUnlocked();
			}
			return false;
		}

		internal static void RegisterUpgrades()
		{
			// Rev13's registration API creates PlayerStore if called before a game exists.
			if (!PlayerStore.HasInstance) return;
			for (int i = 2; i <= ChemistUpgrades.Length; i++)
			{
				int level = i;
				string[] array = new string[1] { ChemistUpgrades[i - 2] };
				ModHelper.AddNetworkUpgrade(Entry.Id, ChemistUpgrades[i - 1], Settings.Current.UpgradeCosts[i - 2], ChannelPresentation.Group, () => L.T("channel_chemist_tier", "化学家 {0}", Roman[level]), () => UpgradeDescription(level), null, "", "RETIRED_CHEMIST", array, 0, () => L.T("channel_chemist", "化学家"));
			}
		}

		internal static void Loaded()
		{
			if (!Active) return;
			for (int i = 2; i <= ChemistUpgrades.Length; i++)
			{
				NetworkUpgrade networkUpgrade = ModHelper.GetNetworkUpgrade(ChemistUpgrades[i - 1]);
				if (networkUpgrade != null)
				{
					networkUpgrade.cost = Settings.Current.UpgradeCosts[i - 2];
					networkUpgrade.prerequisite = new List<string> { ChemistUpgrades[i - 2] };
					networkUpgrade.isRepeatable = false;
					networkUpgrade.cooldownCurrent = (networkUpgrade.cooldownDuration = 0);
				}
			}
			ChannelPresentation.Refresh(PlayerStore.Instance.networkUpgrade);
			StoreClient current = Current;
			if (current?.identifier == "retired_chemist")
			{
				ConfigureClient(current);
				State state = Read();
				if (!state.Invalid && (current.isIntroduced || current.mainDialogue.isEndActionExecuted || (state.StockDay == Day && state.StockVisit == VisitCount)))
				{
					BeginStock(visits.GetValue(current, (StoreClient _) => new Visit()));
				}
			}
			Tick();
		}

		private static string UpgradeDescription(int tier)
		{
			return tier switch
			{
				2 => L.T("upgrade_chemist_2", "获赠《专利药制作及认证指南》，解锁噬菌霉素片和奥克西莫配方。化学家出售卡迈克尔母版。指南丢失后可向化学家或博士补购。"),
				3 => L.T("upgrade_chemist_3", "指南新增南丁格尔软膏和免疫宁配方。药品认证机可向博士购买。可使用通用模组提高机器质量。"),
				_ => L.T("upgrade_chemist_4", "指南新增塞纳普斯配方。化学家开始出售帕斯泰尔母版，每次来访另售 {0} 支原厂塞纳普斯注射器。", SynaprestPerVisit),
			};
		}

		internal static void Upgraded(string id)
		{
			if (Active && id != NativeUpgrade && ChemistUpgrades.Contains(id))
			{
				PharmaGuide.RefreshOpen();
				Tick();
			}
		}

		internal static void Opened()
		{
			if (Active)
			{
				Tick();
			}
		}

		internal static void Tick()
		{
			if (!Active || ticking || EmporiumEntry.Instance?.frontInvinvElement == null || PlayerStore.Instance.playerLocation != PlayerStore.PlayerLocation.IN_STORE)
			{
				return;
			}
			ticking = true;
			try
			{
				State state = Read();
				if (state.Invalid) return;
				int tier = Tier;
				DeliverGuide(state, tier);
				if (PlayerStore.Instance.storeState == PlayerStore.StoreState.OPEN)
				{
					StoreClient current = Current;
					if (current?.identifier == "retired_chemist" && visits.TryGetValue(current, out var value) && value.Started)
					{
						OfferStock(current, state);
					}
				}
			}
			finally
			{
				ticking = false;
			}
		}

		private static void DeliverGuide(State state, int tier)
		{
			if (tier < 2 || state.CertificationGuideDelivered) return;
			bool needsGift = !PharmaGuide.HasGuide(EmporiumEntry.Instance.GetAllOwnedItems());
			if (needsGift)
			{
				var guide = DirectoryMaster.Create<GameItem>(PharmaGuide.ItemId);
				if (guide == null || !DeliverDurableGift(guide)) return;
			}
			state.CertificationGuideDelivered = true;
			Save(state);
			if (needsGift) StoreUIManager.Instance?.Notify(L.T("notify_guide_delivered", "《专利药制作及认证指南》已送达，请查看后柜或随身库存。"), "sec");
		}

		private static bool PlaceDurableGift(GameItem item)
		{
			var store = EmporiumEntry.Instance;
			return TryPlaceGift(store.backInvinvElement, item) || TryPlaceGift(store.invElement, item);
		}

		private static bool TryPlaceGift(GameGridInventory inventory, GameItem gift)
		{
			if (inventory == null) return false;
			var slot = SelectGiftSlot(inventory, gift, inventory.TryFindOneValidInventorySlot(gift));
			if (slot == null) return false;
			try
			{
				slot.TryAcceptOnce(1);
			}
			catch (Exception ex)
			{
				Entry.Warn("交付赠品时出错：" + ex.Message);
			}
			return gift.parentInventory != null;
		}

		private static SlotMarker SelectGiftSlot(GameGridInventory inventory, GameItem gift, SlotMarker preferred)
		{
			bool IsDirect(SlotMarker slot) => slot?.inventory == inventory && slot.targetItem == null;
			if (preferred == null) return null;
			if (IsDirect(preferred)) return preferred.numTransfer > 0 ? preferred : null;
			foreach (var position in GiftPlacements(inventory.inventoryShape, gift.modifiedShape))
			{
				var slot = inventory.TryInventorySlot(gift, 1, position);
				if (IsDirect(slot) && slot.numTransfer > 0) return slot;
			}
			return null;
		}

		private static IEnumerable<GridShape> GiftPlacements(GridShape grid, GridShape footprint)
		{
			// Rotation takes precedence over row and column when several direct slots fit.
			var placement = new GridShapeBuilder(footprint);
			for (int rotation = 0; rotation < 4; rotation++)
			{
				placement.SetTransform(0, 0, flipped: false, rotation);
				for (int row = 0; row < grid.height; row++)
					for (int column = 0; column < grid.width; column++)
						yield return placement.SetPosition(column, row).Build();
			}
		}

		private static bool DeliverDurableGift(GameItem item)
		{
			GeneralHelper.SetItemOwned(item);
			if (PlaceDurableGift(item))
			{
				return true;
			}
			item.Destroy();
			return false;
		}

		private static bool AtDoctor => Active && PlayerStore.Instance.playerLocation == PlayerStore.PlayerLocation.INVENTOR;

		internal static void DoctorMachineStock(List<GameItem> playerItems)
		{
			if (!AtDoctor) return;
			State state = Read();
			if (!state.Invalid) StockMachines(state, playerItems);
		}

		internal static void DoctorStock(List<GameItem> playerItems)
		{
			if (!AtDoctor) return;
			var counter = EmporiumEntry.Instance?.frontInvinvElement;
			if (counter == null) return;
			State state = Read();
			if (!state.Invalid && state.CertificationGuideDelivered &&
				PharmaGuide.ShouldStock(Tier, playerItems ?? Enumerable.Empty<GameItem>(), counter.childItems))
				PlayerStore.Instance.TryAddDirectSellingItemToTable(PharmaGuide.ItemId);
			TickDoctorStock();
		}

		private static void StockMachines(State state, List<GameItem> playerItems)
		{
			var counter = EmporiumEntry.Instance?.frontInvinvElement;
			if (counter == null) return;
			int day = Day;
			HashSet<string> owned = null;
			bool Stock(DoctorMachineOffer offer, string id, int width, int height, int seed)
			{
				bool newDay = offer.Day != day;
				if (newDay)
				{
					owned ??= new HashSet<string>(OwnedItems().Concat(playerItems ?? Enumerable.Empty<GameItem>())
						.Where(i => i != null).Select(i => i.identifier));
					offer.Prepare(day, owned.Contains(id), PlayerStore.Instance.saveSlotId, seed);
				}
				return offer.TryPlace(counter, id, width, height) || newDay;
			}
			bool changed = Stock(state.CentrifugeSale ??= new DoctorMachineOffer(), Centrifuge.Id, 4, 3, 0x435446);
			changed |= Stock(state.CertifierSale ??= new DoctorMachineOffer(), CertificateMachine.ItemId, 3, 3, 0x434552);
			if (changed) Save(state);
		}

        internal static void TickDoctorStock()
		{
			if (!AtDoctor || EmporiumEntry.Instance?.frontInvinvElement == null)
			{
				return;
			}
			State state = Read();
			if (state.Invalid) return;
			StockMachines(state, null);
			if (Day % 7 == 1 && state.ChipOfferedDay != Day &&
				DoctorMachineOffer.HasCounterSpace(EmporiumEntry.Instance.frontInvinvElement, CertificationSupplies.ChipCells, CertificationSupplies.ChipCells))
            {
                var chip = CertificationSupplies.CreateChip();
                GeneralHelper.SetItemOwned(chip, false);
                if (PlayerStore.Instance.TryAddDirectSellingItemToTable(chip))
                {
                    state.ChipOfferedDay = Day;
                    Save(state);
                }
                else if (chip.parentInventory == null) chip.Destroy();
            }

		}

		internal static bool IsRecipeUnlocked(string id)
		{
			if (id == MedicineCatalog.LicensedPill) return false;
			var recipe = Catalog.Find(id);
			return recipe == null || Tier >= recipe.Tier;
		}

		internal static string LockedReason(string id)
		{
			if (id == MedicineCatalog.LicensedPill)
			{
				return L.T("locked_licensed_pill", "请先制作无证噬菌霉素片，再用药品认证机办理认证。操作见《专利药制作及认证指南》。");
			}
			if (IsRecipeUnlocked(id))
			{
				return null;
			}
			if (!Active)
			{
				return L.T("locked_need_save", "载入存档并启用专利药制作与认证后可用。");
			}
			var recipe = Catalog.Find(id);
			return L.T("locked_need_tier", "先升至退休化学家 {0}。", Roman[recipe.Tier]);
		}

		private static IEnumerable<GameItem> OwnedItems()
		{
			if (EmporiumEntry.Instance == null)
			{
				return Enumerable.Empty<GameItem>();
			}
			return from item in EmporiumEntry.Instance.GetAllItems()
				where item != null && GeneralHelper.IsItemEffectivelyOwned(item)
				select item;
		}

		internal static void ConfigureClient(StoreClient client)
		{
			if (!Active || client == null || client.identifier != "retired_chemist" || visits.TryGetValue(client, out var _))
			{
				return;
			}
			Visit visit = new Visit();
			visits.Add(client, visit);
			client.clientIntent = StoreClient.ClientIntent.SELLNBUY;
			Dialogue dialogue = client.mainDialogue;
			while (dialogue.nextDialogue != null)
			{
				dialogue = dialogue.nextDialogue;
			}
			Dialogue dialogue2 = dialogue;
			dialogue2.endAction = (Action)Delegate.Combine(dialogue2.endAction, (Action)delegate
			{
				if (Active && Current == client)
				{
					BeginStock(visit);
					OfferStock(client);
				}
			});
		}

		private const string SynaprestInjector = MedicineCatalog.Black;
		private const int SynaprestPerVisit = 5;
		private static readonly string[] ChemistStock = { PharmaGuide.ItemId, CompanyPlates.CarmichealPlate, CompanyPlates.PastelPlate };

		private static bool ShouldStockItem(string id, int tier)
		{
			if (tier < 2) return false;
			if (id == SynaprestInjector) return tier >= 4;
			if (id == PharmaGuide.ItemId)
				return PharmaGuide.ShouldStock(tier, EmporiumEntry.Instance.GetAllOwnedItems(), EmporiumEntry.Instance.frontInvinvElement.childItems);
			bool unlockedPlate = id == CompanyPlates.CarmichealPlate || (id == CompanyPlates.PastelPlate && tier >= 4);
			return unlockedPlate && !OwnedItems().Any(item => item.identifier == id);
		}

		private static void BeginStock(Visit visit)
		{
			State state = Read();
			if (state.Invalid)
			{
				return;
			}
			visit.Started = true;
			bool changed = state.StockDay != Day || state.StockVisit != VisitCount;
			if (changed)
			{
				state.StockDay = Day;
				state.StockVisit = VisitCount;
				state.StockTier = Tier;
				state.StockItemIds = ChemistStock.Where(id => ShouldStockItem(id, state.StockTier)).ToList();
				state.StockOfferedIds = new List<string>();
				state.StockDone = state.StockItemIds.Count == 0;
			}
			if (ShouldStockItem(SynaprestInjector, state.StockTier) && !state.StockItemIds.Contains(SynaprestInjector))
			{
				state.StockItemIds.AddRange(Enumerable.Repeat(SynaprestInjector, SynaprestPerVisit));
				state.StockDone = false;
				changed = true;
			}
			if (changed) Save(state);
		}

		private static bool TryOfferChemistItem(string id, int tier)
		{
			if (!ShouldStockItem(id, tier)) return true;
			var item = DirectoryMaster.Item(id);
			if (item == null) return false;
			GeneralHelper.SetItemOwned(item, own: false);
			if (!GraphUtils.CanAccept(EmporiumEntry.Instance.frontInvinvElement, item))
			{
				item.Destroy();
				return false;
			}
			bool placed = PlayerStore.Instance.TryAddDirectSellingItemToTable(item);
			if (!placed && item.parentInventory == null) item.Destroy();
			return placed;
		}

		private static void OfferStock(StoreClient client, State state = null)
		{
			if (!Active || Current != client || PlayerStore.Instance.storeState != PlayerStore.StoreState.OPEN)
			{
				return;
			}
			state ??= Read();
			if (state.Invalid || state.StockDone || state.StockTier < 2 || state.StockDay != Day || state.StockVisit != VisitCount)
			{
				return;
			}
			FillChemistCounter(state, TryOfferChemistItem);
		}

		private static void FillChemistCounter(State state, Func<string, int, bool> offer)
		{
			var remaining = new List<string>(state.StockItemIds);
			foreach (var offered in state.StockOfferedIds) remaining.Remove(offered);
			var blocked = new HashSet<string>();
			foreach (string stockItemId in remaining)
			{
				if (blocked.Contains(stockItemId)) continue;
				if (!offer(stockItemId, state.StockTier))
				{
					blocked.Add(stockItemId);
					continue;
				}
				state.StockOfferedIds.Add(stockItemId);
				Save(state);
			}
			if (blocked.Count > 0) return;
			state.StockDone = true;
			Save(state);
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
			if (Entry.Enabled && !MedicineBuyer.CreatingReference && gameItem != null)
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
			if (Entry.Enabled && !MedicineBuyer.CreatingReference && ability == MedicineCatalog.Pink && __result != null)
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

	internal static class MedicineRefusal
	{
		private static bool Prefix(StoreClient __instance, GameItem gameItem, bool ignoreContents, ref bool __result)
		{
			string id = MedicineBuyer.ReferenceId(gameItem);
			if (id == null) return true;
			var verdict = TradeAdapter.Verdict(TradeAdapter.Item(gameItem, sale: true), TradeAdapter.Buyer(__instance, id));
			if (verdict.Route == PurchaseRoute.Refuse) { __result = true; return false; }
			if (verdict.Route != PurchaseRoute.CheckReference) return true;
			var sample = MedicineBuyer.Reference(id);
			if (sample != null && __instance.IsClientBuyingThisItem(sample, ignoreContents))
				return true; // Run the normal refusal checks on the actual dose.
			__result = true;
			return false;
		}

		private static void Postfix(GameItem gameItem, Func<GameItem, bool> ___willAcceptItemPreference, ref bool __result)
		{
			// These vanilla buyers store their individual grade cutoff inside their substance preference.
			if (!__result && ___willAcceptItemPreference?.Method.DeclaringType?.DeclaringType == typeof(StoreClientListTierSubstance) &&
				MedicineBuyer.ReferenceId(gameItem) != null && ChemicalProductHelper.HasChemicalPurity(gameItem))
				__result = !___willAcceptItemPreference(gameItem);
		}
	}
	internal static class MedicineBuyer
	{
		private static readonly Dictionary<string, GameItem> references = new Dictionary<string, GameItem>();
		[ThreadStatic] internal static bool CreatingReference;

		internal static bool IsReference(GameItem item) => item?.identifier != null &&
			references.TryGetValue(item.identifier, out var sample) && ReferenceEquals(item, sample);

		internal static string ReferenceId(GameItem item)
		{
			if (!Entry.Enabled || !MedicineCatalog.TryGetItem(item?.identifier, out var medicine) ||
				!GeneralHelper.IsItemOwned(item) || IsReference(item)) return null;
			return medicine.ReferenceId;
		}

		internal static GameItem Reference(string id)
		{
			if (references.TryGetValue(id, out var sample) && !(sample is GameItemElement old && old.IsDestroyed()))
				return sample;
			bool previous = CreatingReference;
			CreatingReference = true;
			try { sample = DirectoryMaster.Create<GameItem>(id); }
			finally { CreatingReference = previous; }
			if (sample == null) return null;
			references[id] = sample;
			GeneralHelper.SetItemOwned(sample);
			if (sample is GameItemElement view) view.handler.gameObject.SetActive(false);
			return sample;
		}

		internal static void ClearReferences()
		{
			foreach (var sample in references.Values)
				if (!(sample is GameItemElement view && view.IsDestroyed())) sample.Destroy();
			references.Clear();
		}

		private static bool Prefix(StoreClient __instance, GameItem gameItem, bool ignoreContents, ref bool __result)
		{
			if (ReferenceId(gameItem) == null) return true;
			// MedicineRefusal asks for the vanilla SKU first and then inspects this particular dose.
			__result = !__instance.IsClientRefusingItem(gameItem, ignoreContents);
			return false;
		}
	}

	internal static class MedicineBuyerDialogue
	{
		private static void Postfix(StoreClient __instance, ref Func<GameItem, bool> __result)
		{
			if (!Entry.Enabled || __result == null) return;
			var original = __result;
			__result = item => MedicineBuyer.ReferenceId(item) != null ? __instance.IsClientBuyingThisItem(item) : original(item);
		}
	}
}
