using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// A 4 x 4 atlas of 5 x 7 pixel hex digits (0-F), drawn in code, so the
    /// "made of code" look needs no font. Each glyph sits in an 8 x 8 cell;
    /// glyph i is in column i % 4, row i / 4 (row 0 at the bottom).
    /// </summary>
    public static class GlyphAtlas
    {
        static Texture2D texture;

        // Rows top to bottom, 5 bits per row (bit 4 = leftmost pixel).
        static readonly int[][] Glyphs =
        {
            new[] { 0b01110, 0b10001, 0b10011, 0b10101, 0b11001, 0b10001, 0b01110 }, // 0
            new[] { 0b00100, 0b01100, 0b00100, 0b00100, 0b00100, 0b00100, 0b01110 }, // 1
            new[] { 0b01110, 0b10001, 0b00001, 0b00010, 0b00100, 0b01000, 0b11111 }, // 2
            new[] { 0b11111, 0b00010, 0b00100, 0b00010, 0b00001, 0b10001, 0b01110 }, // 3
            new[] { 0b00010, 0b00110, 0b01010, 0b10010, 0b11111, 0b00010, 0b00010 }, // 4
            new[] { 0b11111, 0b10000, 0b11110, 0b00001, 0b00001, 0b10001, 0b01110 }, // 5
            new[] { 0b00110, 0b01000, 0b10000, 0b11110, 0b10001, 0b10001, 0b01110 }, // 6
            new[] { 0b11111, 0b00001, 0b00010, 0b00100, 0b01000, 0b01000, 0b01000 }, // 7
            new[] { 0b01110, 0b10001, 0b10001, 0b01110, 0b10001, 0b10001, 0b01110 }, // 8
            new[] { 0b01110, 0b10001, 0b10001, 0b01111, 0b00001, 0b00010, 0b01100 }, // 9
            new[] { 0b01110, 0b10001, 0b10001, 0b11111, 0b10001, 0b10001, 0b10001 }, // A
            new[] { 0b11110, 0b10001, 0b10001, 0b11110, 0b10001, 0b10001, 0b11110 }, // B
            new[] { 0b01110, 0b10001, 0b10000, 0b10000, 0b10000, 0b10001, 0b01110 }, // C
            new[] { 0b11100, 0b10010, 0b10001, 0b10001, 0b10001, 0b10010, 0b11100 }, // D
            new[] { 0b11111, 0b10000, 0b10000, 0b11110, 0b10000, 0b10000, 0b11111 }, // E
            new[] { 0b11111, 0b10000, 0b10000, 0b11110, 0b10000, 0b10000, 0b10000 }, // F
        };

        public static Texture2D Texture
        {
            get
            {
                if (texture == null) texture = Build();
                return texture;
            }
        }

        static Texture2D Build()
        {
            const int cell = 8, grid = 4, size = cell * grid;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
            {
                name = "RepoCity Glyphs",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[size * size];
            for (int i = 0; i < Glyphs.Length; i++)
            {
                int cx = (i % grid) * cell, cy = (i / grid) * cell;
                for (int row = 0; row < 7; row++)
                    for (int col = 0; col < 5; col++)
                    {
                        if ((Glyphs[i][row] & (1 << (4 - col))) == 0) continue;
                        int x = cx + 1 + col, y = cy + 1 + (6 - row);
                        pixels[y * size + x] = new Color32(255, 255, 255, 255);
                    }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
