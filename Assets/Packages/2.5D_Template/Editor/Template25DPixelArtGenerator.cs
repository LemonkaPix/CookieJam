using UnityEngine;

namespace Template25D.Editor
{
    /// <summary>
    /// Generates crisp, outlined 16-PPU pixel-art environment textures (Pine Tree, Oak Tree,
    /// Berry Bush, Grass Tuft, Stone Torch Brazier, and 4x4 Pixel Particle) styled after HD-2D games.
    /// </summary>
    public static class Template25DPixelArtGenerator
    {
        private static uint Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }

        private static void ApplyDarkPixelOutline(Color32[] px, int w, int h, Color32 outlineColor)
        {
            var copy = (Color32[])px.Clone();
            int[] dx = { -1, 1, 0, 0 };
            int[] dy = { 0, 0, -1, 1 };

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (copy[y * w + x].a > 0)
                        continue;

                    // Keep bottom row clean at y=0 if touching ground
                    bool touchesSolid = false;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + dx[d];
                        int ny = y + dy[d];
                        if (nx >= 0 && nx < w && ny >= 0 && ny < h && copy[ny * w + nx].a > 0)
                        {
                            touchesSolid = true;
                            break;
                        }
                    }

                    if (touchesSolid)
                        px[y * w + x] = outlineColor;
                }
            }
        }

        public static Texture2D CreatePineTreeTexture()
        {
            const int w = 48;
            const int h = 76;
            var px = new Color32[w * h];

            Color32 trunkDark = new Color32(58, 36, 28, 255);
            Color32 trunkMid = new Color32(88, 56, 40, 255);
            Color32 trunkHi = new Color32(114, 74, 50, 255);

            // Trunk (y = 0..16)
            for (int y = 0; y < 18; y++)
            {
                int halfW = y < 3 ? 4 : 3;
                for (int x = w / 2 - halfW; x <= w / 2 + halfW; x++)
                {
                    Color32 c = trunkMid;
                    if (x <= w / 2 - halfW + 1) c = trunkDark;
                    else if (x == w / 2 + halfW - 1 && (y % 3 != 0)) c = trunkHi;
                    px[y * w + x] = c;
                }
            }

            // 4 layered evergreen tiers (rich cool shadows -> sunlit olive-green tips)
            Color32 pineDeep = new Color32(26, 52, 54, 255);
            Color32 pineShadow = new Color32(36, 76, 62, 255);
            Color32 pineMid = new Color32(54, 108, 66, 255);
            Color32 pineLight = new Color32(82, 144, 72, 255);
            Color32 pineTip = new Color32(116, 176, 82, 255);

            int[] tierBaseY = { 11, 25, 40, 54 };
            int[] tierHeight = { 21, 20, 18, 19 };
            int[] tierMaxHalfW = { 19, 16, 12, 8 };

            for (int t = 0; t < 4; t++)
            {
                int by = tierBaseY[t];
                int th = tierHeight[t];
                int maxHW = tierMaxHalfW[t];

                for (int ly = 0; ly < th; ly++)
                {
                    int y = by + ly;
                    if (y >= h - 1) continue;

                    float progress = (float)ly / Mathf.Max(1, th - 1);
                    int hw = Mathf.RoundToInt(Mathf.Lerp(maxHW, 1.5f, progress));

                    for (int dx = -hw; dx <= hw; dx++)
                    {
                        int x = w / 2 + dx;
                        if (x <= 1 || x >= w - 2) continue;

                        // Scalloped hanging pine boughs along bottom of each tier
                        int scallop = Mathf.Abs(dx) % 5;
                        if (ly == 0 && (scallop == 0 || scallop == 4)) continue;
                        if (ly == 1 && scallop == 0) continue;

                        float nx = (float)dx / Mathf.Max(1, hw);
                        uint hsh = Hash(x, y, 401 + t * 17);

                        // Lighting from top-right + layered bough depth
                        float shade = progress * 0.55f + nx * 0.30f + ((hsh % 7) - 3) * 0.04f;
                        if (ly <= 2) shade -= 0.28f; // dark under-bough shadow

                        Color32 col;
                        if (shade < -0.08f) col = pineDeep;
                        else if (shade < 0.14f) col = pineShadow;
                        else if (shade < 0.38f) col = pineMid;
                        else if (shade < 0.62f) col = pineLight;
                        else col = pineTip;

                        px[y * w + x] = col;
                    }
                }
            }

            ApplyDarkPixelOutline(px, w, h, new Color32(18, 24, 32, 255));

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        public static Texture2D CreateOakTreeTexture()
        {
            const int w = 64;
            const int h = 80;
            var px = new Color32[w * h];

            Color32 barkDark = new Color32(62, 40, 30, 255);
            Color32 barkMid = new Color32(96, 62, 44, 255);
            Color32 barkLight = new Color32(126, 86, 56, 255);

            // Gnarled trunk & roots (y = 0..28)
            for (int y = 0; y < 29; y++)
            {
                int sway = Mathf.RoundToInt(Mathf.Sin(y * 0.16f) * 1.6f);
                int hw = y < 3 ? 6 : (y < 7 ? 5 : 4);
                for (int dx = -hw; dx <= hw; dx++)
                {
                    int x = w / 2 + sway + dx;
                    Color32 c = barkMid;
                    if (dx <= -hw + 1) c = barkDark;
                    else if (dx >= hw - 1) c = barkLight;
                    else if ((Hash(x, y, 19) % 5) == 0) c = barkDark;
                    px[y * w + x] = c;
                }
            }

            // Clustered foliage puffs (classic 16-bit RPG / HD-2D leaf domes)
            Vector3[] puffs =
            {
                new Vector3(32, 42, 17),
                new Vector3(20, 44, 13),
                new Vector3(44, 44, 13),
                new Vector3(24, 56, 13),
                new Vector3(40, 56, 13),
                new Vector3(32, 62, 14)
            };

            Color32 leafDeep = new Color32(32, 62, 48, 255);
            Color32 leafDark = new Color32(48, 92, 54, 255);
            Color32 leafMid = new Color32(74, 132, 60, 255);
            Color32 leafLight = new Color32(108, 168, 68, 255);
            Color32 leafGold = new Color32(146, 198, 78, 255);

            for (int i = 0; i < puffs.Length; i++)
            {
                float cx = puffs[i].x;
                float cy = puffs[i].y;
                float r = puffs[i].z;

                int minY = Mathf.Max(18, Mathf.FloorToInt(cy - r - 1));
                int maxY = Mathf.Min(h - 2, Mathf.CeilToInt(cy + r + 1));
                int minX = Mathf.Max(2, Mathf.FloorToInt(cx - r - 1));
                int maxX = Mathf.Min(w - 3, Mathf.CeilToInt(cx + r + 1));

                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        float dx = (x - cx) / r;
                        float dy = (y - cy) / (r * 0.92f);
                        float d2 = dx * dx + dy * dy;
                        float jitter = ((Hash(x / 2, y / 2, 503 + i * 29) % 9) - 4) * 0.035f;
                        if (d2 + jitter > 1.0f) continue;

                        float lightVal = dy * 0.55f + dx * 0.30f + ((y - 24f) / 52f) * 0.35f;
                        lightVal += ((Hash(x, y, 709 + i) % 7) - 3) * 0.04f;

                        Color32 c;
                        if (lightVal < -0.22f) c = leafDeep;
                        else if (lightVal < 0.04f) c = leafDark;
                        else if (lightVal < 0.32f) c = leafMid;
                        else if (lightVal < 0.58f) c = leafLight;
                        else c = leafGold;

                        px[y * w + x] = c;
                    }
                }
            }

            ApplyDarkPixelOutline(px, w, h, new Color32(20, 26, 30, 255));

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        public static Texture2D CreateBerryBushTexture()
        {
            const int w = 32;
            const int h = 26;
            var px = new Color32[w * h];

            Vector3[] lobes =
            {
                new Vector3(16, 11, 10.5f),
                new Vector3(9, 9, 7.5f),
                new Vector3(23, 9, 7.5f),
                new Vector3(16, 15, 8.5f)
            };

            Color32 deep = new Color32(30, 62, 46, 255);
            Color32 dark = new Color32(48, 96, 52, 255);
            Color32 mid = new Color32(76, 138, 60, 255);
            Color32 hi = new Color32(114, 176, 72, 255);

            for (int i = 0; i < lobes.Length; i++)
            {
                float cx = lobes[i].x;
                float cy = lobes[i].y;
                float r = lobes[i].z;

                for (int y = 1; y < h - 2; y++)
                {
                    for (int x = 2; x < w - 2; x++)
                    {
                        float dx = (x - cx) / r;
                        float dy = (y - cy) / (r * 0.85f);
                        float jitter = ((Hash(x, y, 811 + i) % 7) - 3) * 0.04f;
                        if (dx * dx + dy * dy + jitter > 1.0f) continue;

                        float shade = dy * 0.55f + dx * 0.25f + (y / (float)h) * 0.25f;
                        Color32 c = shade < -0.15f ? deep : (shade < 0.15f ? dark : (shade < 0.45f ? mid : hi));
                        px[y * w + x] = c;
                    }
                }
            }

            // Bright pixel berries for crisp visual pop
            Vector2Int[] berries =
            {
                new Vector2Int(10, 11), new Vector2Int(15, 16),
                new Vector2Int(21, 12), new Vector2Int(13, 8), new Vector2Int(19, 7)
            };
            Color32 berryRed = new Color32(216, 62, 72, 255);
            Color32 berryHi = new Color32(252, 132, 124, 255);
            foreach (var b in berries)
            {
                px[b.y * w + b.x] = berryRed;
                px[b.y * w + (b.x + 1)] = berryRed;
                px[(b.y + 1) * w + b.x] = berryHi;
                px[(b.y + 1) * w + (b.x + 1)] = berryRed;
            }

            ApplyDarkPixelOutline(px, w, h, new Color32(18, 26, 28, 255));

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        public static Texture2D CreateGrassTuftTexture()
        {
            const int w = 20;
            const int h = 16;
            var px = new Color32[w * h];

            Color32 baseG = new Color32(46, 92, 48, 255);
            Color32 midG = new Color32(78, 140, 58, 255);
            Color32 tipG = new Color32(128, 188, 76, 255);

            int[] bladeX = { 4, 7, 10, 12, 15 };
            int[] bladeH = { 8, 11, 13, 10, 8 };
            int[] bladeBend = { -2, -1, 0, 1, 2 };

            for (int b = 0; b < bladeX.Length; b++)
            {
                int bx = bladeX[b];
                int bh = bladeH[b];
                int bend = bladeBend[b];

                for (int y = 0; y < bh; y++)
                {
                    float t = y / (float)Mathf.Max(1, bh - 1);
                    int x = Mathf.Clamp(bx + Mathf.RoundToInt(t * t * bend), 1, w - 2);
                    Color32 col = t < 0.35f ? baseG : (t < 0.75f ? midG : tipG);
                    px[y * w + x] = col;
                    if (y < bh - 2)
                        px[y * w + Mathf.Clamp(x + 1, 1, w - 2)] = (t < 0.5f) ? baseG : midG;
                }
            }

            // Tiny warm wildflower dot on one blade
            px[10 * w + 7] = new Color32(248, 216, 112, 255);

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        public static Texture2D CreateStoneTorchTexture()
        {
            const int w = 20;
            const int h = 36;
            var px = new Color32[w * h];

            Color32 stDark = new Color32(58, 60, 76, 255);
            Color32 stMid = new Color32(96, 100, 118, 255);
            Color32 stHi = new Color32(138, 142, 160, 255);
            Color32 warmRim = new Color32(176, 132, 96, 255);

            // Carved stone pedestal & brazier bowl (y = 0..21)
            for (int y = 0; y <= 21; y++)
            {
                int hw = 3;
                if (y <= 2) hw = 5;       // stone base plinth
                else if (y == 3) hw = 4;
                else if (y >= 17 && y <= 19) hw = 5; // carved bowl rim
                else if (y >= 20) hw = 4;

                for (int dx = -hw; dx <= hw; dx++)
                {
                    int x = w / 2 + dx;
                    Color32 c = stMid;
                    if (dx <= -hw + 1) c = stDark;
                    else if (dx >= hw - 1) c = stHi;
                    if (y >= 18) c = (dx < 0) ? stMid : warmRim;
                    if (y == 10 || y == 17) c = stDark;
                    px[y * w + x] = c;
                }
            }

            ApplyDarkPixelOutline(px, w, h, new Color32(22, 22, 32, 255));

            // Glowing pixel flame crest above bowl (y = 21..32, un-outlined so it glows cleanly!)
            Color32 flameOuter = new Color32(245, 112, 32, 255);
            Color32 flameMid = new Color32(255, 184, 56, 255);
            Color32 flameCore = new Color32(255, 244, 178, 255);

            for (int y = 21; y <= 32; y++)
            {
                float t = (y - 21f) / 11f;
                int hw = Mathf.RoundToInt(Mathf.Lerp(4f, 0.4f, t));
                int flickerShift = (y == 29 || y == 30) ? 1 : 0;
                for (int dx = -hw; dx <= hw; dx++)
                {
                    int x = w / 2 + dx + flickerShift;
                    float radial = Mathf.Abs(dx) / Mathf.Max(1f, hw);
                    Color32 c = (radial < 0.38f && t < 0.65f)
                        ? flameCore
                        : (radial < 0.72f && t < 0.85f ? flameMid : flameOuter);
                    px[y * w + x] = c;
                }
            }

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        public static Texture2D CreatePixelParticleTexture()
        {
            const int size = 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++)
                px[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }
    }
}
