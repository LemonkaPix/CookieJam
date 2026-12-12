using System.Collections.Generic;
using UnityEngine;

namespace DutchGame
{
    /// <summary>
    /// Dynamically composes playing card textures at runtime from the single CardSpriteAtlas spritesheet.
    /// - Corner rank + small suit symbol (top-left & rotated 180° bottom-right)
    /// - Number cards (2..10): dynamically generates exact N suit symbols in classic pip layouts
    /// - Ace & Face cards (A, J, Q, K): renders center illustration from the spritesheet + suit accents
    /// All generated textures are cached per (Suit, Rank).
    /// </summary>
    public class CardFaceGenerator
    {
        private const int CardWidth = 512;
        private const int CardHeight = 768;

        private readonly CardSpriteAtlas _atlas;
        private readonly Color32[] _sheetPixels;
        private readonly int _sheetW;
        private readonly int _sheetH;

        private readonly Dictionary<CardData, Texture2D> _faceCache = new Dictionary<CardData, Texture2D>();
        private Texture2D _backTexture;

        private struct PipPos
        {
            public float X;        // -1..1 within center pip box
            public float Y;        // -1..1 within center pip box (+Y is top)
            public bool Inverted;  // Rotate 180 degrees

            public PipPos(float x, float y, bool inverted = false)
            {
                X = x;
                Y = y;
                Inverted = inverted;
            }
        }

        // Authentic classic playing card pip layouts for 2 through 10
        private static readonly Dictionary<int, PipPos[]> PipLayouts = new Dictionary<int, PipPos[]>
        {
            [2] = new[]
            {
                new PipPos(0f, 0.85f, false),
                new PipPos(0f, -0.85f, true)
            },
            [3] = new[]
            {
                new PipPos(0f, 0.85f, false),
                new PipPos(0f, 0f, false),
                new PipPos(0f, -0.85f, true)
            },
            [4] = new[]
            {
                new PipPos(-0.62f, 0.85f, false), new PipPos(0.62f, 0.85f, false),
                new PipPos(-0.62f, -0.85f, true), new PipPos(0.62f, -0.85f, true)
            },
            [5] = new[]
            {
                new PipPos(-0.62f, 0.85f, false), new PipPos(0.62f, 0.85f, false),
                new PipPos(0f, 0f, false),
                new PipPos(-0.62f, -0.85f, true), new PipPos(0.62f, -0.85f, true)
            },
            [6] = new[]
            {
                new PipPos(-0.62f, 0.85f, false), new PipPos(0.62f, 0.85f, false),
                new PipPos(-0.62f, 0f, false),    new PipPos(0.62f, 0f, false),
                new PipPos(-0.62f, -0.85f, true), new PipPos(0.62f, -0.85f, true)
            },
            [7] = new[]
            {
                new PipPos(-0.62f, 0.85f, false), new PipPos(0.62f, 0.85f, false),
                new PipPos(0f, 0.43f, false),
                new PipPos(-0.62f, 0f, false),    new PipPos(0.62f, 0f, false),
                new PipPos(-0.62f, -0.85f, true), new PipPos(0.62f, -0.85f, true)
            },
            [8] = new[]
            {
                new PipPos(-0.62f, 0.85f, false), new PipPos(0.62f, 0.85f, false),
                new PipPos(0f, 0.43f, false),
                new PipPos(-0.62f, 0f, false),    new PipPos(0.62f, 0f, false),
                new PipPos(0f, -0.43f, true),
                new PipPos(-0.62f, -0.85f, true), new PipPos(0.62f, -0.85f, true)
            },
            [9] = new[]
            {
                new PipPos(-0.64f, 0.88f, false), new PipPos(0.64f, 0.88f, false),
                new PipPos(-0.64f, 0.30f, false), new PipPos(0.64f, 0.30f, false),
                new PipPos(0f, 0f, false),
                new PipPos(-0.64f, -0.30f, true), new PipPos(0.64f, -0.30f, true),
                new PipPos(-0.64f, -0.88f, true), new PipPos(0.64f, -0.88f, true)
            },
            [10] = new[]
            {
                new PipPos(-0.64f, 0.88f, false), new PipPos(0.64f, 0.88f, false),
                new PipPos(0f, 0.58f, false),
                new PipPos(-0.64f, 0.29f, false), new PipPos(0.64f, 0.29f, false),
                new PipPos(-0.64f, -0.29f, true), new PipPos(0.64f, -0.29f, true),
                new PipPos(0f, -0.58f, true),
                new PipPos(-0.64f, -0.88f, true), new PipPos(0.64f, -0.88f, true)
            }
        };

        public CardFaceGenerator(CardSpriteAtlas atlas)
        {
            _atlas = atlas;
            if (_atlas != null && _atlas.SourceSpritesheet != null)
            {
                _sheetW = _atlas.SourceSpritesheet.width;
                _sheetH = _atlas.SourceSpritesheet.height;
                _sheetPixels = _atlas.SourceSpritesheet.GetPixels32();
            }
            else
            {
                Debug.LogError("[CardFaceGenerator] Missing CardSpriteAtlas or SourceSpritesheet!");
            }
        }

        public Texture2D GetCardFaceTexture(CardData card)
        {
            if (_faceCache.TryGetValue(card, out var cached) && cached != null)
                return cached;

            Texture2D tex = BuildCardFaceTexture(card);
            _faceCache[card] = tex;
            return tex;
        }

        public Texture2D GetCardBackTexture()
        {
            if (_backTexture != null)
                return _backTexture;

            _backTexture = BuildCardBackTexture();
            return _backTexture;
        }

        private Texture2D BuildCardFaceTexture(CardData card)
        {
            Color32[] dst = new Color32[CardWidth * CardHeight];

            // 1. Fill warm ivory card stock with subtle aged border & dark edge
            Color32 paper = _atlas != null ? (Color32)_atlas.CardPaperColor : new Color32(248, 244, 235, 255);
            Color32 edgeShade = new Color32(226, 218, 202, 255);
            Color32 redGold = new Color32(198, 152, 54, 255);

            for (int y = 0; y < CardHeight; y++)
            {
                for (int x = 0; x < CardWidth; x++)
                {
                    // Subtle vignette near border
                    int dx = Mathf.Min(x, CardWidth - 1 - x);
                    int dy = Mathf.Min(y, CardHeight - 1 - y);
                    int d = Mathf.Min(dx, dy);
                    Color32 col = d < 10 ? edgeShade : paper;

                    // Subtle gold highlight trim on Red Kings (0 points special card!)
                    if (card.Rank == CardRank.King && card.IsRed && d >= 10 && d <= 15)
                        col = redGold;

                    dst[y * CardWidth + x] = col;
                }
            }

            if (_atlas != null && _sheetPixels != null)
            {
                Sprite suitSprite = _atlas.GetSuitSprite(card.Suit);
                Sprite rankSprite = _atlas.GetRankSprite(card.Rank);
                Color suitTint = _atlas.GetColorForSuit(card.Suit);

                // 2. Corner indices (top-left & rotated bottom-right)
                // Unity Texture2D y=0 is bottom, y=CardHeight is top
                float cornerX = 60f;
                float cornerRankY = CardHeight - 72f;
                float cornerSuitY = CardHeight - 148f;
                float rankSize = card.Rank == CardRank.Ten ? 90f : 84f;
                float cornerSuitSize = 60f;

                // Top-left corner
                BlitSprite(dst, rankSprite, cornerX, cornerRankY, rankSize, rankSize, suitTint, false);
                BlitSprite(dst, suitSprite, cornerX, cornerSuitY, cornerSuitSize, cornerSuitSize, Color.white, false);

                // Bottom-right corner (rotated 180°)
                BlitSprite(dst, rankSprite, CardWidth - cornerX, CardHeight - cornerRankY, rankSize, rankSize, suitTint, true);
                BlitSprite(dst, suitSprite, CardWidth - cornerX, CardHeight - cornerSuitY, cornerSuitSize, cornerSuitSize, Color.white, true);

                // 3. Center area: either dynamic pips (2..10) OR center artwork (A, J, Q, K)
                int rankVal = (int)card.Rank;
                if (rankVal >= 2 && rankVal <= 10)
                {
                    // Dynamically generate N suit symbols in the center of the card
                    if (PipLayouts.TryGetValue(rankVal, out PipPos[] pips))
                    {
                        float centerX = CardWidth * 0.5f;
                        float centerY = CardHeight * 0.5f;
                        float halfBoxW = 128f;
                        float halfBoxH = 262f;
                        float pipSize = rankVal >= 9 ? 94f : (rankVal >= 7 ? 102f : 112f);

                        for (int i = 0; i < pips.Length; i++)
                        {
                            float px = centerX + pips[i].X * halfBoxW;
                            float py = centerY + pips[i].Y * halfBoxH;
                            BlitSprite(dst, suitSprite, px, py, pipSize, pipSize, Color.white, pips[i].Inverted);
                        }
                    }
                }
                else
                {
                    // Ace, Jack, Queen, King illustration from spritesheet
                    Sprite artSprite = _atlas.GetCenterArtSprite(card.Rank);
                    float artW = 326f;
                    float artH = 548f;
                    BlitSprite(dst, artSprite, CardWidth * 0.5f, CardHeight * 0.5f, artW, artH, Color.white, false);

                    if (card.Rank == CardRank.Ace)
                    {
                        // Stamp large crisp suit symbol inside the ornate Ace medallion
                        BlitSprite(dst, suitSprite, CardWidth * 0.5f, CardHeight * 0.5f, 152f, 152f, Color.white, false);
                    }
                    else
                    {
                        // For J, Q, K: stamp clear suit pips in the inner top-right & bottom-left corners of the court frame
                        BlitSprite(dst, suitSprite, CardWidth * 0.5f + 106f, CardHeight * 0.5f + 196f, 54f, 54f, Color.white, false);
                        BlitSprite(dst, suitSprite, CardWidth * 0.5f - 106f, CardHeight * 0.5f - 196f, 54f, 54f, Color.white, true);
                    }
                }
            }

            Texture2D tex = new Texture2D(CardWidth, CardHeight, TextureFormat.RGBA32, true);
            tex.name = $"Card_{card.Suit}_{card.Rank}";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            tex.SetPixels32(dst);
            tex.Apply(true, false);
            return tex;
        }

        private void BlitSprite(Color32[] dst, Sprite sprite, float centerX, float centerY, float drawW, float drawH, Color tint, bool rotate180)
        {
            if (sprite == null || _sheetPixels == null)
                return;

            Rect sr = sprite.rect;
            int minX = Mathf.Max(0, Mathf.FloorToInt(centerX - drawW * 0.5f));
            int maxX = Mathf.Min(CardWidth - 1, Mathf.CeilToInt(centerX + drawW * 0.5f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(centerY - drawH * 0.5f));
            int maxY = Mathf.Min(CardHeight - 1, Mathf.CeilToInt(centerY + drawH * 0.5f));

            float startX = centerX - drawW * 0.5f;
            float startY = centerY - drawH * 0.5f;

            for (int y = minY; y <= maxY; y++)
            {
                float v = (y + 0.5f - startY) / drawH;
                if (v < 0f || v > 1f) continue;
                if (rotate180) v = 1f - v;
                float sy = sr.y + v * (sr.height - 1f);

                for (int x = minX; x <= maxX; x++)
                {
                    float u = (x + 0.5f - startX) / drawW;
                    if (u < 0f || u > 1f) continue;
                    if (rotate180) u = 1f - u;
                    float sx = sr.x + u * (sr.width - 1f);

                    Color src = SampleBilinear(sx, sy);
                    if (src.a <= 0.004f) continue;

                    src.r *= tint.r;
                    src.g *= tint.g;
                    src.b *= tint.b;
                    float a = src.a * tint.a;

                    int idx = y * CardWidth + x;
                    Color32 bg = dst[idx];
                    float invA = 1f - a;

                    byte r = (byte)Mathf.Clamp(Mathf.RoundToInt((src.r * a + (bg.r / 255f) * invA) * 255f), 0, 255);
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt((src.g * a + (bg.g / 255f) * invA) * 255f), 0, 255);
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt((src.b * a + (bg.b / 255f) * invA) * 255f), 0, 255);
                    dst[idx] = new Color32(r, g, b, 255);
                }
            }
        }

        private Color SampleBilinear(float fx, float fy)
        {
            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, _sheetW - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, _sheetH - 1);
            int x1 = Mathf.Min(x0 + 1, _sheetW - 1);
            int y1 = Mathf.Min(y0 + 1, _sheetH - 1);

            float tx = fx - x0;
            float ty = fy - y0;

            Color c00 = _sheetPixels[y0 * _sheetW + x0];
            Color c10 = _sheetPixels[y0 * _sheetW + x1];
            Color c01 = _sheetPixels[y1 * _sheetW + x0];
            Color c11 = _sheetPixels[y1 * _sheetW + x1];

            Color cx0 = Color.LerpUnclamped(c00, c10, tx);
            Color cx1 = Color.LerpUnclamped(c01, c11, tx);
            return Color.LerpUnclamped(cx0, cx1, ty);
        }

        private Texture2D BuildCardBackTexture()
        {
            const int w = CardWidth;
            const int h = CardHeight;
            Color32[] pixels = new Color32[w * h];

            // Primary path: read CardBack directly from the single CardsSpritesheet!
            if (_atlas != null && _atlas.CardBack != null && _sheetPixels != null)
            {
                Color32 basePaper = (Color32)_atlas.CardPaperColor;
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = basePaper;

                BlitSprite(pixels, _atlas.CardBack, w * 0.5f, h * 0.5f, w, h, Color.white, false);

                Texture2D sheetBackTex = new Texture2D(w, h, TextureFormat.RGBA32, true);
                sheetBackTex.name = "CardBack_FromSpritesheet";
                sheetBackTex.wrapMode = TextureWrapMode.Clamp;
                sheetBackTex.filterMode = FilterMode.Trilinear;
                sheetBackTex.anisoLevel = 8;
                sheetBackTex.SetPixels32(pixels);
                sheetBackTex.Apply(true, false);
                return sheetBackTex;
            }

            // Fallback procedural pattern if CardBack sprite is unassigned
            Color32 cream = new Color32(236, 228, 212, 255);
            Color32 crimsonDark = new Color32(110, 18, 28, 255);
            Color32 crimsonMid = new Color32(142, 24, 36, 255);
            Color32 gold = new Color32(204, 162, 68, 255);
            Color32 goldDim = new Color32(158, 118, 46, 255);

            int cx = w / 2;
            int cy = h / 2;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int dx = Mathf.Min(x, w - 1 - x);
                    int dy = Mathf.Min(y, h - 1 - y);
                    int d = Mathf.Min(dx, dy);

                    Color32 col;
                    if (d < 22)
                    {
                        col = cream;
                    }
                    else if (d < 28)
                    {
                        col = gold;
                    }
                    else if (d < 36)
                    {
                        col = crimsonDark;
                    }
                    else if (d < 40)
                    {
                        col = goldDim;
                    }
                    else
                    {
                        // Ornate diamond crosshatch pattern
                        int p1 = (x + y) % 28;
                        int p2 = (x - y + 1000) % 28;
                        bool line = p1 < 2 || p2 < 2;
                        bool diamondCenter = (Mathf.Abs(p1 - 14) + Mathf.Abs(p2 - 14)) < 5;

                        col = line ? goldDim : (diamondCenter ? crimsonMid : crimsonDark);

                        // Center brass emblem
                        float nx = (x - cx) / 96f;
                        float ny = (y - cy) / 140f;
                        float manhattan = Mathf.Abs(nx) + Mathf.Abs(ny);
                        if (manhattan < 1.0f && manhattan > 0.88f)
                            col = gold;
                        else if (manhattan <= 0.88f && manhattan > 0.72f)
                            col = crimsonDark;
                        else if (manhattan <= 0.72f && manhattan > 0.62f)
                            col = goldDim;
                        else if (manhattan <= 0.25f)
                            col = gold;
                    }

                    pixels[y * w + x] = col;
                }
            }

            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
            tex.name = "CardBack_Procedural";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return tex;
        }

        public void Dispose()
        {
            foreach (var kv in _faceCache)
            {
                if (kv.Value != null)
                {
                    if (Application.isPlaying) Object.Destroy(kv.Value);
                    else Object.DestroyImmediate(kv.Value);
                }
            }
            _faceCache.Clear();

            if (_backTexture != null)
            {
                if (Application.isPlaying) Object.Destroy(_backTexture);
                else Object.DestroyImmediate(_backTexture);
                _backTexture = null;
            }
        }
    }
}
