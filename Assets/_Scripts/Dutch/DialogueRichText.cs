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
                    CloseTags(sb, shakePerIndex, curBold, curItalic, curColor);
                    OpenTags(sb, shakePerIndex, sc.Bold, sc.Italic, sc.Color);
                    curBold = sc.Bold;
                    curItalic = sc.Italic;
                    curColor = sc.Color;
                }

                sb.Append(sc.Char);
                shakePerIndex.Add(sc.ShakeIntensity);
            }

            CloseTags(sb, shakePerIndex, curBold, curItalic, curColor);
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
                string colorVal = tag.Substring(6).Trim();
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

        private static void OpenTags(StringBuilder sb, List<float> shakePerIndex, bool bold, bool italic, string color)
        {
            if (bold) AppendTag(sb, shakePerIndex, "<b>");
            if (italic) AppendTag(sb, shakePerIndex, "<i>");
            if (!string.IsNullOrEmpty(color)) AppendTag(sb, shakePerIndex, $"<color={color}>");
        }

        private static void CloseTags(StringBuilder sb, List<float> shakePerIndex, bool bold, bool italic, string color)
        {
            if (!string.IsNullOrEmpty(color)) AppendTag(sb, shakePerIndex, "</color>");
            if (italic) AppendTag(sb, shakePerIndex, "</i>");
            if (bold) AppendTag(sb, shakePerIndex, "</b>");
        }

        private static void AppendTag(StringBuilder sb, List<float> shakePerIndex, string tag)
        {
            sb.Append(tag);
            for (int i = 0; i < tag.Length; i++)
                shakePerIndex.Add(0f);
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
