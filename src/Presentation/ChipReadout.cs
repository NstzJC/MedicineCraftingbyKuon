using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace MedicineCraftingbyKuon
{
    internal static class ChipReadout
    {
        // Inventory sprites use a top-left origin with 16 pixels per cell.
        internal const int PanelX = 5, PanelY = 3, Width = 18, Height = 9;
        private const int GlyphWidth = 3, GlyphHeight = 5;
        private const string Symbols = "0123456789+";
        // Each character encodes the three pixels of one horizontal row (leftmost = 4).
        private static readonly string[] Rows = {
            "75557", "26227", "71747", "71717", "55711", "74717",
            "74757", "71122", "75757", "75717", "02720"
        };
        private static readonly Dictionary<int, List<ItemSpriteModifier>> layers = new Dictionary<int, List<ItemSpriteModifier>>();
        private static readonly Sprite[] glyphs = new Sprite[Symbols.Length];
        private static Sprite panel;
        private static Texture2D atlas;

        internal static string Reading(long count) => count > 999 ? "999+" : Math.Max(0L, count).ToString("00", CultureInfo.InvariantCulture);

        internal static List<ItemSpriteModifier> Layers(GameItem chip)
        {
            if (!Entry.Enabled) return null;
            int code = (int)Math.Min(1000L, Math.Max(0L, CertificationSupplies.Count(chip)));
            if (layers.TryGetValue(code, out var result)) return result;
            if (atlas == null) CreateAtlas();
            string reading = Reading(code);
            result = new List<ItemSpriteModifier>(1 + reading.Length) {
                new ItemSpriteModifier(panel, new Vector2(PanelX, -PanelY))
            };
            var ink = code == 0 ? new Color32(165, 201, 174, 255) : new Color32(255, 255, 255, 255);
            int x = PanelX + DigitStart(reading.Length);
            foreach (char symbol in reading)
            {
                result.Add(new ItemSpriteModifier(glyphs[Symbols.IndexOf(symbol)], new Vector2(x, -PanelY - 2), priority: 1, color: ink));
                x += GlyphWidth + 1;
            }
            return layers[code] = result;
        }

        internal static int DigitStart(int length) => (Width - (length * (GlyphWidth + 1) - 1)) / 2;

        // A single point-filtered texture supplies the faceplate and every glyph, including the drag image.
        private const int AtlasWidth = 33;
        internal static Color32[] AtlasPixels()
        {
            var pixels = new Color32[AtlasWidth * (Height + GlyphHeight)];
            var shadow = new Color32(26, 39, 39, 255);
            var rim = new Color32(85, 118, 99, 255);
            var glass = new Color32(12, 31, 28, 255);
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    if ((x == 0 || x == Width - 1) && (y == 0 || y == Height - 1)) continue;
                    pixels[(Height - 1 - y) * AtlasWidth + x] = y == 0 || x == 0 ? rim :
                        y == Height - 1 || x == Width - 1 ? shadow : glass;
                }
            var phosphor = new Color32(170, 255, 111, 255);
            var shine = new Color32(218, 255, 166, 255);
            for (int glyph = 0; glyph < Rows.Length; glyph++)
                for (int y = 0; y < GlyphHeight; y++)
                    for (int x = 0; x < GlyphWidth; x++)
                        if (((Rows[glyph][y] - '0') & (4 >> x)) != 0)
                            pixels[(Height + GlyphHeight - 1 - y) * AtlasWidth + glyph * GlyphWidth + x] = y == 0 ? shine : phosphor;
            return pixels;
        }

        private static void CreateAtlas()
        {
            atlas = new Texture2D(AtlasWidth, Height + GlyphHeight, TextureFormat.RGBA32, false) {
                name = "MedicineCraftingbyKuon.ChipReadout", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            atlas.SetPixels32(AtlasPixels());
            atlas.Apply(false, false);
            Sprite Slice(int x, int y, int width, int height) => Sprite.Create(atlas,
                new Rect(x, y, width, height), new Vector2(0, 1), 100f, 0, SpriteMeshType.FullRect);
            panel = Slice(0, 0, Width, Height);
            for (int i = 0; i < glyphs.Length; i++) glyphs[i] = Slice(i * GlyphWidth, Height, GlyphWidth, GlyphHeight);
        }

        internal static void Clear()
        {
            layers.Clear();
            foreach (var glyph in glyphs) if (glyph != null) UnityEngine.Object.Destroy(glyph);
            Array.Clear(glyphs, 0, glyphs.Length);
            if (panel != null) UnityEngine.Object.Destroy(panel);
            if (atlas != null) UnityEngine.Object.Destroy(atlas);
            panel = null;
            atlas = null;
        }
    }
}
