using UnityEngine;

namespace Template25D.Voxel
{
    /// <summary>
    /// Supported voxel block types in the 2.5D HD-2D terrain system.
    /// 1 voxel unit equals 1x1x1 Unity meter (16x16 pixels at PPU = 16).
    /// </summary>
    public enum VoxelBlockType : byte
    {
        Air = 0,
        Grass = 1,
        Dirt = 2,
        Stone = 3,
        StoneBrick = 4,
        StoneStairLower = 5,
        CobblePath = 6,
        WoodPlank = 7,
        Water = 8,
        MossyCliff = 9
    }

    public enum VoxelFace : byte
    {
        Top = 0,
        Bottom = 1,
        North = 2, // +Z
        South = 3, // -Z
        East = 4,  // +X
        West = 5   // -X
    }

    public static class VoxelBlockInfo
    {
        public static bool IsEmpty(VoxelBlockType block) => block == VoxelBlockType.Air;

        public static bool IsFullCube(VoxelBlockType block)
        {
            return block != VoxelBlockType.Air &&
                   block != VoxelBlockType.StoneStairLower &&
                   block != VoxelBlockType.Water;
        }

        public static bool IsSolidCollider(VoxelBlockType block)
        {
            return block != VoxelBlockType.Air && block != VoxelBlockType.Water;
        }

        public static float GetHeight(VoxelBlockType block)
        {
            return block switch
            {
                VoxelBlockType.Air => 0f,
                VoxelBlockType.StoneStairLower => 0.5f,
                VoxelBlockType.Water => 0.82f,
                _ => 1.0f
            };
        }

        public static bool OccludesAO(VoxelBlockType block)
        {
            return IsFullCube(block);
        }
    }
}
