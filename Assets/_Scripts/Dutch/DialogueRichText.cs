using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace DutchGame
{
    /// <summary>
    /// Parses custom Inscryption-style dialogue markup tags:
    ///   &lt;b&gt;...&lt;/b&gt;                - bold
    ///   &lt;i&gt;...&lt;/i&gt;                - italic
    ///   &lt;color=#RRGGBB&gt;...&lt;/color&gt; - text color (hex or Unity color name)
    ///   &lt;shake&gt;...&lt;/shake&gt;        - per-character shaking text (optional intensity: &lt;shake=2.5&gt;)
    /// Produces balanced Unity rich-text prefixes for typewriter reveal plus per-index shake intensities.
    /// </summary>
    public static class DialogueRichTextParser
    {
        public struct StyledChar
        {
            public char Char;
            public bool Bold;
            public bool Italic;
            public string Color;
            public float ShakeIntensity;
        }

        public sealed class ParsedDialogue
        {
            public readonly List<StyledChar> Chars = new List<StyledChar>();
            public bool HasAnyShake;
            public int Length => Chars.Count;
        }

        private const float DefaultShakeIntensity = 2.0f;

        /// <summary>
        /// Full CSS/X11 named color palette + game-friendly aliases resolved to #RRGGBB
        /// so any color name works in UnityEngine.UI.Text (not just Unity's default 22 names).
        /// </summary>
        private static readonly Dictionary<string, string> NamedColors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Reds & Pinks
            { "red", "#FF3B3B" }, { "crimson", "#DC143C" }, { "darkred", "#8B0000" },
            { "firebrick", "#B22222" }, { "indianred", "#CD5C5C" }, { "lightcoral", "#F08080" },
            { "salmon", "#FA8072" }, { "darksalmon", "#E9967A" }, { "lightsalmon", "#FFA07A" },
            { "scarlet", "#FF2400" }, { "blood", "#9E1B1B" }, { "ruby", "#E0115F" },
            { "wine", "#722F37" }, { "maroon", "#800000" }, { "pink", "#FFC0CB" },
            { "lightpink", "#FFB6C1" }, { "hotpink", "#FF69B4" }, { "deeppink", "#FF1493" },
            { "rose", "#FF6688" }, { "palevioletred", "#DB7093" }, { "mediumvioletred", "#C71585" },

            // Oranges, Golds & Yellows
            { "orange", "#FFA500" }, { "darkorange", "#FF8C00" }, { "orangered", "#FF4500" },
            { "coral", "#FF7F50" }, { "tomato", "#FF6347" }, { "amber", "#FFBF00" },
            { "gold", "#FFD700" }, { "yellow", "#FFFF00" }, { "lightyellow", "#FFFFE0" },
            { "lemonchiffon", "#FFFACD" }, { "lightgoldenrodyellow", "#FAFAD2" },
            { "papayawhip", "#FFEFD5" }, { "moccasin", "#FFE4B5" }, { "peach", "#FFDAB9" },
            { "peachpuff", "#FFDAB9" }, { "palegoldenrod", "#EEE8AA" }, { "khaki", "#F0E68C" },
            { "darkkhaki", "#BDB76B" }, { "goldenrod", "#DAA520" }, { "darkgoldenrod", "#B8860B" },
            { "bronze", "#CD7F32" }, { "copper", "#D97B43" }, { "cream", "#FFFDD0" },

            // Greens
            { "green", "#2ECC71" }, { "lime", "#7AE09B" }, { "limegreen", "#32CD32" },
            { "emerald", "#50C878" }, { "mint", "#98FF98" }, { "jade", "#00A86B" },
            { "forestgreen", "#228B22" }, { "darkgreen", "#006400" }, { "seagreen", "#2E8B57" },
            { "mediumseagreen", "#3CB371" }, { "lightseagreen", "#20B2AA" },
            { "springgreen", "#00FF7F" }, { "mediumspringgreen", "#00FA9A" },
            { "palegreen", "#98FB98" }, { "lightgreen", "#90EE90" }, { "darkseagreen", "#8FBC8F" },
            { "greenyellow", "#ADFF2F" }, { "chartreuse", "#7FFF00" }, { "lawngreen", "#7CFC00" },
            { "olive", "#808000" }, { "olivedrab", "#6B8E23" }, { "darkolivegreen", "#556B2F" },
            { "yellowgreen", "#9ACD32" },

            // Cyans & Blues
            { "cyan", "#00FFFF" }, { "aqua", "#00FFFF" }, { "lightcyan", "#E0FFFF" },
            { "aquamarine", "#7FFFD4" }, { "turquoise", "#40E0D0" }, { "mediumturquoise", "#48D1CC" },
            { "darkturquoise", "#00CED1" }, { "paleturquoise", "#AFEEEE" }, { "teal", "#008080" },
            { "darkcyan", "#008B8B" }, { "cadetblue", "#5F9EA0" },
            { "blue", "#4DA6FF" }, { "lightblue", "#8CCBFF" }, { "skyblue", "#87CEEB" },
            { "lightskyblue", "#87CEFA" }, { "deepskyblue", "#00BFFF" }, { "dodgerblue", "#1E90FF" },
            { "cornflowerblue", "#6495ED" }, { "steelblue", "#4682B4" }, { "lightsteelblue", "#B0C4DE" },
            { "powderblue", "#B0E0E6" }, { "royalblue", "#4169E1" }, { "sapphire", "#2E5CE6" },
            { "mediumblue", "#0000CD" }, { "darkblue", "#00008B" }, { "navy", "#000080" },
            { "midnightblue", "#191970" }, { "aliceblue", "#F0F8FF" }, { "azure", "#F0FFFF" },

            // Purples & Violets
            { "purple", "#B46CE6" }, { "violet", "#EE82EE" }, { "magenta", "#C892E6" },
            { "fuchsia", "#FF00FF" }, { "orchid", "#DA70D6" }, { "mediumorchid", "#BA55D3" },
            { "darkorchid", "#9932CC" }, { "darkviolet", "#9400D3" }, { "blueviolet", "#8A2BE2" },
            { "indigo", "#4B0082" }, { "slateblue", "#6A5ACD" }, { "mediumslateblue", "#7B68EE" },
            { "darkslateblue", "#483D8B" }, { "mediumpurple", "#9370DB" }, { "plum", "#DDA0DD" },
            { "thistle", "#D8BFD8" }, { "lavender", "#E6E6FA" }, { "rebeccapurple", "#663399" },
            { "darkmagenta", "#8B008B" },

            // Browns & Neutrals
            { "brown", "#A52A2A" }, { "saddlebrown", "#8B4513" }, { "sienna", "#A0522D" },
            { "chocolate", "#D2691E" }, { "peru", "#CD853F" }, { "sandybrown", "#F4A460" },
            { "burlywood", "#DEB887" }, { "tan", "#D2B48C" }, { "rosybrown", "#BC8F8F" },
            { "wheat", "#F5DEB3" }, { "navajowhite", "#FFDEAD" }, { "bisque", "#FFE4C4" },
            { "blanchedalmond", "#FFEBCD" }, { "cornsilk", "#FFF8DC" }, { "beige", "#F5F5DC" },
            { "parchment", "#E8DCC2" }, { "ivory", "#FFFFF0" }, { "linen", "#FAF0E6" },
            { "antiquewhite", "#FAEBD7" }, { "oldlace", "#FDF5E6" }, { "seashell", "#FFF5EE" },
            { "snow", "#FFFAFA" }, { "white", "#FFFFFF" }, { "whitesmoke", "#F5F5F5" },
            { "gainsboro", "#DCDCDC" }, { "lightgrey", "#D3D3D3" }, { "lightgray", "#D3D3D3" },
            { "silver", "#C0C0C0" }, { "darkgray", "#A9A9A9" }, { "darkgrey", "#A9A9A9" },
            { "gray", "#808080" }, { "grey", "#808080" }, { "ash", "#9E9E9E" },
            { "dimgray", "#696969" }, { "dimgrey", "#696969" }, { "lightslategray", "#778899" },
            { "lightslategrey", "#778899" }, { "slategray", "#708090" }, { "slategrey", "#708090" },
            { "darkslategray", "#2F4F4F" }, { "darkslategrey", "#2F4F4F" },
            { "charcoal", "#36454F" }, { "black", "#000000" }
        };

        public static string ResolveColor(string colorValue)
        {
            if (string.IsNullOrWhiteSpace(colorValue))
                return null;

            string trimmed = colorValue.Trim().Trim('"', '\'');
            if (NamedColors.TryGetValue(trimmed, out string hex))
                return hex;

            return trimmed;
        }

        public static ParsedDialogue Parse(string raw)
        {
            ParsedDialogue parsed = new ParsedDialogue();
            if (string.IsNullOrEmpty(raw))
                return parsed;

            int boldDepth = 0;
            int italicDepth = 0;
            Stack<string> colorStack = new Stack<string>();
            Stack<float> shakeStack = new Stack<float>();

            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (ch == '<')
                {
                    int close = raw.IndexOf('>', i + 1);
                    if (close > i + 1)
                    {
                        string tag = raw.Substring(i + 1, close - i - 1).Trim();
                        if (TryApplyTag(tag, ref boldDepth, ref italicDepth, colorStack, shakeStack))
                        {
                            i = close;
                            continue;
                        }
                    }
                }

                float shake = shakeStack.Count > 0 ? shakeStack.Peek() : 0f;
                if (shake > 0f)
                    parsed.HasAnyShake = true;

                parsed.Chars.Add(new StyledChar
                {
                    Char = ch,
                    Bold = boldDepth > 0,
                    Italic = italicDepth > 0,
                    Color = colorStack.Count > 0 ? colorStack.Peek() : null,
                    ShakeIntensity = shake
                });
            }

            return parsed;
        }

        /// <summary>
        /// Newlines separate consecutive subtitle pages within one dialogue.
        /// Parse styling first so tags spanning a page break remain active on both pages.
        /// </summary>
        public static List<ParsedDialogue> ParsePages(string raw)
        {
            string normalized = (raw ?? string.Empty)
                .Replace("\r\n", "\n").Replace('\r', '\n').Replace("\\n", "\n");
            ParsedDialogue parsed = Parse(normalized);
            List<ParsedDialogue> pages = new List<ParsedDialogue>();
            ParsedDialogue page = new ParsedDialogue();

            for (int i = 0; i <= parsed.Length; i++)
            {
                if (i == parsed.Length || parsed.Chars[i].Char == '\n')
                {
                    if (page.Chars.Exists(c => !char.IsWhiteSpace(c.Char)))
                        pages.Add(page);
                    page = new ParsedDialogue();
                    continue;
                }

                StyledChar character = parsed.Chars[i];
                page.Chars.Add(character);
                if (character.ShakeIntensity > 0f)
                    page.HasAnyShake = true;
            }

            return pages;
        }

        /// <summary>
        /// Builds a valid Unity rich-text string for the first <paramref name="visibleCount"/> characters
        /// and fills <paramref name="shakePerIndex"/> with a 1-to-1 per-character shake intensity array.
        /// </summary>
        public static string BuildVisibleRichText(ParsedDialogue parsed, int visibleCount, List<float> shakePerIndex)
        {
            shakePerIndex.Clear();
            if (parsed == null || visibleCount <= 0)
                return string.Empty;

            int count = Mathf.Min(visibleCount, parsed.Chars.Count);
            StringBuilder sb = new StringBuilder(count + 48);

            bool curBold = false;
            bool curItalic = false;
            string curColor = null;

            for (int i = 0; i < count; i++)
            {
                StyledChar sc = parsed.Chars[i];
                bool styleChanged = sc.Bold != curBold || sc.Italic != curItalic || !string.Equals(sc.Color, curColor, StringComparison.Ordinal);

                if (styleChanged)
                {
                    CloseTags(sb, curBold, curItalic, curColor);
                    OpenTags(sb, sc.Bold, sc.Italic, sc.Color);
                    curBold = sc.Bold;
                    curItalic = sc.Italic;
                    curColor = sc.Color;
                }

                sb.Append(sc.Char);
                // UnityEngine.UI.Text only generates vertex quads for non-whitespace glyphs (and never for rich-text tags)
                if (!char.IsWhiteSpace(sc.Char))
                    shakePerIndex.Add(sc.ShakeIntensity);
            }

            CloseTags(sb, curBold, curItalic, curColor);
            return sb.ToString();
        }

        private static bool TryApplyTag(
            string tag,
            ref int boldDepth,
            ref int italicDepth,
            Stack<string> colorStack,
            Stack<float> shakeStack)
        {
            if (string.IsNullOrEmpty(tag)) return false;

            string lower = tag.ToLowerInvariant();
            if (lower == "b")
            {
                boldDepth++;
                return true;
            }
            if (lower == "/b")
            {
                if (boldDepth > 0) boldDepth--;
                return true;
            }
            if (lower == "i")
            {
                italicDepth++;
                return true;
            }
            if (lower == "/i")
            {
                if (italicDepth > 0) italicDepth--;
                return true;
            }
            if (lower == "shake")
            {
                shakeStack.Push(DefaultShakeIntensity);
                return true;
            }
            if (lower.StartsWith("shake=", StringComparison.Ordinal))
            {
                string valStr = tag.Substring(6).Trim();
                if (!float.TryParse(valStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float intensity) || intensity <= 0f)
                    intensity = DefaultShakeIntensity;
                shakeStack.Push(Mathf.Clamp(intensity, 0.3f, 8f));
                return true;
            }
            if (lower == "/shake")
            {
                if (shakeStack.Count > 0) shakeStack.Pop();
                return true;
            }
            if (lower.StartsWith("color=", StringComparison.Ordinal))
            {
                string colorVal = ResolveColor(tag.Substring(6));
                if (!string.IsNullOrEmpty(colorVal))
                {
                    colorStack.Push(colorVal);
                    return true;
                }
                return false;
            }
            if (lower == "/color")
            {
                if (colorStack.Count > 0) colorStack.Pop();
                return true;
            }

            return false;
        }

        private static void OpenTags(StringBuilder sb, bool bold, bool italic, string color)
        {
            if (bold) sb.Append("<b>");
            if (italic) sb.Append("<i>");
            if (!string.IsNullOrEmpty(color)) sb.Append($"<color={color}>");
        }

        private static void CloseTags(StringBuilder sb, bool bold, bool italic, string color)
        {
            if (!string.IsNullOrEmpty(color)) sb.Append("</color>");
            if (italic) sb.Append("</i>");
            if (bold) sb.Append("</b>");
        }
    }

    /// <summary>
    /// Per-character vertex shake effect for UnityEngine.UI.Text.
    /// Must be added BEFORE Shadow components so shadows shake in lockstep with letters.
    /// </summary>
    [RequireComponent(typeof(Text))]
    public class DialogueTextShakeEffect : BaseMeshEffect
    {
        private readonly List<float> _shakePerCharIndex = new List<float>();
        private float _globalShakeIntensity;
        private bool _hasActiveShake;

        public bool HasActiveShake => _hasActiveShake || _globalShakeIntensity > 0f;

        public void SetShakeMask(List<float> mask, float globalIntensity = 0f)
        {
            _shakePerCharIndex.Clear();
            _hasActiveShake = false;
            _globalShakeIntensity = Mathf.Max(0f, globalIntensity);

            if (mask != null)
            {
                for (int i = 0; i < mask.Count; i++)
                {
                    float v = mask[i];
                    _shakePerCharIndex.Add(v);
                    if (v > 0f) _hasActiveShake = true;
                }
            }

            if (graphic != null)
                graphic.SetVerticesDirty();
        }

        public void ClearShake()
        {
            _shakePerCharIndex.Clear();
            _hasActiveShake = false;
            _globalShakeIntensity = 0f;
            if (graphic != null)
                graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || !HasActiveShake || vh.currentVertCount == 0)
                return;

            int quadCount = vh.currentVertCount / 4;
            float time = Time.unscaledTime;
            // Quantize time slightly for snappy Inscryption-style jitter (~30 Hz)
            float step = Mathf.Floor(time * 32f);

            UIVertex vert = default;

            for (int q = 0; q < quadCount; q++)
            {
                float intensity = _globalShakeIntensity;
                if (q < _shakePerCharIndex.Count && _shakePerCharIndex[q] > intensity)
                    intensity = _shakePerCharIndex[q];

                if (intensity <= 0f) continue;

                // Deterministic per-character jitter per step
                float seedX = Mathf.Sin((q * 12.9898f + step * 78.233f)) * 43758.5453f;
                float seedY = Mathf.Sin((q * 39.3468f + step * 11.135f)) * 24634.6345f;
                float ox = ((seedX - Mathf.Floor(seedX)) * 2f - 1f) * intensity;
                float oy = ((seedY - Mathf.Floor(seedY)) * 2f - 1f) * intensity;
                Vector3 offset = new Vector3(ox, oy, 0f);

                int baseVert = q * 4;
                for (int v = 0; v < 4; v++)
                {
                    vh.PopulateUIVertex(ref vert, baseVert + v);
                    vert.position += offset;
                    vh.SetUIVertex(vert, baseVert + v);
                }
            }
        }
    }
}
