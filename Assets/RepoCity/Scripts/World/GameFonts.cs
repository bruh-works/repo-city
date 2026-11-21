using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// The game's fonts: Unity's built-in Latin font for almost everything, and Repo City Han for any text with
    /// Chinese, Japanese or Korean characters, like Hangzhou's street names or a Chinese repo's bug titles. Repo City Han
    /// is Noto Sans SC (SIL Open Font License, github.com/notofonts/noto-cjk) cut down by Tools/bake/cjkfont.mjs to the
    /// characters the game can show. A browser can't lend a web game its own fonts, so without it that text is blank.
    /// </summary>
    public static class GameFonts
    {
        static Font latin, han;
        static Material hanText;

        public static Font Latin => latin != null ? latin : (latin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
        public static Font Han => han != null ? han : (han = Resources.Load<Font>("Fonts/RepoCityHan-Regular"));

        /// <summary>A Chinese, Japanese or Korean character (or CJK punctuation, or a full-width form).</summary>
        public static bool IsHan(char c) =>
            (c >= '⺀' && c <= '鿿') || (c >= '가' && c <= '힯') || (c >= '豈' && c <= '﫿') ||
            (c >= '︰' && c <= '﹏') || (c >= '＀' && c <= '￯');

        public static bool NeedsHan(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text) if (IsHan(c)) return true;
            return false;
        }

        /// <summary>The font that can draw this text (Repo City Han has Latin letters too, for mixed text).</summary>
        public static Font For(string text) => NeedsHan(text) && Han != null ? Han : Latin;

        /// <summary>Sets a UI text, switching its font to one that can draw it.</summary>
        public static void Set(UnityEngine.UI.Text t, string text)
        {
            text ??= "";
            var font = For(text);
            if (t.font != font) t.font = font;
            if (t.text != text) t.text = text;
        }

        /// <summary>Sets a 3D text, switching its font and material to ones that can draw it.</summary>
        public static void Set(TextMesh tm, string text)
        {
            text ??= "";
            var font = For(text);
            if (tm.font != font) tm.font = font;
            var renderer = tm.GetComponent<MeshRenderer>();
            var material = MaterialFor(font);
            if (material != null && renderer.sharedMaterial != material) renderer.sharedMaterial = material;
            if (tm.text != text) tm.text = text;
        }

        /// <summary>About how wide a line of text is, in ems: Chinese characters are full width, Latin ones about 0.62.</summary>
        public static float Ems(string text)
        {
            float ems = 0f;
            foreach (char c in text ?? "") ems += IsHan(c) ? 1f : 0.62f;
            return ems;
        }

        // 3D text draws with the Text shader and its font's glyph texture; Repo City Han gets its own copy of that material.
        static Material MaterialFor(Font font)
        {
            var latinText = InteriorBuilder.TextMaterial;
            if (font != Han || latinText == null) return latinText != null ? latinText : font.material;
            if (hanText == null)
            {
                hanText = new Material(latinText) { name = "Text (Repo City Han)", mainTexture = font.material.mainTexture };
                Font.textureRebuilt += rebuilt => { if (rebuilt == han && hanText != null) hanText.mainTexture = rebuilt.material.mainTexture; };
            }
            return hanText;
        }
    }
}
