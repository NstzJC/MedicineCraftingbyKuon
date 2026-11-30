using System.Linq;
using UnityEngine;

namespace MedicineCraftingbyKuon
{
    internal static class ItemPresentation
    {
        internal static Sprite Art(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }
            LoadedMod loadedMod = ModLoader.Mods.FirstOrDefault((LoadedMod m) => m.Manifest?.ID == Entry.Id);
            if (loadedMod == null || !loadedMod.Sprites.TryGetValue(key, out var value))
            {
                return null;
            }
            return value;
        }

        internal static void Tooltip(RichTextBuilder builder, GameItem item)
        {
            if (!Entry.Enabled)
            {
                return;
            }
            SynaprestPurity.Tooltip(builder, item);
            if (item?.identifier == CertificationSupplies.ChipId) CertificationSupplies.AddChipTooltip(builder, item);
            if (item?.identifier == CertificateMachine.ItemId) CertificateMachine.AddTrayTooltip(builder, item);
        }
    }
}
