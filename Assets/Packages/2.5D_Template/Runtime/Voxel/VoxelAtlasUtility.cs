using UnityEngine;

namespace Template25D.Voxel
{
    /// <summary>
    /// Maps voxel block faces to tiles in an 8x2 pixel-art atlas (16x16 px per tile -> 128x32 px)
    /// and generates the crisp procedural pixel-art atlas texture matching the HD-2D aesthetic.
    /// </summary>
    public static class VoxelAtlasUtility
    {
        public const int TilePixelSize = 16;
        public const int AtlasCols = 8;
        public const int AtlasRows = 2;
        public const int AtlasWidth = AtlasCols * TilePixelSize;  // 128
        public const int AtlasHeight = AtlasRows * TilePixelSize; // 32

        // Tile indices (row 0 = bottom row y=0..15, row 1 = top row y=16..31 in Unity Texture2D)
        public const int TileGrassTop = 0;
        public const int TileGrassSide = 1;
        public const int TileDirt = 2;
        public const int TileStoneCliff = 3;
        public const int TileStoneBrickTop = 4;
        public const int TileStoneBrickSide = 5;
        public const int TileCobblePath = 6;
        public const int TileWoodPlank = 7;
        public const int TileWater = 8;
        public const int TileMossyTop = 9;
        public const int TileMossySide = 10;

        public static int GetTileIndex(VoxelBlockType block, VoxelFace face)
        {
            switch (block)
            {
                case VoxelBlockType.Grass:
                    if (face == VoxelFace.Top) return TileGrassTop;
                    if (face == VoxelFace.Bottom) return TileDirt;
                    return TileGrassSide;

                case VoxelBlockType.Dirt:
                    return TileDirt;

                case VoxelBlockType.Stone:
                    return TileStoneCliff;

                case VoxelBlockType.StoneBrick:
                case VoxelBlockType.StoneStairLower:
                    return face == VoxelFace.Top ? TileStoneBrickTop : TileStoneBrickSide;

                case VoxelBlockType.CobblePath:
                    return face == VoxelFace.Top ? TileCobblePath : TileDirt;

                case VoxelBlockType.WoodPlank:
                    return TileWoodPlank;

                case VoxelBlockType.Water:
                    return TileWater;

                case VoxelBlockType.MossyCliff:
                    if (face == VoxelFace.Top) return TileMossyTop;
                    if (face == VoxelFace.Bottom) return TileStoneCliff;
                    return TileMossySide;

                default:
                    return TileDirt;
            }
        }

        public static Rect GetTileUVRect(int tileIndex)
        {
            int col = tileIndex % AtlasCols;
            int row = tileIndex / AtlasCols;

            float uStep = 1f / AtlasCols;
            float vStep = 1f / AtlasRows;

            // Half-texel inset margin prevents pixel bleeding across tile borders
            const float padU = 0.08f / AtlasWidth;
            const float padV = 0.08f / AtlasHeight;

            return new Rect(
                col * uStep + padU,
                row * vStep + padV,
                uStep - padU * 2f,
                vStep - padV * 2f
            );
        }

        public static Texture2D CreateProceduralAtlasTexture()
        {
            var tex = new Texture2D(AtlasWidth, AtlasHeight, TextureFormat.RGBA32, false)
            {
                name = "VoxelPixelAtlas_16PPU",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[AtlasWidth * AtlasHeight];

            PaintGrassTop(pixels, TileGrassTop);
            PaintGrassSide(pixels, TileGrassSide);
            PaintDirt(pixels, TileDirt);
            PaintStoneCliff(pixels, TileStoneCliff);
            PaintStoneBrickTop(pixels, TileStoneBrickTop);
            PaintStoneBrickSide(pixels, TileStoneBrickSide);
            PaintCobblePath(pixels, TileCobblePath);
            PaintWoodPlank(pixels, TileWoodPlank);
            PaintWater(pixels, TileWater);
            PaintMossyTop(pixels, TileMossyTop);
            PaintMossySide(pixels, TileMossySide);

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static void SetTilePixel(Color32[] buf, int tileIdx, int lx, int ly, Color32 c)
        {
            int col = tileIdx % AtlasCols;
            int row = tileIdx / AtlasCols;
            int gx = col * TilePixelSize + Mathf.Clamp(lx, 0, 15);
            int gy = row * TilePixelSize + Mathf.Clamp(ly, 0, 15);
            buf[gy * AtlasWidth + gx] = c;
        }

        private static uint Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }

        private static void PaintGrassTop(Color32[] buf, int tile)
        {
            Color32 baseG = new Color32(74, 128, 56, 255);
            Color32 darkG = new Color32(55, 102, 46, 255);
            Color32 midG = new Color32(92, 148, 64, 255);
            Color32 lightG = new Color32(118, 172, 74, 255);

            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    uint h = Hash(x, y, 11);
                    Color32 c = baseG;
                    if ((h % 7) == 0) c = darkG;
                    else if ((h % 5) == 0) c = midG;
                    else if ((h % 13) == 0) c = lightG;
                    // Crisp 2px blade tufts
                    if (((x + y * 3) % 11 == 0) && y < 15)
                        c = lightG;
                    SetTilePixel(buf, tile, x, y, c);
                }
            }
        }

        private static void PaintDirt(Color32[] buf, int tile)
        {
            Color32 baseD = new Color32(96, 66, 48, 255);
            Color32 darkD = new Color32(72, 48, 36, 255);
            Color32 warmD = new Color32(116, 82, 58, 255);
            Color32 pebble = new Color32(108, 104, 98, 255);

            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    uint h = Hash(x, y, 23);
                    Color32 c = baseD;
                    if ((h % 5) == 0) c = darkD;
                    else if ((h % 6) == 0) c = warmD;
                    else if ((h % 29) == 0) c = pebble;
                    SetTilePixel(buf, tile, x, y, c);
                }
            }
        }

        private static void PaintGrassSide(Color32[] buf, int tile)
        {
            PaintDirt(buf, tile);
            Color32 topG = new Color32(92, 148, 64, 255);
            Color32 midG = new Color32(70, 118, 50, 255);
            Color32 rimDark = new Color32(46, 32, 26, 255);

            int[] overhang = { 4, 5, 6, 4, 3, 5, 6, 5, 4, 3, 5, 6, 4, 5, 3, 4 };
            for (int x = 0; x < 16; x++)
            {
                int depth = overhang[x];
                for (int d = 0; d < depth; d++)
                {
                    int y = 15 - d;
                    Color32 c = (d == 0) ? topG : midG;
                    if ((Hash(x, y, 37) % 4) == 0)
                        c = new Color32(112, 166, 72, 255);
                    SetTilePixel(buf, tile, x, y, c);
                }
                int shadowY = 15 - depth;
                if (shadowY >= 0)
                    SetTilePixel(buf, tile, x, shadowY, rimDark);
            }
        }

        private static void PaintStoneCliff(Color32[] buf, int tile)
        {
            Color32 sMid = new Color32(88, 94, 110, 255);
            Color32 sDark = new Color32(58, 62, 78, 255);
            Color32 sDeep = new Color32(40, 44, 58, 255);
            Color32 sLight = new Color32(114, 122, 138, 255);

            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    uint h = Hash(x, y, 51);
                    Color32 c = sMid;
                    // Stratified rock cracks
                    bool crack = (y == 4 || y == 10) && ((x + y) % 5 != 0);
                    bool vCrack = ((x == 6 && y < 10 && y > 4) || (x == 12 && y >= 10));
                    if (crack || vCrack) c = sDeep;
                    else if (y == 5 || y == 11) c = sLight;
                    else if ((h % 5) == 0) c = sDark;
                    else if ((h % 8) == 0) c = sLight;
                    SetTilePixel(buf, tile, x, y, c);
                }
            }
        }

        private static void PaintStoneBrickTop(Color32[] buf, int tile)
        {
            Color32 mortar = new Color32(48, 50, 64, 255);
            Color32 slab = new Color32(112, 116, 132, 255);
            Color32 bevel = new Color32(140, 144, 160, 255);
            Color32 shade = new Color32(84, 88, 104, 255);

            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    int row = y / 8;
                    int offsetX = (x + row * 8) % 16;
                    bool isMortar = (y % 8 == 0) || (offsetX % 8 == 0);
                    Color32 c = slab;
                    if (isMortar) c = mortar;
                    else if (y % 8 == 7 || offsetX % 8 == 1) c = bevel;
                    else if (y % 8 == 1 || offsetX % 8 == 7) c = shade;
                    else if ((Hash(x, y, 71) % 7) == 0) c = shade;
                    SetTilePixel(buf, tile, x, y, c);
                }
            }
        }

        private static void PaintStoneBrickSide(Color32[] buf, int tile)
        {
            Color32 mortar = new Color32(42, 44, 58, 255);
            Color32 brick = new Color32(98, 102, 118, 255);
            Color32 hi = new Color32(128, 132, 148, 255);
            Color32 lo = new Color32(72, 76, 92, 255);

            for (int y = 0; y < 16; y++)
            {
                int row = y / 4;
                for (int x = 0; x < 16; x++)
                {
                    int ox = (x + (row % 2) * 4) % 16;
                    bool isMortar = (y % 4 == 0) || (ox % 8 == 0);
                    Color32 c = brick;
                    if (isMortar) c = mortar;
                    else if (y % 4 == 3) c = hi;
                    else if (y % 4 == 1) c = lo;
                    SetTilePixel(buf, tile, x, y, c);
                }
            }
        }

        private static void PaintCobblePath(Color32[] buf, int tile)
        {
            Color32 soil = new Color32(106, 78, 56, 255);
            Color32 stoneA = new Color32(148, 124, 96, 255);
            Color32 stoneB = new Color32(132, 110, 86, 255);
            Color32 hi = new Color32(168, 144, 114, 255);

            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    int gx = (x + (y / 4) * 2) % 4;
                    int gy = y % 4;
                    Color32 c;
                    if (gx == 0 || gy == 0)
                        c = soil;
                    else if (gy == 3 && gx == 2)
                        c = hi;
                    else
                        c = ((Hash(x / 4, y / 4, 89) % 2) == 0) ? stoneA : stoneB;
                    SetTilePixel(buf, tile, x, y, c);
                }
            }
        }

        private static void PaintWoodPlank(Color32[] buf, int tile)
        {
            Color32 seam = new Color32(58, 36, 24, 255);
            Color32 wood = new Color32(132, 88, 54, 255);
            Color32 grain = new Color32(112, 72, 44, 255);
            Color32 hi = new Color32(152, 106, 68, 255);

            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    Color32 c = wood;
                    if (y % 4 == 0) c = seam;
                    else if (y % 4 == 3) c = hi;
                    else if ((Hash(x, y, 101) % 4) == 0) c = grain;
                    SetTilePixel(buf, tile, x, y, c);
                }
            }
        }

        private static void PaintWater(Color32[] buf, int tile)
        {
            Color32 deep = new Color32(36, 78, 116, 255);
            Color32 mid = new Color32(48, 98, 138, 255);
            Color32 foam = new Color32(104, 164, 196, 255);

            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    Color32 c = ((x + y) % 3 == 0) ? mid : deep;
                    if ((y == 3 && x >= 2 && x <= 6) || (y == 11 && x >= 9 && x <= 13))
                        c = foam;
                    SetTilePixel(buf, tile, x, y, c);
                }
            }
        }

        private static void PaintMossyTop(Color32[] buf, int tile)
        {
            PaintGrassTop(buf, tile);
            Color32 deepMoss = new Color32(44, 86, 48, 255);
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                    if ((Hash(x, y, 131) % 3) == 0)
                        SetTilePixel(buf, tile, x, y, deepMoss);
        }

        private static void PaintMossySide(Color32[] buf, int tile)
        {
            PaintStoneCliff(buf, tile);
            Color32 moss = new Color32(58, 106, 52, 255);
            Color32 mossHi = new Color32(78, 132, 62, 255);
            int[] drape = { 3, 4, 2, 3, 5, 4, 2, 3, 4, 5, 3, 2, 4, 3, 2, 3 };
            for (int x = 0; x < 16; x++)
            {
                for (int d = 0; d < drape[x]; d++)
                    SetTilePixel(buf, tile, x, 15 - d, d == 0 ? mossHi : moss);
            }
        }
    }
}
