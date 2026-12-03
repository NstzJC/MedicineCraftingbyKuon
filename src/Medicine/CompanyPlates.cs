using System;
using UnityEngine.UI;

namespace MedicineCraftingbyKuon
{
    internal static class CompanyPlates
    {
        internal const int PlateCells = 3;
        private const int PlatePixels = PlateCells * 16;
        private static string PlateDescription => L.T("plate_desc", "<size=100%>装入药品认证机，为整批药品加盖厂标。</size>\n<size=100%>母版可重复使用。</size>");

        internal static string Company(GameItem plate)
        {
            if (plate == null || plate.unitCount <= 0) return null;
            string builtInIssuer = MedicineCatalog.TryGetIssuerByPlate(plate.identifier, out var known) ? known.Id : null;
            if (builtInIssuer == null && !plate.IsTag(SaveKeys.Plate)) return null;
            string issuer = plate.IsTag("manufacturer") ? plate.GetTagReadonly("manufacturer").GetString() : null;
            return string.IsNullOrWhiteSpace(issuer) ? builtInIssuer : issuer;
        }

        internal static string CompanyName(string issuer, GameItem plate = null)
        {
            if (issuer == null) return L.T("none", "无");
            string supplied = plate?.IsTag(SaveKeys.CompanyName) == true ? plate.GetTagReadonly(SaveKeys.CompanyName).GetString() : null;
            if (!string.IsNullOrWhiteSpace(supplied)) return supplied;
            string fallback = issuer switch
            {
                MedicineCatalog.Carmicheal => L.T("company_carmicheal", "卡迈克尔制药"),
                MedicineCatalog.Ashvins => L.T("company_ashvins", "阿什文医疗"),
                MedicineCatalog.Pastel => L.T("company_pastel", "帕斯泰尔公司"),
                _ => issuer
            };
            return LocHelper.GetLocalizedOrDefault("ClientName", "corpo_name_" + issuer, fallback);
        }

        internal static string Name(string company) => company switch
        {
            MedicineCatalog.Carmicheal => L.T("plate_carmicheal_name", "卡迈克尔制药认证母版"),
            MedicineCatalog.Ashvins => L.T("plate_ashvins_name", "阿什文医疗母版"),
            MedicineCatalog.Pastel => L.T("plate_pastel_name", "帕斯泰尔公司认证母版"),
            _ => CompanyName(company)
        };

        private static string SpriteKey(string company) =>
            MedicineCatalog.TryGetIssuer(company, out var issuer) ? issuer.Sprite : null;

        internal static GameItem Create(string company)
        {
            if (!MedicineCatalog.TryGetIssuer(company, out var issuer))
                throw new ArgumentOutOfRangeException(nameof(company), company, null);
            var item = ItemDirectory.CreateEmptyItem(issuer.Plate);
            // The host's Tiled image samples only one corner of a high-density plate on click.
            // Configure both views at construction, including when the host recreates a saved plate.
            var view = item as GameItemElement;
            if (view?.background?.image is Image face) face.type = Image.Type.Simple;
            if (view?.fakeBackground?.image is Image preview) preview.type = Image.Type.Simple;
            item.SetGameItemType(TypeHelper.TOOL);
            CertificationSupplies.SetContraband(item, 3);
            if (!SaveManager.IsDecoding) Appearance(item, company);
            item.unitValue = Settings.Current.Prices.PlatePrices[company];
            item.EnableTag("NOT_FOR_RESALE");
            item.EnableTag("IMPORTANT_TAG");
            item.mayStackItemFunc = (_, __) => false;
            item.ModifyTag(SaveKeys.Plate, t => t.Enable().SetBool(true));
            item.EnableManufacturer(company);
            item.SetShape(new GridShapeBuilder().SetDataFill(PlateCells, PlateCells));
            ModHelper.SetSource(item, Entry.Id, Entry.DisplayName);
            return item;
        }

        internal static void Appearance(GameItem item, string company)
        {
            item.name = Name(company);
            item.shortDescription = PlateDescription;
            item.useSpriteFromMod = true;
            item.SetSprite(Entry.Id, SpriteKey(company));
        }

        // Unity UI uses rect.width / pixelsPerUnit for both the item and the drag image.
        // Keep the approved artwork legible at enlarged UI scales with the original inventory footprint.
        internal static void SizeSprites(LoadedMod mod)
        {
            if (mod == null) return;
            foreach (var issuer in MedicineCatalog.Issuers) SizeSprite(mod, issuer.Sprite);
        }

        private static void SizeSprite(LoadedMod mod, string key)
        {
            if (!mod.Sprites.TryGetValue(key, out var original) || original == null) return;
            var rect = original.rect;
            float density = 100f * rect.width / PlatePixels;
            if (original.pixelsPerUnit == density) return;
            var icon = UnityEngine.Sprite.Create(original.texture, rect, new UnityEngine.Vector2(.5f, .5f),
                density, 0, UnityEngine.SpriteMeshType.FullRect);
            icon.name = key;
            mod.Sprites[key] = icon;
            UnityEngine.Object.Destroy(original);
        }
    }
}
