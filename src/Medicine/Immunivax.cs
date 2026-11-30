using System;

namespace MedicineCraftingbyKuon
{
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
            var recipe = RecipeSpec.Find(ItemId);
            ChemistryRegistry.PrepareDoseIngredient(recipe);
            if (!item.IsTag("CHEM_ITEM_TAG")) item.EnableTag("CHEM_ITEM_TAG");
            if (ChemicalHelper.GetTotalVolume(item) <= 0)
                DoseComposition.FillMissingDose(item, recipe);
            DoseComposition.RestoreProductGrade(item, Ingredient);
        }

        internal static GameItem Create(RecipeSpec recipe)
        {
            GameItem gameItem = ItemDirectory.CreateEmptyItem(MedicineCatalog.Immunivax).SetSpriteAndShape("Items/items_medical", "injector_purple_large");
            if (!SaveManager.IsDecoding) Appearance(gameItem);
            gameItem.unitValue = recipe.Value;
            gameItem.SetGameItemType("MEDICAL");
            AudioHelper.InitInjectorAudio(gameItem);
            InsInjectorHelper.Init(gameItem);
            gameItem.ModifyTag("INJECTOR_BODY", tag => tag.Enable().SetInt(0));
            gameItem.ModifyTag("INJECTOR_INDICATOR", tag => tag.Enable().SetInt(0));
            gameItem.ModifyTag("INJECTOR_COLOR", tag => tag.Enable().SetInt(-1));
            gameItem.ModifyTag("INJECTOR_COMPANY", tag => tag.Enable().SetString(L.T("immunivax_self_batch", "自制批次")));
            gameItem.ModifyTag("INJECTOR_MODEL", tag => tag.Enable().SetString("Immunivax"));
            DoseComposition.InitializeComposition(gameItem, recipe);
            gameItem.canActivateSlotItemFunc = (GameItem dose, GameInventory _, SlotMarker __) => CanUse(dose);
            gameItem.mayActivateSlotItemFunc = (GameItem dose, GameInventory _, SlotMarker __) => CanUse(dose);
            gameItem.onActivateSlotItemFunc = (dose, _, __) => Activate(dose);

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
            if (!CanUse(item)) return;
            var health = PlayerStore.Instance.healthData;
            string feedback = health.daysSinceSentinelInjection switch
            {
                >= 10 => "health_immunivax_feel_much_better",
                >= 7 => "health_immunivax_feel_better",
                >= 2 => "health_immunivax_feel_slightly",
                _ => "health_immunivax_feel_none"
            };
            health.daysSinceSentinelInjection = 0;
            DoseComposition.ConsumeOne(item);
            StoreUIManager.Instance?.Notify(LocHelper.GetLocalizedMechanic("health_immunivax_smooth") + LocHelper.GetLocalizedMechanic(feedback));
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
}
