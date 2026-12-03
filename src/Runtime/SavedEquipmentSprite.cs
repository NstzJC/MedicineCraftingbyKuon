using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    internal static partial class SavedEquipmentSprite
    {
        // Rev13 restores these strings before attaching children and drawing their inventory slots.
        // Keep SetSprite itself (including other mods' hooks) and intervene only at this save read.
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setSprite = AccessTools.Method(typeof(GameItem), nameof(GameItem.SetSprite), new[] { typeof(string), typeof(string) });
            var atlas = AccessTools.Field(typeof(SaveItemNode), nameof(SaveItemNode.spriteAtlasPath));
            var sprite = AccessTools.Field(typeof(SaveItemNode), nameof(SaveItemNode.spritePath));
            var writes = code.Where((op, i) => op.Calls(setSprite) && i >= 3 &&
                code[i - 3].LoadsField(atlas) && code[i - 1].LoadsField(sprite)).ToArray();
            if (writes.Length != 1)
                throw new InvalidOperationException($"Expected one saved sprite assignment in DecodeNodesInternal, found {writes.Length}");
            writes[0].opcode = OpCodes.Call;
            writes[0].operand = AccessTools.Method(typeof(SavedEquipmentSprite), nameof(Restore));
            return code;
        }

        internal static bool IsModAtlas(string atlas) => atlas == Entry.Id || !string.IsNullOrEmpty(atlas) &&
            ModLoader.Mods?.Exists(mod => mod?.Manifest?.ID == atlas) == true;

        static partial void ReadPublishedSprite(GameItem item, string atlas, ref string id, ref string sprite);

        private static GameItem Restore(GameItem item, string atlas, string sprite)
        {
            if (Entry.Enabled)
            {
                string id = item.identifier;
                ReadPublishedSprite(item, atlas, ref id, ref sprite);
                if (id is MedicineCatalog.Certifier or MedicineCatalog.Centrifuge or MedicineCatalog.Chip ||
                    MedicineCatalog.TryGetIssuerByPlate(id, out _))
                    item.useSpriteFromMod = IsModAtlas(atlas);
            }
            return item.SetSprite(atlas, sprite);
        }
    }
}
