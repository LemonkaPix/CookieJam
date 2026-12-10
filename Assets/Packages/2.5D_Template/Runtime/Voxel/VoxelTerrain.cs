using System;
using System.Collections.Generic;
using UnityEngine;

namespace Template25D.Voxel
{
    /// <summary>
    /// 3D Voxel Terrain component for HD-2D / 2.5D worlds.
    /// Generates culled voxel meshes with 4-neighbor corner Ambient Occlusion,
    /// half-height stone stairs (0.5u), crisp 16-PPU pixel-art UVs, and a synchronized MeshCollider.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
    public class VoxelTerrain : MonoBehaviour
    {
        [Header("Grid Dimensions (1 Voxel = 1m = 16px)")]
        [Min(4)] public int sizeX = 34;
        [Min(2)] public int sizeY = 8;
        [Min(4)] public int sizeZ = 34;
        [Min(0.25f)] public float voxelSize = 1.0f;

        [Header("Generation Settings")]
        public int generationSeed = 42;

        [SerializeField, HideInInspector]
        private byte[] serializedVoxels;

        private Mesh _renderMesh;
        private Mesh _colliderMesh;

        private static readonly float[] AoCurve = { 1.0f, 0.78f, 0.58f, 0.40f };

        public bool HasValidGrid =>
            serializedVoxels != null && serializedVoxels.Length == sizeX * sizeY * sizeZ;

        private void OnEnable()
        {
            if (!HasValidGrid)
            {
                GenerateShowcaseValley(generationSeed);
            }
            else
            {
                RebuildMesh();
            }
        }

        public void EnsureAllocated()
        {
            int total = sizeX * sizeY * sizeZ;
            if (serializedVoxels == null || serializedVoxels.Length != total)
            {
                serializedVoxels = new byte[total];
            }
        }

        private int ToIndex(int x, int y, int z) => x + sizeX * (z + sizeZ * y);

        public bool IsInBounds(int x, int y, int z) =>
            x >= 0 && x < sizeX && y >= 0 && y < sizeY && z >= 0 && z < sizeZ;

        public VoxelBlockType GetVoxel(int x, int y, int z)
        {
            if (!IsInBounds(x, y, z) || !HasValidGrid)
                return VoxelBlockType.Air;
            return (VoxelBlockType)serializedVoxels[ToIndex(x, y, z)];
        }

        public void SetVoxel(int x, int y, int z, VoxelBlockType block, bool rebuildImmediate = true)
        {
            EnsureAllocated();
            if (!IsInBounds(x, y, z))
                return;
            serializedVoxels[ToIndex(x, y, z)] = (byte)block;
            if (rebuildImmediate)
                RebuildMesh();
        }

        /// <summary>
        /// Returns the world-space Y coordinate of the highest walkable/solid voxel surface at grid (x, z).
        /// </summary>
        public float GetSurfaceWorldY(int x, int z, out VoxelBlockType surfaceBlock)
        {
            surfaceBlock = VoxelBlockType.Air;
            if (x < 0 || x >= sizeX || z < 0 || z >= sizeZ || !HasValidGrid)
                return transform.position.y;

            for (int y = sizeY - 1; y >= 0; y--)
            {
                VoxelBlockType b = GetVoxel(x, y, z);
                if (!VoxelBlockInfo.IsEmpty(b))
                {
                    surfaceBlock = b;
                    float localY = (y + VoxelBlockInfo.GetHeight(b)) * voxelSize;
                    return transform.position.y + localY;
                }
            }
            return transform.position.y;
        }

        public Vector3 GetCellCenterWorld(int x, int z, float extraYOffset = 0f)
        {
            float surfaceY = GetSurfaceWorldY(x, z, out _);
            return new Vector3(
                transform.position.x + (x + 0.5f) * voxelSize,
                surfaceY + extraYOffset,
                transform.position.z + (z + 0.5f) * voxelSize
            );
        }

        public Vector3Int WorldToGrid(Vector3 worldPos)
        {
            Vector3 local = (worldPos - transform.position) / voxelSize;
            return new Vector3Int(
                Mathf.FloorToInt(local.x),
                Mathf.FloorToInt(local.y),
                Mathf.FloorToInt(local.z)
            );
        }

        /// <summary>
        /// Generates a rich multi-level HD-2D voxel valley with:
        /// - Sunken stream/pond basin (Y=1),
        /// - Central meadow clearing & winding cobble path (Y=2),
        /// - Carved stone staircase (Y=2.5 -> Y=3) leading to an upper shrine plateau (Y=3),
        /// - Western & northern tiered cliff ridges & stepped outcrops (Y=4..6).
        /// </summary>
        public void GenerateShowcaseValley(int seed)
        {
            generationSeed = seed;
            EnsureAllocated();
            Array.Clear(serializedVoxels, 0, serializedVoxels.Length);

            float centerX = sizeX * 0.5f;
            float centerZ = sizeZ * 0.45f;
            float seedOffset = (seed % 997) * 0.17f;

            for (int z = 0; z < sizeZ; z++)
            {
                for (int x = 0; x < sizeX; x++)
                {
                    // Base meadow level is 2 blocks high (surface Y = 2.0)
                    int topHeight = 2;
                    VoxelBlockType capBlock = VoxelBlockType.Grass;

                    // Northern upper shrine plateau (z >= 19) at height 3 (surface Y = 3.0)
                    float northWave = Mathf.PerlinNoise((x + seedOffset) * 0.14f, (z + seedOffset) * 0.14f) * 2.2f;
                    if (z >= 19 + Mathf.RoundToInt(northWave - 1f))
                    {
                        topHeight = 3;
                    }

                    // High rocky cliff ridge framing back & side borders (Y = 4..5)
                    float edgeDistNorth = (sizeZ - 1) - z;
                    float edgeDistWest = x;
                    float edgeDistEast = (sizeX - 1) - x;
                    float ridgeNoise = Mathf.PerlinNoise((x + 31f + seedOffset) * 0.18f, (z + 17f + seedOffset) * 0.18f);

                    if (edgeDistNorth < 4 + ridgeNoise * 2.5f)
                    {
                        topHeight = Mathf.Max(topHeight, edgeDistNorth < 2 ? 5 : 4);
                        capBlock = VoxelBlockType.MossyCliff;
                    }
                    if (edgeDistWest < 4 + ridgeNoise * 3.0f && z > 5)
                    {
                        topHeight = Mathf.Max(topHeight, edgeDistWest < 2 ? 5 : (z > 16 ? 4 : 3));
                        capBlock = topHeight >= 4 ? VoxelBlockType.MossyCliff : VoxelBlockType.Grass;
                    }
                    if (edgeDistEast < 3.5f + ridgeNoise * 2.5f && z > 8)
                    {
                        topHeight = Mathf.Max(topHeight, edgeDistEast < 2 ? 4 : 3);
                        capBlock = topHeight >= 4 ? VoxelBlockType.MossyCliff : VoxelBlockType.Grass;
                    }

                    // Raised grassy & mossy voxel terraces closer to the clearing so multi-tier 3D voxel verticality is prominent
                    float hillDistWest = Vector2.Distance(new Vector2(x, z), new Vector2(centerX - 6.5f, centerZ + 0.5f));
                    if (hillDistWest < 3.8f)
                    {
                        topHeight = Mathf.Max(topHeight, hillDistWest < 1.9f ? 4 : 3);
                        if (topHeight >= 4) capBlock = VoxelBlockType.MossyCliff;
                    }

                    float hillDistEast = Vector2.Distance(new Vector2(x, z), new Vector2(centerX + 6.8f, centerZ + 2.5f));
                    if (hillDistEast < 3.2f)
                    {
                        topHeight = Mathf.Max(topHeight, hillDistEast < 1.6f ? 4 : 3);
                        if (topHeight >= 4) capBlock = VoxelBlockType.MossyCliff;
                    }

                    // Sunken stream / forest pond basin in South-East corner
                    float pondDist = Vector2.Distance(new Vector2(x, z), new Vector2(centerX + 7.5f, centerZ - 4.5f));
                    bool isWaterColumn = false;
                    if (pondDist < 4.2f + (ridgeNoise - 0.5f) * 1.4f && topHeight <= 2)
                    {
                        topHeight = 1;
                        isWaterColumn = pondDist < 3.2f;
                    }

                    // Fill column from y=0 up to topHeight - 1
                    for (int y = 0; y < topHeight; y++)
                    {
                        VoxelBlockType b;
                        if (y == topHeight - 1)
                        {
                            b = isWaterColumn ? VoxelBlockType.Dirt : capBlock;
                        }
                        else if (topHeight >= 4 && y >= 1)
                        {
                            b = VoxelBlockType.Stone;
                        }
                        else
                        {
                            b = (y == 0) ? VoxelBlockType.Stone : VoxelBlockType.Dirt;
                        }
                        serializedVoxels[ToIndex(x, y, z)] = (byte)b;
                    }

                    if (isWaterColumn && topHeight < sizeY)
                    {
                        serializedVoxels[ToIndex(x, topHeight, z)] = (byte)VoxelBlockType.Water;
                    }
                }
            }

            // Carve central monumental stone staircase connecting Y=2 clearing to Y=3 northern plateau
            int stairCenterX = sizeX / 2;
            int stairZ = 18;
            for (int dx = -2; dx <= 2; dx++)
            {
                int sx = stairCenterX + dx;
                if (sx < 2 || sx >= sizeX - 2) continue;

                // Ensure clean approach at z = stairZ - 1 (height 2 cobble/stone)
                ClearAbove(sx, 2, stairZ - 1);
                SetRaw(sx, 1, stairZ - 1, VoxelBlockType.StoneBrick);

                // Half-step at z = stairZ (Y = 2.0 base + 0.5 stair slab = 2.5m!)
                ClearAbove(sx, 3, stairZ);
                SetRaw(sx, 0, stairZ, VoxelBlockType.Stone);
                SetRaw(sx, 1, stairZ, VoxelBlockType.StoneBrick);
                if (dx == -2 || dx == 2)
                {
                    // Stone balustrade walls flanking stairs (Y = 3.0)
                    SetRaw(sx, 2, stairZ, VoxelBlockType.StoneBrick);
                }
                else
                {
                    SetRaw(sx, 2, stairZ, VoxelBlockType.StoneStairLower);
                }

                // Upper landing at z = stairZ + 1..stairZ + 3 (Y = 3.0)
                for (int lz = stairZ + 1; lz <= stairZ + 3; lz++)
                {
                    if (lz >= sizeZ - 3) continue;
                    ClearAbove(sx, 3, lz);
                    SetRaw(sx, 0, lz, VoxelBlockType.Stone);
                    SetRaw(sx, 1, lz, VoxelBlockType.Stone);
                    SetRaw(sx, 2, lz, Mathf.Abs(dx) <= 1 ? VoxelBlockType.StoneBrick : VoxelBlockType.Grass);
                }
            }

            // Carve secondary western stepped stone climb (Y=2 -> Y=2.5 -> Y=3 -> Y=3.5 -> Y=4)
            int westStairZ = 14;
            MakeStepColumn(10, westStairZ, 2, false);
            MakeStepColumn(9, westStairZ, 2, true);   // 2.5
            MakeStepColumn(8, westStairZ, 3, false);  // 3.0
            MakeStepColumn(7, westStairZ, 3, true);   // 3.5
            MakeStepColumn(6, westStairZ, 4, false);  // 4.0

            // Paint a winding cobblestone trail across the Y=2 clearing up to the staircase
            for (int z = 5; z <= stairZ - 2; z++)
            {
                float curve = Mathf.Sin((z - 5) * 0.35f) * 2.2f;
                int px = Mathf.RoundToInt(stairCenterX + curve);
                for (int w = -1; w <= 0; w++)
                {
                    int cx = px + w;
                    if (cx > 2 && cx < sizeX - 2 && GetVoxel(cx, 2, z) == VoxelBlockType.Air && GetVoxel(cx, 1, z) == VoxelBlockType.Grass)
                    {
                        SetRaw(cx, 1, z, VoxelBlockType.CobblePath);
                    }
                }
            }

            // Wooden footbridge spanning part of the south-east pond
            int bridgeZ = Mathf.Clamp(Mathf.RoundToInt(centerZ - 4.5f), 4, sizeZ - 5);
            for (int bx = stairCenterX + 4; bx <= stairCenterX + 10; bx++)
            {
                if (bx >= sizeX - 2) continue;
                if (GetVoxel(bx, 1, bridgeZ) == VoxelBlockType.Water)
                {
                    SetRaw(bx, 1, bridgeZ, VoxelBlockType.WoodPlank);
                }
            }

            RebuildMesh();
        }

        private void MakeStepColumn(int x, int z, int fullBlocks, bool addHalfStep)
        {
            if (!IsInBounds(x, 0, z)) return;
            ClearAbove(x, 0, z);
            for (int y = 0; y < fullBlocks && y < sizeY; y++)
            {
                SetRaw(x, y, z, y == fullBlocks - 1 ? VoxelBlockType.StoneBrick : VoxelBlockType.Stone);
            }
            if (addHalfStep && fullBlocks < sizeY)
            {
                SetRaw(x, fullBlocks, z, VoxelBlockType.StoneStairLower);
            }
        }

        private void ClearAbove(int x, int fromY, int z)
        {
            for (int y = fromY; y < sizeY; y++)
                SetRaw(x, y, z, VoxelBlockType.Air);
        }

        private void SetRaw(int x, int y, int z, VoxelBlockType b)
        {
            if (IsInBounds(x, y, z))
                serializedVoxels[ToIndex(x, y, z)] = (byte)b;
        }

        public void RebuildMesh()
        {
            if (!HasValidGrid)
                return;

            var verts = new List<Vector3>(8192);
            var norms = new List<Vector3>(8192);
            var uvs = new List<Vector2>(8192);
            var cols = new List<Color>(8192);
            var tris = new List<int>(12288);

            var colVerts = new List<Vector3>(8192);
            var colTris = new List<int>(12288);

            for (int y = 0; y < sizeY; y++)
            {
                for (int z = 0; z < sizeZ; z++)
                {
                    for (int x = 0; x < sizeX; x++)
                    {
                        VoxelBlockType block = GetVoxel(x, y, z);
                        if (VoxelBlockInfo.IsEmpty(block))
                            continue;

                        float h = VoxelBlockInfo.GetHeight(block);
                        bool solidCol = VoxelBlockInfo.IsSolidCollider(block);

                        // Subtle per-voxel tint so large surfaces look organic while keeping crisp pixel art
                        float hashJitter = (((x * 73856093) ^ (z * 19349663) ^ (y * 83492791)) & 15) / 15f;
                        float brightness = Mathf.Lerp(0.95f, 1.04f, hashJitter) * Mathf.Lerp(0.92f, 1.06f, (float)y / Mathf.Max(1, sizeY - 1));
                        Color baseTint = new Color(brightness, brightness, brightness, 1f);

                        // TOP FACE (+Y)
                        VoxelBlockType above = GetVoxel(x, y + 1, z);
                        if (h < 0.999f || VoxelBlockInfo.IsEmpty(above) || (above == VoxelBlockType.Water && block != VoxelBlockType.Water))
                        {
                            int aoLayerY = (h < 0.999f) ? y : y + 1;
                            float ao00 = EvalTopCornerAO(x, aoLayerY, z, -1, -1);
                            float ao01 = EvalTopCornerAO(x, aoLayerY, z, -1, +1);
                            float ao11 = EvalTopCornerAO(x, aoLayerY, z, +1, +1);
                            float ao10 = EvalTopCornerAO(x, aoLayerY, z, +1, -1);

                            Vector3 v0 = new Vector3(x, y + h, z) * voxelSize;
                            Vector3 v1 = new Vector3(x, y + h, z + 1) * voxelSize;
                            Vector3 v2 = new Vector3(x + 1, y + h, z + 1) * voxelSize;
                            Vector3 v3 = new Vector3(x + 1, y + h, z) * voxelSize;

                            Rect uvRect = VoxelAtlasUtility.GetTileUVRect(VoxelAtlasUtility.GetTileIndex(block, VoxelFace.Top));
                            EmitQuad(verts, norms, uvs, cols, tris, v0, v1, v2, v3, Vector3.up, uvRect, baseTint, ao00, ao01, ao11, ao10);
                            if (solidCol) EmitColliderQuad(colVerts, colTris, v0, v1, v2, v3);
                        }

                        // BOTTOM FACE (-Y)
                        if (y > 0 && VoxelBlockInfo.IsEmpty(GetVoxel(x, y - 1, z)))
                        {
                            Vector3 v0 = new Vector3(x, y, z + 1) * voxelSize;
                            Vector3 v1 = new Vector3(x, y, z) * voxelSize;
                            Vector3 v2 = new Vector3(x + 1, y, z) * voxelSize;
                            Vector3 v3 = new Vector3(x + 1, y, z + 1) * voxelSize;

                            Rect uvRect = VoxelAtlasUtility.GetTileUVRect(VoxelAtlasUtility.GetTileIndex(block, VoxelFace.Bottom));
                            EmitQuad(verts, norms, uvs, cols, tris, v0, v1, v2, v3, Vector3.down, uvRect, baseTint, 0.8f, 0.8f, 0.8f, 0.8f);
                            if (solidCol) EmitColliderQuad(colVerts, colTris, v0, v1, v2, v3);
                        }

                        // SOUTH FACE (-Z, facing camera!)
                        EmitSideIfVisible(x, y, z, 0, -1, h, block, VoxelFace.South, baseTint, solidCol,
                            verts, norms, uvs, cols, tris, colVerts, colTris);

                        // NORTH FACE (+Z)
                        EmitSideIfVisible(x, y, z, 0, +1, h, block, VoxelFace.North, baseTint, solidCol,
                            verts, norms, uvs, cols, tris, colVerts, colTris);

                        // EAST FACE (+X)
                        EmitSideIfVisible(x, y, z, +1, 0, h, block, VoxelFace.East, baseTint, solidCol,
                            verts, norms, uvs, cols, tris, colVerts, colTris);

                        // WEST FACE (-X)
                        EmitSideIfVisible(x, y, z, -1, 0, h, block, VoxelFace.West, baseTint, solidCol,
                            verts, norms, uvs, cols, tris, colVerts, colTris);
                    }
                }
            }

            if (_renderMesh == null)
            {
                _renderMesh = new Mesh { name = "VoxelTerrain_RenderMesh" };
                _renderMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }
            else
            {
                _renderMesh.Clear();
            }

            _renderMesh.SetVertices(verts);
            _renderMesh.SetNormals(norms);
            _renderMesh.SetUVs(0, uvs);
            _renderMesh.SetColors(cols);
            _renderMesh.SetTriangles(tris, 0);
            _renderMesh.RecalculateBounds();

            var mf = GetComponent<MeshFilter>();
            mf.sharedMesh = _renderMesh;

            if (_colliderMesh == null)
            {
                _colliderMesh = new Mesh { name = "VoxelTerrain_ColliderMesh" };
                _colliderMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }
            else
            {
                _colliderMesh.Clear();
            }

            _colliderMesh.SetVertices(colVerts);
            _colliderMesh.SetTriangles(colTris, 0);
            _colliderMesh.RecalculateBounds();

            var mc = GetComponent<MeshCollider>();
            mc.sharedMesh = null;
            mc.sharedMesh = _colliderMesh;
        }

        private void EmitSideIfVisible(
            int x, int y, int z, int dx, int dz, float h, VoxelBlockType block, VoxelFace face,
            Color baseTint, bool solidCol,
            List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<Color> cols, List<int> tris,
            List<Vector3> colVerts, List<int> colTris)
        {
            int nx = x + dx;
            int nz = z + dz;
            VoxelBlockType neighbor = GetVoxel(nx, y, nz);
            float nh = VoxelBlockInfo.GetHeight(neighbor);

            // Hide outer boundary underground walls below y=0..surface? Keep outer diorama sides visible!
            if (nh >= h - 0.001f)
                return;

            float yBottom = nh;
            float yTop = h;

            Vector3 v0, v1, v2, v3, normal;
            if (face == VoxelFace.South) // -Z
            {
                normal = Vector3.back;
                v0 = new Vector3(x, y + yBottom, z) * voxelSize;
                v1 = new Vector3(x, y + yTop, z) * voxelSize;
                v2 = new Vector3(x + 1, y + yTop, z) * voxelSize;
                v3 = new Vector3(x + 1, y + yBottom, z) * voxelSize;
            }
            else if (face == VoxelFace.North) // +Z
            {
                normal = Vector3.forward;
                v0 = new Vector3(x + 1, y + yBottom, z + 1) * voxelSize;
                v1 = new Vector3(x + 1, y + yTop, z + 1) * voxelSize;
                v2 = new Vector3(x, y + yTop, z + 1) * voxelSize;
                v3 = new Vector3(x, y + yBottom, z + 1) * voxelSize;
            }
            else if (face == VoxelFace.East) // +X
            {
                normal = Vector3.right;
                v0 = new Vector3(x + 1, y + yBottom, z) * voxelSize;
                v1 = new Vector3(x + 1, y + yTop, z) * voxelSize;
                v2 = new Vector3(x + 1, y + yTop, z + 1) * voxelSize;
                v3 = new Vector3(x + 1, y + yBottom, z + 1) * voxelSize;
            }
            else // West -X
            {
                normal = Vector3.left;
                v0 = new Vector3(x, y + yBottom, z + 1) * voxelSize;
                v1 = new Vector3(x, y + yTop, z + 1) * voxelSize;
                v2 = new Vector3(x, y + yTop, z) * voxelSize;
                v3 = new Vector3(x, y + yBottom, z) * voxelSize;
            }

            Rect uv = VoxelAtlasUtility.GetTileUVRect(VoxelAtlasUtility.GetTileIndex(block, face));
            // Keep top edge anchored to top of tile so grass overhang stays at the top of partial edges
            float heightRatio = Mathf.Clamp01(yTop - yBottom);
            uv.yMin = uv.yMax - uv.height * heightRatio;

            // Ground-contact AO at bottom of side faces when resting on solid ground
            bool floorInFront = IsInBounds(nx, y - 1, nz) && !VoxelBlockInfo.IsEmpty(GetVoxel(nx, y - 1, nz));
            float bottomAO = (nh > 0.01f || floorInFront) ? 0.68f : 0.94f;
            float topAO = (IsInBounds(nx, y + 1, nz) && VoxelBlockInfo.OccludesAO(GetVoxel(nx, y + 1, nz))) ? 0.68f : 1.0f;

            EmitQuad(verts, norms, uvs, cols, tris, v0, v1, v2, v3, normal, uv, baseTint, bottomAO, topAO, topAO, bottomAO);
            if (solidCol) EmitColliderQuad(colVerts, colTris, v0, v1, v2, v3);
        }

        private float EvalTopCornerAO(int x, int aoY, int z, int sx, int sz)
        {
            bool s1 = VoxelBlockInfo.OccludesAO(GetVoxel(x + sx, aoY, z));
            bool s2 = VoxelBlockInfo.OccludesAO(GetVoxel(x, aoY, z + sz));
            bool c = VoxelBlockInfo.OccludesAO(GetVoxel(x + sx, aoY, z + sz));

            int occ = (s1 && s2) ? 3 : ((s1 ? 1 : 0) + (s2 ? 1 : 0) + (c ? 1 : 0));
            return AoCurve[occ];
        }

        private static void EmitQuad(
            List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<Color> cols, List<int> tris,
            Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Vector3 normal, Rect uvRect,
            Color baseTint, float ao0, float ao1, float ao2, float ao3)
        {
            int idx = verts.Count;
            verts.Add(v0);
            verts.Add(v1);
            verts.Add(v2);
            verts.Add(v3);

            norms.Add(normal);
            norms.Add(normal);
            norms.Add(normal);
            norms.Add(normal);

            uvs.Add(new Vector2(uvRect.xMin, uvRect.yMin));
            uvs.Add(new Vector2(uvRect.xMin, uvRect.yMax));
            uvs.Add(new Vector2(uvRect.xMax, uvRect.yMax));
            uvs.Add(new Vector2(uvRect.xMax, uvRect.yMin));

            cols.Add(new Color(baseTint.r, baseTint.g, baseTint.b, ao0));
            cols.Add(new Color(baseTint.r, baseTint.g, baseTint.b, ao1));
            cols.Add(new Color(baseTint.r, baseTint.g, baseTint.b, ao2));
            cols.Add(new Color(baseTint.r, baseTint.g, baseTint.b, ao3));

            // Flip diagonal according to corner AO symmetry to eliminate shading seams
            if (ao0 + ao2 > ao1 + ao3)
            {
                tris.Add(idx + 0); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx + 0); tris.Add(idx + 2); tris.Add(idx + 3);
            }
            else
            {
                tris.Add(idx + 1); tris.Add(idx + 2); tris.Add(idx + 3);
                tris.Add(idx + 1); tris.Add(idx + 3); tris.Add(idx + 0);
            }
        }

        private static void EmitColliderQuad(List<Vector3> verts, List<int> tris, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3)
        {
            int idx = verts.Count;
            verts.Add(v0); verts.Add(v1); verts.Add(v2); verts.Add(v3);
            tris.Add(idx + 0); tris.Add(idx + 1); tris.Add(idx + 2);
            tris.Add(idx + 0); tris.Add(idx + 2); tris.Add(idx + 3);
        }
    }
}
