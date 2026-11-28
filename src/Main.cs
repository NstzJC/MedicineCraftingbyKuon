using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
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
using UnityEngine.UI;

[assembly: TargetFramework(".NETStandard,Version=v2.1")]
namespace MedicineCraftingbyKuon
{
	[HarmonyPatch(typeof(TypeHelper), "GetTypeDisplayName")]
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

		internal static RecipeSpec[] All => Settings.Current.Recipes.ToArray();

		internal static RecipeSpec Find(string id)
		{
			return Settings.Current.Recipes.FirstOrDefault((RecipeSpec r) => r.Id == id);
		}

		internal static void InstallChemistry()
		{
			Liquid liquidFromId = Liquid.GetLiquidFromId("synaprest");
			if (previousSynaprestName == null)
			{
				previousSynaprestName = liquidFromId.displayName;
			}
			if (L.IsChinese)
			{
				liquidFromId.displayName = L.T("liq_synaprest", "塞纳普斯");
			}
			else if (!string.IsNullOrEmpty(previousSynaprestName))
			{
				liquidFromId.displayName = previousSynaprestName;
			}
			AddLiquid("pe_oxymo", L.T("liq_oxymo", "奥克西莫"), 5, "9f526d");
			RecipeSpec[] all = All;
			foreach (RecipeSpec r in all)
			{
				AddLiquid(r.Ingredient, IngredientName(r), 5, "a1ac8b");
				ChemFinisherRecipe chemFinisherRecipe = ChemFinisherRecipe.chemFinisherRecipes.FirstOrDefault((ChemFinisherRecipe x) => x.identifier == r.Id);
				if (chemFinisherRecipe == null)
				{
					chemFinisherRecipe = new ChemFinisherRecipe
					{
						identifier = r.Id
					};
					ChemFinisherRecipe.chemFinisherRecipes.Add(chemFinisherRecipe);
					ownedRecipes.Add(chemFinisherRecipe);
				}
				if (ownedRecipes.Contains(chemFinisherRecipe))
				{
					chemFinisherRecipe.displayName = DisplayName(r);
					chemFinisherRecipe.requiredVolume = r.Volume;
					chemFinisherRecipe.isRequireDry = true;
					chemFinisherRecipe.activeIngredientId = r.Ingredient;
				}
			}
		}

		internal static void Cleanup()
		{
			foreach (var recipe in ownedRecipes) ChemFinisherRecipe.chemFinisherRecipes.Remove(recipe);
			ownedRecipes.Clear();
			if (previousSynaprestName != null)
			{
				var liquid = Liquid.GetLiquidFromId("synaprest");
				if (liquid?.displayName == "塞纳普斯" || liquid?.displayName == L.T("liq_synaprest", "塞纳普斯")) liquid.displayName = previousSynaprestName;
			}
			previousSynaprestName = null;
		}

		private static void AddLiquid(string id, string name, int particleSize, string color)
		{
			// The save stores microlitres by currentPart. Keep the same key in both native registries.
			Liquid liquid = Liquid.Liquids.FirstOrDefault(part => part.identifier == id);
			if (liquid == null) Liquid.LiquidDict.TryGetValue(id, out liquid);
			if (liquid == null)
			{
				liquid = new Liquid
				{
					identifier = id,
					displayName = name,
					part = "PART_" + id.ToUpperInvariant(),
					currentPart = "CURRENT_PART_" + id.ToUpperInvariant(),
					particleSize = particleSize,
					baseMaxPurityFromMachine = 12,
					basePurifierRemoveAmount = 4000,
					filterMinimumPurity = 0.0,
					filterDurabilityUsage = 2,
					filterVolumeRemoved = 1000,
					color = color
				};
			}
			else if (id.StartsWith("pe_", StringComparison.Ordinal))
			{
				liquid.displayName = name;
			}
			Liquid.LiquidDict[id] = liquid;
			if (!Liquid.Liquids.Contains(liquid)) Liquid.Liquids.Add(liquid);
		}

		internal static string DisplayName(RecipeSpec r)
		{
			if (!r.Original)
			{
				return r.Id == "PE_immunivax" ? L.T("item_immunivax_name", r.Name) : r.Name;
			}
			string key = "item_" + r.Id + "_name";
			return LocHelper.GetLocalizedOrDefault("Item", key, r.Name);
		}

		internal static string IngredientName(RecipeSpec r)
		{
			return r.Ingredient switch
			{
				"pe_antibiotic" => L.T("liq_antibiotic", "噬菌霉素"),
				"pe_salve" => L.T("liq_salve", "南丁格尔软膏"),
				"pe_immunivax" => L.T("liq_immunivax", "伊缪宁维克"),
				"synaprest" => L.T("liq_synaprest", "塞纳普斯"),
				"pe_oxymo" => L.T("liq_oxymo", "奥克西莫"),
				_ => Liquid.GetLiquidFromId(r.Ingredient)?.displayName ?? r.Name,
			};
		}

		private static string LiquidName(string id)
		{
			if (id == "pe_antibiotic_precursor")
			{
				return L.T("liq_antibiotic_precursor", "医药原料");
			}
			if (id == "fanta")
			{
				return L.T("liq_fanta", "镇痛原液");
			}
			if (id == "nomore")
			{
				return L.T("liq_nomore", "奥克莫吸原液");
			}
			RecipeSpec recipeSpec = All.FirstOrDefault((RecipeSpec r) => r.Ingredient == id);
			object obj;
			if (recipeSpec == null)
			{
				obj = Liquid.GetLiquidFromId(id)?.displayName;
				if (obj == null)
				{
					return id;
				}
			}
			else
			{
				obj = IngredientName(recipeSpec);
			}
			return (string)obj;
		}

		internal static string RawItemId(RecipeSpec r)
		{
			return "PE_raw_" + r.Ingredient;
		}

		internal static void Register(ModItemDirectory directory)
		{
			if (!directory.Has(CertificationSupplies.ChipId)) directory.Add(CertificationSupplies.ChipId, CertificationSupplies.CreateChip);
			if (!directory.Has(Centrifuge.Id)) directory.Add(Centrifuge.Id,Centrifuge.Create);
			InstallChemistry();
			foreach (RecipeSpec item in All.Where((RecipeSpec x) => !x.Original))
			{
				RecipeSpec spec = item;
				if (!directory.Has(spec.Id))
				{
					directory.Add(spec.Id, () => Immunivax.Create(Find(spec.Id)));
				}
			}
			foreach (RecipeSpec item3 in from x in All
				where x.RawPrice > 0
				group x by x.Ingredient into g
				select g.First())
			{
				RecipeSpec spec3 = item3;
				if (!directory.Has(RawItemId(spec3)))
				{
					directory.Add(RawItemId(spec3), () => RawBottle(Find(spec3.Id)));
				}
			}
			if (!directory.Has("PE_reducing_agent"))
			{
				directory.Add("PE_reducing_agent", ReducingBottle);
			}
			if (!directory.Has("PE_caffeine_solution"))
			{
				directory.Add("PE_caffeine_solution", () => SupplyBottle("caffeine", L.T("supply_caffeine_name", "咖啡因原液"), Settings.Current.CaffeinePrice));
			}
			if (!directory.Has("PE_stabilizer_solution"))
			{
				directory.Add("PE_stabilizer_solution", () => SupplyBottle("stabilizing_agent", L.T("supply_stabilizer_name", "稳定剂原液"), Settings.Current.StabilizerPrice));
			}
			if (!directory.Has("PE_fanta_solution"))
			{
				directory.Add("PE_fanta_solution", () => SupplyBottle("fanta", L.T("supply_fanta_name", "镇痛原液"), Settings.Current.FantaPrice, 3));
			}
			if (!directory.Has("PE_fat_solution"))
			{
				directory.Add("PE_fat_solution", () => SupplyBottle("fat", L.T("supply_fat_name", "医用油脂"), Settings.Current.FatPrice));
			}
			if (!directory.Has("PE_pharma_certificate_2026_11_07"))
			{
				directory.Add("PE_pharma_certificate_2026_11_07", PharmaCertificate.CreateDocument);
			}
			if (!directory.Has(CompanyPlates.PastelPlate))
				directory.Add(CompanyPlates.PastelPlate, () => CompanyPlates.Create(CompanyPlates.Pastel));
			if (!directory.Has("PE_pharma_certifier_2026_11_07"))
			{
				directory.Add("PE_pharma_certifier_2026_11_07", CertificateMachine.Create);
			}
			// Existing handnotes keep their saved text. New games use the native paper item.
			foreach (string noteId in new[] { "PE_book_2", "PE_book_3", "PE_book_4", "PE_oxymo_formula" })
			{
				if (!directory.Has(noteId))
					directory.Add(noteId, () => ArchivedNote(noteId));
			}
		}

		internal static void AddNarcoticClassification(GameItem item)
		{
			item.SetGameItemType("NARCOTIC");
			item.onLoaded = (Action<GameItem>)Delegate.Combine(item.onLoaded, (Action<GameItem>)delegate(GameItem loaded)
			{
				if (Entry.Enabled)
				{
					loaded.SetGameItemType("NARCOTIC");
				}
			});
		}

		internal static void InitializeComposition(GameItem item, RecipeSpec r)
		{
			if (item != null && !item.IsTag("CHEMICAL_PRODUCT_TAG"))
			{
				ChemicalHelper.InitChemItem(item, isBlendable: true, isSoluble: true);
				if (ChemicalHelper.GetTotalVolume(item) <= 0) FillStockDose(item, r);
				RestoreProductGrade(item, r.Ingredient);
			}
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
			var grade = ChemicalProductHelper.GetChemicalFeature(item);
			if (grade?.realCondition == null || grade.fakeCondition == null)
				ChemicalProductHelper.GradeProduct(item);
			else if (!item.IsTag("CHEMICAL_PRODUCT_PURITY_TAG"))
			{
				// GradeProduct would also replace a saved counterfeit label.
				int amount = item.GetTagReadonly(Liquid.GetCurrentPartFromId(active)).GetInt();
				double purity = 100.0 * amount / ChemicalHelper.GetTotalVolume(item);
				item.ModifyTag("CHEMICAL_PRODUCT_PURITY_TAG", tag => tag.Enable().SetDouble(purity));
			}
		}

		internal static void FillStockDose(GameItem item, RecipeSpec recipe)
		{
			ChemFinisherRecipe.SetCompositionByPurity(item, 60, 80, recipe.Volume, recipe.Ingredient);
		}

		private static GameItem ReducingBottle()
		{
			GameItem gameItem = DirectoryMaster.Item("mini_bottle");
			ChemicalHelper.RemoveAllLiquid(gameItem);
			WaterHelper.AddLiquid(gameItem, "reducing_agent", Settings.Current.ReducingAgentVolume);
			gameItem.name = L.T("supply_reducing_name", "还原剂补充瓶");
			gameItem.shortDescription = L.T("supply_reducing_desc", "化学反应通用试剂。");
			gameItem.unitValue = Settings.Current.ReducingAgentPrice;
			gameItem.SetGameItemType("CHEMICAL");
			WaterFeatureHelper.OnLiquidChanged(gameItem, exposeFeature: true);
			ModHelper.SetSource(gameItem, Entry.Id, Entry.DisplayName);
			return gameItem;
		}

		private static GameItem SupplyBottle(string ingredient, string name, int price, int contraband = 0)
		{
			GameItem gameItem = DirectoryMaster.Item("mini_bottle");
			ChemicalHelper.RemoveAllLiquid(gameItem);
			WaterHelper.AddLiquid(gameItem, ingredient, 20000);
			gameItem.name = name;
			gameItem.shortDescription = L.T("supply_bottle_desc", "20毫升{0}，可直接配用。", LiquidName(ingredient));
			gameItem.unitValue = price;
			gameItem.SetGameItemType("CHEMICAL");
			if (contraband > 0)
			{
				ContrabandHelper.InitContrabandItem(gameItem, contraband);
			}
			WaterFeatureHelper.OnLiquidChanged(gameItem, exposeFeature: true);
			ModHelper.SetSource(gameItem, Entry.Id, Entry.DisplayName);
			return gameItem;
		}

		private static GameItem RawBottle(RecipeSpec r)
		{
			GameItem gameItem = DirectoryMaster.Item("mini_bottle");
			ChemicalHelper.RemoveAllLiquid(gameItem);
			if (r.Id == "PE_immunivax")
			{
				int waterVolume = r.RawVolume / 13;
				ChemFinisherRecipe.SetCompositionByPurity(gameItem, 72, 87, r.RawVolume - waterVolume, r.Ingredient);
				WaterHelper.AddLiquid(gameItem, "water", waterVolume);
				gameItem.mayStackItemFunc = (GameItem _, GameItem __) => false;
			}
			else
			{
				WaterHelper.AddLiquid(gameItem, r.Ingredient, r.RawVolume);
			}
			gameItem.name = IngredientName(r);
			if (r.Ingredient == "pe_salve")
			{
				gameItem.onLoaded += loaded =>
				{
					if (loaded.name == "药膏原液") loaded.name = IngredientName(r);
				};
			}
			gameItem.shortDescription = L.T("raw_bottle_desc", "浓度与杂质以瓶内实际成分为准；可混入填料，成型按总混液占比取样。");
			gameItem.unitValue = r.RawPrice;
			gameItem.SetGameItemType("CHEMICAL");
			if (r.Contraband > 0)
			{
				ContrabandHelper.InitContrabandItem(gameItem, r.Contraband);
			}
			WaterFeatureHelper.OnLiquidChanged(gameItem, exposeFeature: true);
			if (r.Id == "PE_immunivax")
			{
				gameItem.unitValue = r.RawPrice;
			}
			ModHelper.SetSource(gameItem, Entry.Id, Entry.DisplayName);
			return gameItem;
		}

		private static GameItem ArchivedNote(string id)
		{
			string title = L.T("archived_note_title", "化学家的旧配方笔记");
			var note = PreBuiltItemHelper.CreateHandnote(L.T("archived_note_body", "配方已收录于《专利药制作及认证指南》。"), title, L.T("archived_note_author", "化学家"));
			note.identifier = id;
			note.name = title;
			note.unitValue = 0;
			note.EnableTag("IMPORTANT_TAG");
			ModHelper.SetSource(note, Entry.Id, Entry.DisplayName);
			return note;
		}

		internal static bool SupplyTooltip(RichTextBuilder builder, GameItem item)
		{
			if (item == null)
			{
				return false;
			}
			RecipeSpec recipeSpec = All.FirstOrDefault((RecipeSpec r) => r.RawPrice > 0 && RawItemId(r) == item.identifier);
			if (recipeSpec != null)
			{
				int totalVolume = WaterHelper.GetTotalVolume(item);
				int num = item.GetTagReadonly(Liquid.GetCurrentPartFromId(recipeSpec.Ingredient)).GetInt();
				builder.AddLine(L.T("tooltip_raw_summary", "{0}毫升混液，含{1}毫升{2}有效成分（{3}%）。",
					((double)totalVolume / 1000.0).ToString("0.###", CultureInfo.InvariantCulture),
					((double)num / 1000.0).ToString("0.###", CultureInfo.InvariantCulture),
					IngredientName(recipeSpec),
					((totalVolume > 0) ? ((double)num * 100.0 / (double)totalVolume) : 0.0).ToString("0.##", CultureInfo.InvariantCulture)));
				if (recipeSpec.Id == Immunivax.ItemId) builder.AddLine(L.T("tooltip_raw_immunivax_use", "可用于制作免疫宁和塞纳普斯。"), color: RenderHandler.ColorPalette.VeryLightCyan);
				builder.AddLine(L.T("tooltip_raw_forming_note", "成型按每份总混液取样；活性成分仅决定纯度和药效，0%也可做假药。"));
				return true;
			}
			string text;
			switch (item.identifier)
			{
			case "PE_bottle_pe_antibiotic_precursor":
				text = L.T("tooltip_precursor_antibiotic", "滤去残渣，蒸干后可压成无证噬菌霉素片。要做正规药片，再用母版认证。");
				break;
			case "PE_caffeine_solution":
				text = L.T("tooltip_supply_caffeine", "内含 20 mL 咖啡因，可用于免疫宁和原版配方。");
				break;
			case "PE_reducing_agent":
				text = L.T("tooltip_supply_reducing", "内含 20 mL 还原剂，可用于奥克莫吸等原版配方，也可制备塞纳普斯所需的芬太。");
				break;
			case "PE_stabilizer_solution":
				text = L.T("tooltip_supply_stabilizer", "{0}20毫升，可用于原版配方。", LiquidName("stabilizing_agent"));
				break;
			case "PE_fanta_solution":
				text = L.T("tooltip_supply_fanta", "内含20毫升芬太，可用于配制塞纳普斯。");
				break;
			case "PE_fat_solution":
				text = L.T("tooltip_supply_fat", "内含20毫升脂肪。");
				break;
			default:
				return false;
			}
			builder.AddLine(text, color: RenderHandler.ColorPalette.VeryLightCyan);
			return true;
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
	[HarmonyPatch]
	internal static class NativeDrugFactories
	{
		private static readonly Dictionary<string, string> ids = new Dictionary<string, string>
		{
			{ "UnlicensedPhagimycinPill", "unlicensed_phagimycin_pill" },
			{ "PhagimycinPill", "phagimycin_pill" },
			{ "HealingSalve", "salve" },
			{ "SynaprestInjector", "black_injector" }
		};

		private static IEnumerable<MethodBase> TargetMethods()
		{
			return ((IEnumerable<string>)ids.Keys).Select((Func<string, MethodBase>)((string name) => AccessTools.Method(typeof(MedsItemDirectory), name)));
		}

		private static void Postfix(MethodBase __originalMethod, GameItem __result)
		{
			if (Entry.Enabled && !MedicineBuyer.CreatingReference && __result != null)
			{
				RecipeSpec recipeSpec = Catalog.Find(ids[__originalMethod.Name]);
				if (recipeSpec?.Id == "black_injector")
				{
					Catalog.AddNarcoticClassification(__result);
				}
				Catalog.InitializeComposition(__result, recipeSpec);
				DrugSaleFeedback.EnsureIntent(__result, recipeSpec);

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
				"PE_RETIRED_CHEMIST_II" => 2, 
				"PE_RETIRED_CHEMIST_III" => 3, 
				"PE_RETIRED_CHEMIST_IV" => 4, 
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
	[HarmonyPatch(typeof(SoldItem), "GetGameItem")]
	internal static class DrugSaleFeedback
	{
		internal static void EnsureIntent(GameItem item, RecipeSpec recipe)
		{
			if (recipe != null && recipe.Id != "pink_injector" && ChemicalProductHelper.HasChemicalPurity(item) && ChemicalFeedbackHelper.GetChemicalIntent(item) == ChemicalFeedbackHelper.ChemicalIntent.NONE)
			{
				ChemicalFeedbackHelper.ChemicalIntent intent = ((!(recipe.Id == "black_injector")) ? ChemicalFeedbackHelper.ChemicalIntent.MEDICAL : ChemicalFeedbackHelper.ChemicalIntent.SYNAPREST);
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
	[HarmonyPatch(typeof(ChemicalFeedbackHelper), "IsSynaprest")]
	internal static class SoldBlackInjectorEffect
	{
		private static void Postfix(GameItem item, ref bool __result)
		{
			if (Entry.Enabled && item?.identifier == "black_injector" && ChemicalProductHelper.HasChemicalPurity(item))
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
				ModHook.OnModItemDirectoryInit += Catalog.Register;
				ModHook.OnGameLoadedInit += Progress.RegisterUpgrades;
				ModHook.OnGameLoadedEarly += Catalog.InstallChemistry;
				ModHook.OnGameLoadedLate += Loaded;
				ModHook.OnNewGameStarted += NewGame;
				ModHook.OnNetworkUpgradeUnlocked += Progress.Upgraded;
				ModHook.OnShutterOpenedLate += Progress.Opened;
				ModHook.OnShutterClosedEarly += MedicineBuyer.ClearReferences;
				ModHook.OnReturningStoreLate += Returned;
				ModHook.OnWakingUpLate += Returned;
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
			IsotopeHighlights.Clear();
			ChipReadout.Clear();
			ProductionGuards.RestoreOutputCallbacks();
			MedicineBuyer.ClearReferences();
			MachineMotion.Clear();
			ModHook.OnModItemDirectoryInit -= Catalog.Register;
			ModHook.OnGameLoadedInit -= Progress.RegisterUpgrades;
			ModHook.OnGameLoadedEarly -= Catalog.InstallChemistry;
			ModHook.OnGameLoadedLate -= Loaded;
			ModHook.OnNewGameStarted -= NewGame;
			ModHook.OnNetworkUpgradeUnlocked -= Progress.Upgraded;
			ModHook.OnShutterOpenedLate -= Progress.Opened;
			ModHook.OnShutterClosedEarly -= MedicineBuyer.ClearReferences;
			ModHook.OnReturningStoreLate -= Returned;
			ModHook.OnWakingUpLate -= Returned;
			ModHook.OnModAssetsLoaded -= AssetsLoaded;
			ModHook.OnCreateTooltipLate -= Tooltip;
			ModHook.OnPaperOpened -= PharmaGuide.Opened;
			ModHook.OnPlaceInventorInventoryItemEarly -= Progress.DoctorMachineStock;
			ModHook.OnPlaceInventorInventoryItemLate -= Progress.DoctorStock;
			ChannelPresentation.RestoreNativeRuntime();
			ModHelper.RemoveNetworkUpgrades(Id);
			Catalog.Cleanup();
		}

		private static void NewGame(string _)
		{
			Progress.RegisterUpgrades();
			Loaded();
		}

		private static void Loaded()
		{
			if (Enabled)
			{
				IsotopeHighlights.Clear();
				MedicineBuyer.ClearReferences();
				Catalog.InstallChemistry();
				Progress.Loaded();
				CertificationClaims.Restore();
				PharmaGuide.RefreshOpen();
				var store = EmporiumEntry.Instance;
				if (store != null) RestoreMedicineAfterLoad(store.GetAllItems());
				CertificateMachine.RefreshAppearance();
				MachineMotion.TrackLoaded();
				if (ModHook.Instance != null && ModHook.Instance.GetComponent<ExpansionTick>() == null)
				{
					ModHook.Instance.gameObject.AddComponent<ExpansionTick>();
				}
			}
		}

		// LoadGame replaces itemFeatures with the saved list after every item.onLoaded callback.
		internal static void RestoreMedicineAfterLoad(IEnumerable<GameItem> inventory)
		{
			SynaprestPurity.RestoreOwnedDoses(inventory, Catalog.Find("black_injector"));
			foreach (var item in inventory)
			{
				if (item == null) continue;
				if (item.identifier == Immunivax.NativeItemId)
					Immunivax.EnsureNativeComposition(item);
				else if (item.identifier == "pink_injector")
					Oxymo.RestoreGrade(item);
				else if (Catalog.Find(item.identifier) is RecipeSpec recipe)
				{
					if (recipe.Original && !ChemicalProductHelper.HasChemicalPurity(item)) Catalog.InitializeComposition(item, recipe);
					else if (ChemicalProductHelper.HasChemicalPurity(item) && ChemicalHelper.GetTotalVolume(item) > 0)
						Catalog.RestoreProductGrade(item, recipe.Ingredient);
				}
			}
		}

		private static void Returned()
		{
			if (Enabled)
			{
				Progress.Tick();
			}
		}

		private static void AssetsLoaded(LoadedMod mod)
		{
			if (mod?.Manifest?.ID == Id)
			{
				Settings.Load();
				CompanyPlates.SizeSprites(mod);
				foreach (var directory in UnityEngine.Object.FindObjectsOfType<ModItemDirectory>())
					Catalog.Register(directory);
			}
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
			BrandCertification.Tooltip(builder, item);
			if (item != null) Catalog.SupplyTooltip(builder, item);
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
	[HarmonyPatch(typeof(StoreClientListSpec), "CreateRetiredChemist")]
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

	[HarmonyPatch(typeof(MedsItemDirectory), "ImmunivaxInjector")]
	internal static class Immunivax
	{
		internal const string ItemId = "PE_immunivax";
		internal const string NativeItemId = "large_purple_injector";

		internal const string Ingredient = "pe_immunivax";

		internal const string SupplyId = "PE_raw_pe_immunivax";

		private const double MinimumPurity = 60.0;

		private static void Postfix(GameItem __result)
		{
			if (!Entry.Enabled || MedicineBuyer.CreatingReference || __result == null) return;
			if (!SaveManager.IsDecoding) EnsureNativeComposition(__result);
			__result.onLoaded += EnsureNativeComposition;
		}

		internal static void EnsureNativeComposition(GameItem item)
		{
			if (!Entry.Enabled) return;
			var recipe = Catalog.Find(ItemId);
			if (!Liquid.LiquidDict.ContainsKey(recipe.Ingredient)) Catalog.InstallChemistry();
			if (!item.IsTag("CHEM_ITEM_TAG")) item.EnableTag("CHEM_ITEM_TAG");
			if (ChemicalHelper.GetTotalVolume(item) <= 0)
			{
				Catalog.FillStockDose(item, recipe);
				item.ModifyTag("ACTIVATE_INGREDIENT_TAG", tag => tag.Enable().SetString(Ingredient));
			}
			Catalog.RestoreProductGrade(item, Ingredient);
		}

		internal static GameItem Create(RecipeSpec recipe)
		{
			GameItem gameItem = ItemDirectory.CreateEmptyItem("PE_immunivax").SetSpriteAndShape("Items/items_medical", "injector_purple_large");
			gameItem.name = L.T("item_immunivax_name", recipe.Name);
			gameItem.shortDescription = L.T("item_immunivax_desc", "暂时抑制哨兵崩溃综合征的症状。真实纯度达到60%时可使用。");
			gameItem.onLoaded += loaded =>
			{
				loaded.name = L.T("item_immunivax_name", "免疫宁注射器");
				loaded.shortDescription = L.T("item_immunivax_desc", "暂时抑制哨兵崩溃综合征的症状。真实纯度达到60%时可使用。");
			};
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
			DrugSaleFeedback.EnsureIntent(gameItem, recipe);
			gameItem.canActivateSlotItemFunc = (GameItem dose, GameInventory _, SlotMarker __) => CanUse(dose);
			gameItem.mayActivateSlotItemFunc = (GameItem dose, GameInventory _, SlotMarker __) => CanUse(dose);
			gameItem.onActivateSlotItemFunc = delegate(GameItem dose, GameInventory _, SlotMarker __)
			{
				Activate(dose);
			};

			ModHelper.SetSource(gameItem, Entry.Id, Entry.DisplayName);
			return gameItem;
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
	[HarmonyPatch(typeof(InspectionUIManager), "CanOpenConfrontPanel")]
	internal static class ImmunivaxInspection
	{
		private static bool Prefix(GameItem gameItem, ref bool __result)
		{
			if (gameItem?.identifier != "PE_immunivax")
			{
				return true;
			}
			__result = false;
			return false;
		}
	}
	internal static class PharmaCertificate
	{
		internal const string DocumentId = "PE_pharma_certificate_2026_11_07";
		internal const string DocumentTag = "PE_PHARMA_CERTIFICATE_TEMPLATE";
		internal const string PillId = "unlicensed_phagimycin_pill";

		internal static GameItem CreateDocument() => CompanyPlates.Create(CompanyPlates.Carmicheal);
	}
	[HarmonyPatch(typeof(StoreClient), "IsClientRefusingItem")]
	internal static class CertifiedPillBuyer
	{
		private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
		{
			MethodInfo original = AccessTools.Method(typeof(ContrabandHelper), "IsContraband", new Type[1] { typeof(GameItem) });
			MethodInfo replacement = AccessTools.Method(typeof(BrandCertification), nameof(BrandCertification.IsContrabandForBuyer));
			MethodInfo types = AccessTools.Method(typeof(GameItem), nameof(GameItem.GetGameItemType));
			MethodInfo buyerTypes = AccessTools.Method(typeof(BrandCertification), nameof(BrandCertification.TypesForBuyer));
			foreach (CodeInstruction instruction in instructions)
			{
				bool checksContraband = instruction.Calls(original);
				if (checksContraband || instruction.Calls(types))
				{
					CodeInstruction codeInstruction = new CodeInstruction(OpCodes.Ldarg_0);
					instruction.MoveLabelsTo(codeInstruction);
					yield return codeInstruction;
					instruction.opcode = OpCodes.Call;
					instruction.operand = checksContraband ? replacement : buyerTypes;
				}
				yield return instruction;
			}
		}
	}
	[HarmonyPatch]
	internal static class CertificateLabelProtection
	{
		private static IEnumerable<MethodBase> TargetMethods()
		{
			yield return AccessTools.Method(typeof(LabelerHelper), "CanEditLabel");
			yield return AccessTools.Method(typeof(LabelerHelper), "IsEditableLabelFeature");
		}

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
	[HarmonyPatch(typeof(GameItem), "MayStack")]
	internal static class CertificateStackProtection
	{
		private static void Postfix(GameItem __instance, GameItem otherItem, ref bool __result)
		{
			if (__result && Entry.Enabled) __result = BrandCertification.CanStack(__instance, otherItem);
		}
	}
	internal static class ProductionGuards
	{
		private static readonly ConditionalWeakTable<GameItem, Action> restoreOutput = new ConditionalWeakTable<GameItem, Action>();
		private static readonly FieldInfo buttonCallback = AccessTools.Field(typeof(MachineryButton), "callback");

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

		internal static void RestoreOutputCallbacks()
		{
			foreach (var entry in restoreOutput) entry.Value();
			restoreOutput.Clear();
		}

		internal static bool EnsureOutputCallback(GameItem machine)
		{
			if (machine == null)
			{
				return false;
			}
			if (restoreOutput.TryGetValue(machine, out var _))
			{
				return true;
			}
			MachineryStack obj = (machine?.contentWindow?.childElement as MachineryPanelRow)?.GetPanel("control")?.content as MachineryStack;
			string outputLabel = LocHelper.GetLocalizedMechanic("mech_chem_finisher_btn_output");
			MachineryButton machineryButton = obj?.elements.OfType<MachineryButton>().FirstOrDefault((MachineryButton candidate) => candidate.text == outputLabel);
			GameSlotInventory source = MachineHelper.GetBodyStorage(machine, 1) as GameSlotInventory;
			GameGridInventory output = MachineHelper.GetBodyStorage(machine, 2) as GameGridInventory;
			if (machineryButton == null || source == null || output == null)
			{
				return false;
			}
			BindOutputCallback(machine, machineryButton, source, output);
			return true;
		}

		private static void BindOutputCallback(GameItem machine, MachineryButton machineryButton, GameSlotInventory source, GameGridInventory output)
		{
			Action original = (Action)buttonCallback.GetValue(machineryButton);
			Action replacement = delegate
			{
				if (!Entry.Enabled)
				{
					original?.Invoke();
					return;
				}
				string id = machine.GetTagReadonly("SELECTED_CHEM_ID_TAG").GetString();
				if (!Applies(id))
				{
					original?.Invoke();
				}
				else
				{
					Output(machine, source, output, id);
				}
			};
			machineryButton.SetCallback(replacement);
			restoreOutput.Add(machine, () =>
			{
				// A later mod may have installed its own callback since this window opened.
				if (ReferenceEquals(buttonCallback.GetValue(machineryButton), replacement))
					machineryButton.SetCallback(original);
			});
		}

		internal static bool CanProcess(GameItem container, ChemFinisherRecipe recipe, int volume)
		{
			if (container != null && WaterHelper.GetTotalVolume(container) >= volume)
			{
				if (recipe.isRequireDry)
				{
					return !WaterHelper.IsWet(container);
				}
				return true;
			}
			return false;
		}

		private static int[] FillDose(GameItem product, int[] sourceParts, int volume, string ingredient, int loss)
		{
			ChemicalHelper.RemoveAllLiquid(product);
			int[] array = WaterHelper.SplitProportionally(sourceParts, volume);
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i] > 0)
				{
					ChemicalHelper.SetChemContentUL(product, Liquid.Liquids[i].identifier, array[i]);
				}
			}
			MachineChemFinisher.IntroduceImpurity(product, loss);
			ChemicalProductHelper.InitChemicalProduct(product, ingredient);
			BrandCertification.MarkOutput(product);
			return array;
		}

		private static void Output(GameItem machine, GameSlotInventory source, GameGridInventory output, string id)
		{
			if (!CanSelect(id) || !MachineChemFinisher.CanOutput(machine, source))
			{
				return;
			}
			ChemFinisherRecipe recipeById = ChemFinisherRecipe.GetRecipeById(id);
			GameItem childItem = source.childItem;
			int requiredVolume = recipeById.requiredVolume;
			GameItem gameItem = null;
			int[] array = null;
			SlotMarker slotMarker = null;
			GameItem gameItem2 = null;
			int num = 0;
			bool flag = false;
			try
			{
				gameItem = DirectoryMaster.Item(id);
				if (gameItem == null)
				{
					return;
				}
				gameItem.SetUnitCount(1);
				int[] liquidParts = WaterHelper.GetLiquidParts(childItem);
				int[] array2 = FillDose(gameItem, liquidParts, requiredVolume, recipeById.activeIngredientId, MachineChemFinisher.GetLoss(machine));
				slotMarker = output.TryFindOneValidInventorySlot(gameItem);
				if (slotMarker == null || slotMarker.numTransfer < 1 || source.childItem != childItem || !CanSelect(id) || machine.GetTagReadonly("SELECTED_CHEM_ID_TAG").GetString() != id || recipeById.requiredVolume != requiredVolume || !CanProcess(childItem, recipeById, requiredVolume) || !((ReadOnlySpan<int>)liquidParts).SequenceEqual((ReadOnlySpan<int>)WaterHelper.GetLiquidParts(childItem)))
				{
					return;
				}
				gameItem2 = slotMarker.targetItem;
				num = gameItem2?.unitCount ?? 0;
				array = liquidParts;
				for (int i = 0; i < array2.Length; i++)
				{
					if (array2[i] > 0)
					{
						int amount = liquidParts[i] - array2[i];
						childItem.ModifyTag(Liquid.Liquids[i].currentPart, delegate(TagState state)
						{
							state.Enable().SetInt(amount);
						}, skipValidate: true);
					}
				}
				flag = true;
				slotMarker.TryAcceptOnce(1);
			}
			finally
			{
				int num2;
				if (flag)
				{
					if (gameItem.parentInventory != null)
					{
						goto IL_01be;
					}
					GameInventory inventory = slotMarker.inventory;
					if (inventory != null)
					{
						List<GameItem> childItems = inventory.childItems;
						if (childItems != null && childItems.Contains(gameItem))
						{
							goto IL_01be;
						}
					}
					num2 = ((gameItem2 != null && gameItem2.unitCount > num && gameItem.unitCount < 1) ? 1 : 0);
				}
				else
				{
					num2 = 0;
				}
				goto IL_01c1;
				IL_01be:
				num2 = 1;
				goto IL_01c1;
				IL_01c1:
				bool flag2 = (byte)num2 != 0;
				try
				{
					if (flag2)
					{
						WaterFeatureHelper.OnLiquidContainerPourOutOf(childItem);
						AchievementTracker.Instance?.CheckLabPure(gameItem);
					}
					else if (array != null)
					{
						for (int num3 = 0; num3 < array.Length; num3++)
						{
							int amount2 = array[num3];
							childItem.ModifyTag(Liquid.Liquids[num3].currentPart, delegate(TagState state)
							{
								state.Enable().SetInt(amount2);
							}, skipValidate: true);
						}
					}
				}
				finally
				{
					if (!flag2 && gameItem != null && gameItem.parentInventory == null)
					{
						gameItem.Destroy();
					}
				}
			}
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
				if (chemFinishElement.identifier == "phagimycin_pill")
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
	[HarmonyPatch(typeof(ChemFinisherUIManager), "OpenUI")]
	internal static class FinisherOptionsGuard
	{
		private static void Postfix(ChemFinisherUIManager __instance)
		{
			ProductionGuards.RefreshChoices(__instance);
		}
	}
	[HarmonyPatch(typeof(ChemFinisherUIManager), "OnChemRecipeSelected")]
	internal static class FinisherSelectionGuard
	{
		private static bool Prefix(string identifier)
		{
			return ProductionGuards.CanSelect(identifier);
		}
	}
	[HarmonyPatch(typeof(ChemFinishElement), "OnButtonClick")]
	internal static class FinisherElementGuard
	{
		private static bool Prefix(ChemFinishElement __instance)
		{
			return ProductionGuards.CanSelect(__instance.identifier);
		}
	}
	[HarmonyPatch(typeof(MachineChemFinisher), nameof(MachineChemFinisher.CanOutput))]
	[HarmonyPriority(Priority.First)]
	internal static class FinisherMachineGuard
	{
		private static bool Prefix(GameItem machine, GameSlotInventory containerSlot, ref bool __result)
		{
			if (!Entry.Enabled || machine == null || !machine.IsTag("SELECTED_CHEM_ID_TAG"))
			{
				return true;
			}
			string id = machine.GetTagReadonly("SELECTED_CHEM_ID_TAG").GetString();
			if (!ProductionGuards.Applies(id))
			{
				return true;
			}
			__result = false;
			if (ProductionGuards.CanSelect(id) && ProductionGuards.EnsureOutputCallback(machine))
			{
				ChemFinisherRecipe recipeById = ChemFinisherRecipe.GetRecipeById(id);
				GameItem gameItem = containerSlot?.childItem;
				__result = recipeById != null && ProductionGuards.CanProcess(gameItem, recipeById, recipeById.requiredVolume);
			}
			return false;
		}
	}
	[HarmonyPatch(typeof(ChemFinisherRecipe), "CanOutput")]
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

		internal const string StateKey = "chemist_progress_2026_11_06";

		private const string NativeUpgrade = "RETIRED_CHEMIST";

		private static readonly string[] ChemistUpgrades = { NativeUpgrade, "PE_RETIRED_CHEMIST_II", "PE_RETIRED_CHEMIST_III", "PE_RETIRED_CHEMIST_IV" };

		private static readonly string[] Roman = new string[5] { "", "I", "II", "III", "IV" };

		private static ConditionalWeakTable<StoreClient, Visit> visits = new ConditionalWeakTable<StoreClient, Visit>();

		private static bool ticking;

		private static string lastInvalidState;
		private static string cachedRaw;
		private static State cachedState;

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
			if (PharmaGuide.ShouldStock(Tier, playerItems, EmporiumEntry.Instance.frontInvinvElement.childItems))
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
			if (id == "phagimycin_pill") return false;
			if (id == "pink_alt_injector") return true;
			var recipe = Catalog.Find(id);
			return recipe == null || Tier >= recipe.Tier;
		}

		internal static string LockedReason(string id)
		{
			if (id == "phagimycin_pill")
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

		private const string SynaprestInjector = "black_injector";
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
			return PlayerStore.Instance.TryAddDirectSellingItemToTable(item);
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
	[HarmonyPatch(typeof(MachineChemFinisher), nameof(MachineChemFinisher.ChemFinisher))]
	internal static class FinisherOutputBinding
	{
		private static void Postfix(GameItem __result)
		{
			if (Entry.Enabled) ProductionGuards.EnsureOutputCallback(__result);
		}
	}
	public sealed class RecipeSpec
	{
		public string Id;

		public string Name;

		public string Ingredient;

		public string Precursor;

		public string PrecursorName;

		public string Sprite;

		public string Input;

		public string Reagent;

		public string AdditionalReagent;
		public string FourthReagent;

		public int ReactionPercentPerSecond;

		public string ForbiddenIngredient;

		public int ReagentDivisor = 1;

		public int Tier;

		public int Volume;

		public int Value;

		public int Contraband;

		public int PrecursorPrice;

		public int RawVolume = 20000;

		public int RawPrice;

		public int PrecursorVolume = 20000;

		public int WaterVolume = 5000;

		public double MinTemperature = 40.0;

		public double MaxTemperature = 200.0;

		public int YieldPercent = 100;

		public int ReactionPerSecond = 1000;

		public bool Original;
	}
	public sealed class BalanceSettings
	{
		public int RecipeRevision = 18;

		public int[] UpgradeCosts = new int[3] { 750, 1500, 3000 };

		public int ReducingAgentVolume = 20000;

		public int ReducingAgentPrice = 10;

		public int CaffeinePrice = 60;

		public int StabilizerPrice = 80;

		public int FantaPrice = 100;

		public int FatPrice = 40;

		public int CertificateMachinePrice = 300;


		public List<RecipeSpec> Recipes = new List<RecipeSpec>
		{
			new RecipeSpec
			{
				Id = "unlicensed_phagimycin_pill",
				Name = "无证噬菌霉素片",
				Tier = 2,
				Ingredient = "pe_antibiotic",
				Volume = 1000,
				Original = true,
				Precursor = "pe_antibiotic_precursor",
				PrecursorName = "医药原料",
				PrecursorPrice = 50,
				YieldPercent = 100,
				Input = "nightmare_extract",
				Reagent = "microbe",
				MinTemperature = 40.0,
				MaxTemperature = 50.0,
				ReactionPerSecond = 100,
				ReagentDivisor = 0,
				RawVolume = 16000,
				RawPrice = 40
			},
			new RecipeSpec
			{
				Id = "phagimycin_pill",
				Name = "正规药认证",
				Tier = 3,
				Ingredient = "pe_antibiotic",
				Volume = 1000,
				Original = true,
				Precursor = "pe_antibiotic_precursor",
				PrecursorName = "医药原料",
				PrecursorPrice = 50,
				YieldPercent = 100,
				Input = "nightmare_extract",
				Reagent = "microbe",
				MinTemperature = 40.0,
				MaxTemperature = 50.0,
				ReactionPerSecond = 100,
				ReagentDivisor = 0,
				RawVolume = 16000,
				RawPrice = 40
			},
			new RecipeSpec
			{
				Id = "salve",
				Name = "南丁格尔软膏",
				Tier = 3,
				Ingredient = "pe_salve",
				Volume = 5000,
				Original = true,
				Precursor = "pe_salve_precursor",
				PrecursorName = "敷剂前体",
				PrecursorPrice = 90,
				YieldPercent = 100,
				Input = "plant_matter",
				Reagent = "pe_antibiotic",
				ReagentDivisor = SalveReaction.PlantParts,
				MinTemperature = 150,
				MaxTemperature = 160,
				ReactionPercentPerSecond = 5,
				RawVolume = 16000,
				RawPrice = 82
			},
			new RecipeSpec
			{
				Id = "black_injector",
				Name = "黑针",
				Tier = 4,
				Ingredient = SynaprestReaction.Product,
				Volume = 4000,
				Original = true,
				Precursor = "pe_synaprest_precursor",
				PrecursorName = "神经调节前体",
				PrecursorPrice = 900,
				Input = SynaprestReaction.Fanta,
				Reagent = SynaprestReaction.Immunivax,
				AdditionalReagent = SynaprestReaction.Microbe,
				FourthReagent = SynaprestReaction.Extract,
				RawVolume = 4000,
				RawPrice = 200
			},
			new RecipeSpec
			{
				Id = "pink_injector",
				Name = "奥克西莫",
				Tier = 2,
				Ingredient = "pe_oxymo",
				Volume = 4000,
				Original = true,
				Precursor = "pe_oxymo_precursor",
				PrecursorName = "奥克西莫前体",
				PrecursorPrice = 60,
				YieldPercent = 100,
				MinTemperature = 50.0,
				MaxTemperature = 60.0,
				Input = "dream_cap_extract",
				Reagent = "acid",
				ReagentDivisor = 1
			},
			new RecipeSpec
			{
				Id = "PE_immunivax",
				Name = "免疫宁注射器",
				Tier = 3,
				Ingredient = "pe_immunivax",
				Volume = 4000,
				Value = 160,
				Precursor = "pe_immunivax_precursor",
				PrecursorName = "免疫宁前体",
				PrecursorPrice = 300,
				Input = "caffeine",
				Reagent = "methylol",
				AdditionalReagent = "pe_antibiotic",
				ReagentDivisor = 2,
				MinTemperature = 140.0,
				MaxTemperature = 160.0,
				ReactionPercentPerSecond = 5,
				RawVolume = 13000,
				RawPrice = 300
			}
		};
	}
	internal static class Settings
	{
		internal static BalanceSettings Current = new BalanceSettings();

		internal static void Load()
		{
			try
			{
				string text = ModHelper.ReadModFileText(Entry.Id, "Balance.json");
				JObject jObject = (string.IsNullOrWhiteSpace(text) ? null : JObject.Parse(text));
				JsonSerializer jsonSerializer = JsonSerializer.Create(new JsonSerializerSettings
				{
					ObjectCreationHandling = ObjectCreationHandling.Replace
				});
				BalanceSettings obj = ((jObject == null) ? new BalanceSettings() : jObject.ToObject<BalanceSettings>(jsonSerializer));
				Migrate(obj, jObject);
				Validate(obj);
				Current = obj;
			}
			catch (Exception ex)
			{
				Current = new BalanceSettings();
				Entry.Warn("配置无效，使用默认值：" + ex.Message);
			}
		}

		private static void Migrate(BalanceSettings s, JObject document)
		{
			if (s?.Recipes == null || document == null)
			{
				return;
			}
			BalanceSettings balanceSettings = new BalanceSettings();
			if (!(document["Recipes"] is JArray jArray))
			{
				return;
			}
			for (int i = 0; i < s.Recipes.Count; i++)
			{
				RecipeSpec r = s.Recipes[i];
				JObject jObject = ((i < jArray.Count) ? (jArray[i] as JObject) : null);
				RecipeSpec recipeSpec = balanceSettings.Recipes.Find((RecipeSpec x) => x.Id == r?.Id);
				if (r == null || jObject == null || recipeSpec == null)
				{
					continue;
				}
				if (jObject.Property("Input") == null || (document.Value<int?>("RecipeRevision") ?? 1) < 2)
				{
					r.Input = recipeSpec.Input;
					r.Reagent = recipeSpec.Reagent;
					r.ReagentDivisor = recipeSpec.ReagentDivisor;
					r.ForbiddenIngredient = recipeSpec.ForbiddenIngredient;
					r.MinTemperature = recipeSpec.MinTemperature;
					r.MaxTemperature = recipeSpec.MaxTemperature;
					r.YieldPercent = recipeSpec.YieldPercent;
					r.ReactionPerSecond = recipeSpec.ReactionPerSecond;
				}
				if ((document.Value<int?>("RecipeRevision") ?? 1) < 3)
				{
					r.Tier = recipeSpec.Tier;
					if (r.Id == "black_injector")
					{
						r.Input = recipeSpec.Input;
						r.Reagent = recipeSpec.Reagent;
						r.ForbiddenIngredient = recipeSpec.ForbiddenIngredient;
					}
					if (r.Id == "salve")
					{
						r.YieldPercent = recipeSpec.YieldPercent;
					}
				}
				if ((r.Id == "unlicensed_phagimycin_pill" || r.Id == "phagimycin_pill") && (document.Value<int?>("RecipeRevision") ?? 1) < 12)
				{
					r.Input = recipeSpec.Input;
					r.Reagent = recipeSpec.Reagent;
					r.ReagentDivisor = 0;
					r.MinTemperature = recipeSpec.MinTemperature;
					r.MaxTemperature = recipeSpec.MaxTemperature;
					r.ReactionPerSecond = recipeSpec.ReactionPerSecond;
				}
				if (r.Id == "PE_immunivax" && (document.Value<int?>("RecipeRevision") ?? 1) < 13)
				{
					r.Input = recipeSpec.Input;
					r.Reagent = recipeSpec.Reagent;
					r.AdditionalReagent = recipeSpec.AdditionalReagent;
					r.ReagentDivisor = recipeSpec.ReagentDivisor;
					r.MinTemperature = recipeSpec.MinTemperature;
					r.MaxTemperature = recipeSpec.MaxTemperature;
					r.ReactionPercentPerSecond = recipeSpec.ReactionPercentPerSecond;
				}
				if (r.Id == "PE_immunivax" && (document.Value<int?>("RecipeRevision") ?? 1) < 14)
				{
					r.ReactionPercentPerSecond = recipeSpec.ReactionPercentPerSecond;
				}
				if (r.Id == "pink_injector" && (document.Value<int?>("RecipeRevision") ?? 1) < 16) r.Tier = 2;
				if (r.Id == Immunivax.ItemId && (document.Value<int?>("RecipeRevision") ?? 1) < 17) r.Tier = recipeSpec.Tier;
				if (r.Id == "black_injector" && (document.Value<int?>("RecipeRevision") ?? 1) < 18)
				{
					r.Input = recipeSpec.Input;
					r.Reagent = recipeSpec.Reagent;
					r.AdditionalReagent = recipeSpec.AdditionalReagent;
					r.FourthReagent = recipeSpec.FourthReagent;
					r.ReagentDivisor = recipeSpec.ReagentDivisor;
				}
				if (r.Id == "pink_injector" && (document.Value<int?>("RecipeRevision") ?? 1) < 11)
				{
					r.MinTemperature = recipeSpec.MinTemperature;
					r.MaxTemperature = recipeSpec.MaxTemperature;
					r.Volume = recipeSpec.Volume;
					r.Ingredient = recipeSpec.Ingredient;
					r.Input = recipeSpec.Input;
					r.Reagent = recipeSpec.Reagent;
					r.ReagentDivisor = recipeSpec.ReagentDivisor;
					r.ForbiddenIngredient = recipeSpec.ForbiddenIngredient;
					r.YieldPercent = recipeSpec.YieldPercent;
				}
				if ((document.Value<int?>("RecipeRevision") ?? 1) < 5)
				{
					r.Input = recipeSpec.Input;
					r.Reagent = recipeSpec.Reagent;
					r.ReagentDivisor = recipeSpec.ReagentDivisor;
					r.ForbiddenIngredient = recipeSpec.ForbiddenIngredient;
				}
				if (r.Id == "salve" && (document.Value<int?>("RecipeRevision") ?? 1) < 15)
				{
					r.Input = recipeSpec.Input;
					r.Reagent = recipeSpec.Reagent;
					r.ReagentDivisor = recipeSpec.ReagentDivisor;
					r.MinTemperature = recipeSpec.MinTemperature;
					r.MaxTemperature = recipeSpec.MaxTemperature;
					r.ReactionPercentPerSecond = recipeSpec.ReactionPercentPerSecond;
				}
				if (jObject.Property("RawVolume") == null)
				{
					r.RawVolume = recipeSpec.RawVolume;
				}
				if (jObject.Property("RawPrice") == null)
				{
					r.RawPrice = recipeSpec.RawPrice;
				}
				if ((document.Value<int?>("RecipeRevision") ?? 1) < 6 && r.Id == "phagimycin_pill")
				{
					r.Volume = recipeSpec.Volume;
				}
				if (jObject.Property("Precursor") == null)
				{
					r.Precursor = recipeSpec.Precursor;
				}
				if (jObject.Property("PrecursorName") == null)
				{
					r.PrecursorName = recipeSpec.PrecursorName;
				}
				if (jObject.Property("PrecursorPrice") == null)
				{
					r.PrecursorPrice = recipeSpec.PrecursorPrice;
				}
			}
			if ((document.Value<int?>("RecipeRevision") ?? 1) < 6)
			{
				RecipeSpec recipeSpec2 = s.Recipes.Find((RecipeSpec recipeSpec4) => recipeSpec4.Id == "unlicensed_phagimycin_pill");
				RecipeSpec recipeSpec3 = s.Recipes.Find((RecipeSpec recipeSpec4) => recipeSpec4.Id == "phagimycin_pill");
				if (recipeSpec2 != null && recipeSpec3 != null)
				{
					recipeSpec3.Volume = recipeSpec2.Volume;
				}
			}
			s.Recipes.RemoveAll(recipe => recipe?.Id == "PE_crimson" || recipe?.Id == "PE_balance" || recipe?.Id == "PE_mist");
			if ((document.Value<int?>("RecipeRevision") ?? 1) < 9 && s.Recipes.Count == balanceSettings.Recipes.Count - 1 && !s.Recipes.Exists((RecipeSpec recipe) => recipe?.Id == "PE_immunivax"))
			{
				s.Recipes.Add(balanceSettings.Recipes.Find((RecipeSpec recipe) => recipe.Id == "PE_immunivax"));
			}
			s.RecipeRevision = balanceSettings.RecipeRevision;
		}

		private static void Validate(BalanceSettings s)
		{
			if (s == null || s.UpgradeCosts == null || s.UpgradeCosts.Length != 3 || s.ReducingAgentPrice < 1 || s.ReducingAgentVolume < 100 || s.ReducingAgentVolume > 250000 || s.CaffeinePrice < 1 || s.StabilizerPrice < 1 || s.FantaPrice < 1 || s.FatPrice < 1 || s.CertificateMachinePrice < 1)
			{
				throw new ArgumentException("费用或试剂容量不正确");
			}
			int[] upgradeCosts = s.UpgradeCosts;
			for (int i = 0; i < upgradeCosts.Length; i++)
			{
				if (upgradeCosts[i] < 1)
				{
					throw new ArgumentException("等级费用必须为正数");
				}
			}
			BalanceSettings balanceSettings = new BalanceSettings();
			if (s.Recipes == null || s.Recipes.Count != balanceSettings.Recipes.Count)
			{
				throw new ArgumentException("配方数量不正确");
			}
			for (int j = 0; j < balanceSettings.Recipes.Count; j++)
			{
				RecipeSpec recipeSpec = s.Recipes[j];
				RecipeSpec recipeSpec2 = balanceSettings.Recipes[j];
				if (recipeSpec?.Id == "PE_immunivax" && (recipeSpec.AdditionalReagent != recipeSpec2.AdditionalReagent || recipeSpec.ReactionPercentPerSecond < 1 || recipeSpec.ReactionPercentPerSecond > 100))
				{
					throw new ArgumentException("免疫宁的反应成分或速率不正确");
				}
				if (recipeSpec?.Id == "black_injector" && (recipeSpec.AdditionalReagent != recipeSpec2.AdditionalReagent || recipeSpec.FourthReagent != recipeSpec2.FourthReagent))
					throw new ArgumentException("塞纳普斯配方需要微生物和梦魇菇萃取物");
				if (recipeSpec?.Id == "salve" && (recipeSpec.ReactionPercentPerSecond < 1 || recipeSpec.ReactionPercentPerSecond > 100))
				{
					throw new ArgumentException("软膏反应速率应为每秒1%至100%");
				}
				if (recipeSpec?.Id == "pink_injector" && (recipeSpec.Volume != recipeSpec2.Volume || recipeSpec.MinTemperature != 50.0 || recipeSpec.MaxTemperature != 60.0))
				{
					throw new ArgumentException("奥克西莫的剂量或温区不正确");
				}
				if (recipeSpec == null || recipeSpec.Id != recipeSpec2.Id || recipeSpec.Ingredient != recipeSpec2.Ingredient || recipeSpec.Precursor != recipeSpec2.Precursor || recipeSpec.Tier != recipeSpec2.Tier || recipeSpec.Original != recipeSpec2.Original || recipeSpec.Sprite != recipeSpec2.Sprite || recipeSpec.Input != recipeSpec2.Input || recipeSpec.Reagent != recipeSpec2.Reagent || recipeSpec.ReagentDivisor != recipeSpec2.ReagentDivisor || recipeSpec.ForbiddenIngredient != recipeSpec2.ForbiddenIngredient || string.IsNullOrWhiteSpace(recipeSpec.Name) || string.IsNullOrWhiteSpace(recipeSpec.PrecursorName) || recipeSpec.Volume < 100 || recipeSpec.Volume > 50000 || recipeSpec.PrecursorVolume < 100 || recipeSpec.PrecursorVolume > 200000 || recipeSpec.RawVolume < 100 || recipeSpec.RawVolume > 250000 || (recipeSpec.Id != "pink_injector" && recipeSpec.RawPrice < 1) || recipeSpec.RawPrice < 0 || recipeSpec.WaterVolume < 0 || recipeSpec.WaterVolume + recipeSpec.PrecursorVolume > 250000 || recipeSpec.PrecursorPrice < 1 || recipeSpec.YieldPercent < 1 || recipeSpec.YieldPercent > 100 || recipeSpec.ReactionPerSecond < 1 || recipeSpec.ReactionPerSecond > 20000 || double.IsNaN(recipeSpec.MinTemperature) || double.IsNaN(recipeSpec.MaxTemperature) || recipeSpec.MinTemperature < 26.0 || recipeSpec.MaxTemperature > 200.0 || recipeSpec.MinTemperature > recipeSpec.MaxTemperature || recipeSpec.Contraband < 0 || recipeSpec.Contraband > 3 || (!recipeSpec.Original && recipeSpec.Value < 1))
				{
					throw new ArgumentException("配方字段不正确：" + recipeSpec2.Id);
				}
			}
			RecipeSpec recipeSpec3 = s.Recipes[0];
			RecipeSpec recipeSpec4 = s.Recipes[1];
			if (recipeSpec3.Volume != recipeSpec4.Volume || recipeSpec3.PrecursorPrice != recipeSpec4.PrecursorPrice || recipeSpec3.PrecursorVolume != recipeSpec4.PrecursorVolume || recipeSpec3.WaterVolume != recipeSpec4.WaterVolume || recipeSpec3.MinTemperature != recipeSpec4.MinTemperature || recipeSpec3.MaxTemperature != recipeSpec4.MaxTemperature || recipeSpec3.YieldPercent != recipeSpec4.YieldPercent || recipeSpec3.RawVolume != recipeSpec4.RawVolume || recipeSpec3.RawPrice != recipeSpec4.RawPrice || recipeSpec3.ReactionPerSecond != recipeSpec4.ReactionPerSecond)
			{
				throw new ArgumentException("两种抗菌药必须共用相同原液补给");
			}
		}
	}
	[HarmonyPatch(typeof(ConsumableHelper), "InitSynaprest")]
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

		private const string ItemId = "black_injector";

		private const double MinimumPurity = 30.0;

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
			return item?.identifier == "black_injector";
		}

		private static void Bind(GameItem item) => bindings.GetOrCreateValue(item).Attach(item);

		internal static void RestoreOwnedDoses(IEnumerable<GameItem> inventory, RecipeSpec recipe)
		{
			foreach (var dose in inventory)
			{
				if (!IsBlackInjector(dose) || !GeneralHelper.IsItemOwned(dose)) continue;
				if (recipe != null) Catalog.InitializeComposition(dose, recipe);
				Bind(dose);
			}
		}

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
				return L.T("synaprest_err_low_purity", "纯度不足30%。");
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
			builder.AddLine(L.T("synaprest_tip_effect", "纯度至少30%时，可随机解除一项现有成瘾；每次消耗1份。"));
			if (HasRecipeComposition(item))
			{
				double purity = ChemicalProductHelper.GetPurity(item);
				if (!double.IsNaN(purity) && !double.IsInfinity(purity))
				{
					builder.AddLine(L.T("synaprest_tip_purity", "当前纯度：{0}%", purity.ToString("0.##", CultureInfo.InvariantCulture)));
				}
			}
			string text = DisabledReason(item);
			if (text != null)
			{
				builder.AddLine(L.T("synaprest_tip_blocked", "无法使用：{0}", text));
			}
		}
	}
	[HarmonyPatch(typeof(MedsItemDirectory), "Injector")]
	internal static class Oxymo
	{
		private static void Postfix(GameItem __result, string ability)
		{
			if (Entry.Enabled && !MedicineBuyer.CreatingReference && ability == "pink_injector" && __result != null)
			{
				if (SaveManager.IsDecoding)
				{
					ChemicalHelper.InitChemItem(__result, isBlendable: true, isSoluble: true);
				}
				else
				{
					Catalog.InitializeComposition(__result, Catalog.Find("pink_injector"));
				}
				__result.onLoaded = (Action<GameItem>)Delegate.Combine(__result.onLoaded, new Action<GameItem>(RestoreGrade));

			}
		}

		private static void InitializeNativeDose(TagSystem tags, int volume)
		{
			Dictionary<string, TagState> dict = tags.dict;
			string text = tags.GetTag("ACTIVATE_INGREDIENT_TAG").GetString();
			if ((string.IsNullOrEmpty(text) || text == "dream_cap_extract") && dict.TryGetValue("CURRENT_PART_DREAM_CAP_EXTRACT", out var value) && value.GetInt() > 0)
			{
				TagState tag = tags.GetTag("CURRENT_PART_PE_OXYMO");
				long num = (long)tag.GetInt() + (long)value.GetInt();
				if (num <= int.MaxValue)
				{
					tag.Enable().SetInt((int)num);
					dict.Remove("CURRENT_PART_DREAM_CAP_EXTRACT");
				}
			}
			if (!dict.Any((KeyValuePair<string, TagState> p) => p.Key.StartsWith("CURRENT_PART_", StringComparison.Ordinal) && p.Value.GetInt() > 0) && !tags.IsTag("CHEMICAL_PRODUCT_TAG"))
			{
				int num2 = (int)((long)volume * 70L / 100);
				tags.GetTag("CURRENT_PART_PE_OXYMO").Enable().SetInt(num2);
				tags.GetTag("CURRENT_PART_STARCH").Enable().SetInt(volume - num2);
			}
			tags.EnableTag("CHEM_ITEM_TAG").EnableTag("BLENDABLE_TAG").EnableTag("SOLUBLE_TAG")
				.EnableTag("CHEMICAL_PRODUCT_TAG");
			tags.GetTag("ACTIVATE_INGREDIENT_TAG").Enable().SetString("pe_oxymo");
			if (dict.TryGetValue("CHEMICAL_INTENT_TAG", out var value2) && value2.GetInt() == 3)
			{
				dict.Remove("CHEMICAL_INTENT_TAG");
			}
		}

		internal static void RestoreGrade(GameItem item)
		{
			if (!Entry.Enabled || item?.identifier != "pink_injector")
			{
				return;
			}
			// A vanilla injector first loaded with the mod needs its chemical composition.
			if (!item.state.IsTag("CHEMICAL_PRODUCT_TAG") || item.state.GetTag("ACTIVATE_INGREDIENT_TAG").GetString() != "pe_oxymo")
			{
				InitializeNativeDose(item.state, Catalog.Find("pink_injector").Volume);
				item.ValidateShapeState();
			}
			int totalVolume = ChemicalHelper.GetTotalVolume(item);
			if (totalVolume > 0)
			{
				double num = (double)item.GetTagReadonly(Liquid.GetCurrentPartFromId("pe_oxymo")).GetInt() / (double)totalVolume * 100.0;
				if (!item.IsTag("CHEMICAL_PRODUCT_PURITY_TAG") || Math.Abs(ChemicalProductHelper.GetPurity(item) - num) > 1E-06 || ChemicalProductHelper.GetChemicalFeature(item) == null)
				{
					ChemicalProductHelper.GradeProduct(item);
				}
			}
		}
	}
	[HarmonyPatch(typeof(ChemicalHelper), "HandleDreamCapExtractDegradation")]
	internal static class OxymoReaction
	{
		internal const string Product = "pe_oxymo";

		internal const string Extract = "dream_cap_extract";

		internal const string Acid = "acid";

		internal const int MinTemperature = 50;

		internal const int MaxTemperature = 60;

		private static void Postfix(GameItem container, ref int __result)
		{
			if (!Entry.Enabled || container == null || !container.IsTag("LIQUID_CONTAINER_TAG"))
			{
				return;
			}
			double num = container.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble();
			if (!(num >= 50.0) || !(num <= 60.0))
			{
				return;
			}
			string currentPartFromId = Liquid.GetCurrentPartFromId("dream_cap_extract");
			string currentPartFromId2 = Liquid.GetCurrentPartFromId("acid");
			string currentPartFromId3 = Liquid.GetCurrentPartFromId("pe_oxymo");
			int extract = container.GetTagReadonly(currentPartFromId).GetInt();
			int acid = container.GetTagReadonly(currentPartFromId2).GetInt();
			int pairs = ReactedPerSecond(Math.Min(extract, acid), num);
			if (pairs <= 0)
			{
				return;
			}
			long updated = container.GetTagReadonly(currentPartFromId3).GetInt() + 2L * (long)pairs;
			if (updated <= int.MaxValue)
			{
				container.ModifyTag(currentPartFromId, delegate(TagState t)
				{
					t.Enable().SetInt(extract - pairs);
				}, skipValidate: true);
				container.ModifyTag(currentPartFromId2, delegate(TagState t)
				{
					t.Enable().SetInt(acid - pairs);
				}, skipValidate: true);
				container.ModifyTag(currentPartFromId3, delegate(TagState t)
				{
					t.Enable().SetInt((int)updated);
				});
				__result = 1;
			}
		}

		private static int ReactedPerSecond(int available, double temperature)
		{
			return Math.Min(available, Math.Max(100, (int)Math.Round((double)available * ((!(temperature >= 55.0)) ? 0.05 : 0.1))));
		}
	}
	[HarmonyPatch(typeof(ChemicalHelper), "HandleNightmareCapExtractDegradation")]
	internal static class PhagimycinReaction
	{
		internal const string RecipeId = "unlicensed_phagimycin_pill";

		private const int StartUL = 2000;

		private const string PendingTag = "PE_PHAGIMYCIN_REMAINING_UL_V1";

		private const string Extract = "CURRENT_PART_NIGHTMARE_EXTRACT";

		private const string Microbe = "CURRENT_PART_MICROBE";

		private const string Product = "CURRENT_PART_PE_ANTIBIOTIC";

		private static int Amount(GameItem container, string key)
		{
			if (!container.state.dict.TryGetValue(key, out var value))
			{
				return 0;
			}
			return value.GetInt();
		}

		private static void SetPending(GameItem container, int amount)
		{
			if (amount > 0)
			{
				container.ModifyTag("PE_PHAGIMYCIN_REMAINING_UL_V1", delegate(TagState t)
				{
					t.Enable().SetInt(amount);
				}, skipValidate: true);
			}
			else
			{
				container.state.dict.Remove("PE_PHAGIMYCIN_REMAINING_UL_V1");
				container.modifiedState?.dict.Remove("PE_PHAGIMYCIN_REMAINING_UL_V1");
			}
		}

		internal static void ClampPending(GameItem container)
		{
			if (Entry.Enabled && container?.state != null && container.state.dict.TryGetValue("PE_PHAGIMYCIN_REMAINING_UL_V1", out var value))
			{
				int num = ((Amount(container, "CURRENT_PART_MICROBE") > 0) ? Math.Min(value.GetInt(), Amount(container, "CURRENT_PART_NIGHTMARE_EXTRACT")) : 0);
				if (num != value.GetInt() || num <= 0)
				{
					SetPending(container, num);
				}
			}
		}

		private static void Postfix(GameItem container, ref int __result)
		{
			if (!Entry.Enabled || container == null || !container.IsTag("LIQUID_CONTAINER_TAG"))
			{
				return;
			}
			int num = Amount(container, "CURRENT_PART_MICROBE");
			int extract = Amount(container, "CURRENT_PART_NIGHTMARE_EXTRACT");
			int num2 = ((num >= 2000 && extract >= 2000) ? extract : Math.Min(extract, Amount(container, "PE_PHAGIMYCIN_REMAINING_UL_V1")));
			if (num2 <= 0 || num <= 0)
			{
				ClampPending(container);
				return;
			}
			RecipeSpec recipeSpec = Settings.Current.Recipes[0];
			double num3 = container.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble();
			if (!(num3 >= recipeSpec.MinTemperature) || !(num3 <= recipeSpec.MaxTemperature))
			{
				return;
			}
			long val = Math.Max(1L, (long)num * (long)recipeSpec.ReactionPerSecond / 1000);
			int product = Amount(container, "CURRENT_PART_PE_ANTIBIOTIC");
			int converted = (int)Math.Min(Math.Min(val, num2), 2147483647L - (long)product);
			if (converted > 0)
			{
				SetPending(container, num2 - converted);
				container.ModifyTag("CURRENT_PART_NIGHTMARE_EXTRACT", delegate(TagState t)
				{
					t.Enable().SetInt(extract - converted);
				}, skipValidate: true);
				container.ModifyTag("CURRENT_PART_PE_ANTIBIOTIC", delegate(TagState t)
				{
					t.Enable().SetInt(product + converted);
				});
				__result = Math.Max(1, __result);
			}
		}
	}
	[HarmonyPatch]
	internal static class PhagimycinLiquidChanged
	{
		private static IEnumerable<MethodBase> TargetMethods()
		{
			yield return AccessTools.Method(typeof(WaterFeatureHelper), "OnLiquidContainerPourOutOf");
			yield return AccessTools.Method(typeof(WaterFeatureHelper), "OnLiquidChanged");
		}

		private static void Postfix(GameItem __0)
		{
			PhagimycinReaction.ClampPending(__0);
			if (Entry.Enabled)
			{
				ImmunivaxReaction.LiquidChanged(__0);
				SalveReaction.LiquidChanged(__0);
			}
		}
	}
	[HarmonyPatch(typeof(ChemicalHelper), "HandleMethylolHeatReaction")]
	internal static class ImmunivaxReaction
	{
		private const string ProgressTag = "PE_IMMUNIVAX_BATCH_V1";

		internal static void LiquidChanged(GameItem bottle)
		{
			if (bottle?.state == null || !bottle.state.dict.ContainsKey(ProgressTag)) return;
			int available = Math.Min(ProportionalBatch.Amount(bottle, "CURRENT_PART_CAFFEINE") / 2,
				Math.Min(ProportionalBatch.Amount(bottle, "CURRENT_PART_METHYLOL"), ProportionalBatch.Amount(bottle, "CURRENT_PART_PE_ANTIBIOTIC")));
			ProportionalBatch.CheckRemaining(bottle, ProgressTag, available);
		}

		private static void Postfix(GameItem container, ref int __result)
		{
			if (!Entry.Enabled || container == null || !container.IsTag("LIQUID_CONTAINER_TAG"))
			{
				return;
			}
			int methylol = ProportionalBatch.Amount(container, "CURRENT_PART_METHYLOL");
			if (methylol <= 0)
			{
				LiquidChanged(container);
				return;
			}
			RecipeSpec recipeSpec = Catalog.Find("PE_immunivax");
			double num = container.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble();
			if (!(num >= recipeSpec.MinTemperature) || !(num <= recipeSpec.MaxTemperature))
			{
				return;
			}
			string currentPartFromId = Liquid.GetCurrentPartFromId(recipeSpec.Input);
			string currentPartFromId2 = Liquid.GetCurrentPartFromId(recipeSpec.AdditionalReagent);
			int caffeine = ProportionalBatch.Amount(container, currentPartFromId);
			int antibiotic = ProportionalBatch.Amount(container, currentPartFromId2);
			int ratio = recipeSpec.ReagentDivisor;
			int num2 = Math.Min(caffeine / ratio, Math.Min(methylol, antibiotic));
			if (num2 <= 0)
			{
				LiquidChanged(container);
				return;
			}
			string currentPartFromId3 = Liquid.GetCurrentPartFromId(recipeSpec.Ingredient);
			int product = ProportionalBatch.Amount(container, currentPartFromId3);
			int yieldPerUnit = ratio + 2;
			int reacted = ProportionalBatch.Step(container, ProgressTag, num2, recipeSpec.ReactionPercentPerSecond, (int)((2147483647L - (long)product) / yieldPerUnit));
			if (reacted > 0)
			{
				container.ModifyTag(currentPartFromId, delegate(TagState t)
				{
					t.Enable().SetInt(caffeine - ratio * reacted);
				}, skipValidate: true);
				container.ModifyTag("CURRENT_PART_METHYLOL", delegate(TagState t)
				{
					t.Enable().SetInt(methylol - reacted);
				}, skipValidate: true);
				container.ModifyTag(currentPartFromId2, delegate(TagState t)
				{
					t.Enable().SetInt(antibiotic - reacted);
				}, skipValidate: true);
				container.ModifyTag(currentPartFromId3, delegate(TagState t)
				{
					t.Enable().SetInt(product + yieldPerUnit * reacted);
				});
				__result = Math.Max(1, __result);
			}
		}
	}
	[HarmonyPatch(typeof(StoreClient), "IsClientRefusingItem", new Type[]
	{
		typeof(GameItem),
		typeof(bool)
	})]
	internal static class MedicineRefusal
	{
		private static bool Prefix(StoreClient __instance, GameItem gameItem, bool ignoreContents, ref bool __result)
		{
			string id = MedicineBuyer.ReferenceId(gameItem);
			if (id == null) return true;
			var sample = MedicineBuyer.Reference(id);
			if (sample != null && __instance.IsClientBuyingThisItem(sample, ignoreContents))
				return true; // Run the normal refusal checks on the actual dose.
			__result = true;
			return false;
		}

		private static void Postfix(StoreClient __instance, GameItem gameItem, Func<GameItem, bool> ___willAcceptItemPreference, ref bool __result)
		{
			if (__result || !Entry.Enabled || MedicineBuyer.ReferenceId(gameItem) == null) return;
			if (BrandCertification.UpperRefuses(__instance, gameItem))
				__result = true;
			else if (__instance.clientBuyingTagList.Contains("ALL_TYPE_EXCEPT_CONTRABAND") &&
				!__instance.clientBuyingTagList.Contains("ALL_TYPE") && !__instance.clientBuyingIdList.Contains(gameItem.identifier) &&
				BrandCertification.IsContrabandForBuyer(gameItem, __instance))
				__result = true;
			// These vanilla buyers store their individual grade cutoff inside their substance preference.
			else if (___willAcceptItemPreference?.Method.DeclaringType?.DeclaringType == typeof(StoreClientListTierSubstance) &&
				ChemicalProductHelper.HasChemicalPurity(gameItem))
				__result = !___willAcceptItemPreference(gameItem);
		}
	}
	[HarmonyPatch(typeof(StoreClient), "IsClientBuyingThisItem", new Type[]
	{
		typeof(GameItem),
		typeof(bool)
	})]
	internal static class MedicineBuyer
	{
		private static readonly Dictionary<string, GameItem> references = new Dictionary<string, GameItem>();
		[ThreadStatic] internal static bool CreatingReference;

		internal static bool IsReference(GameItem item) => item?.identifier != null &&
			references.TryGetValue(item.identifier, out var sample) && ReferenceEquals(item, sample);

		internal static string ReferenceId(GameItem item)
		{
			if (!Entry.Enabled || item == null) return null;
			switch (item.identifier)
			{
				case Immunivax.ItemId:
				case Immunivax.NativeItemId:
				case "pink_injector":
				case "black_injector":
				case "salve":
				case PharmaCertificate.PillId:
				case "phagimycin_pill":
					if (!GeneralHelper.IsItemOwned(item) || IsReference(item)) return null;
					return item.identifier == Immunivax.ItemId ? Immunivax.NativeItemId : item.identifier;
				default: return null;
			}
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

	[HarmonyPatch(typeof(StoreClient), nameof(StoreClient.willAcceptItem), MethodType.Getter)]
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
