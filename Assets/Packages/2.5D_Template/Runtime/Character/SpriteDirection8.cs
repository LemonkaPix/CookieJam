using UnityEngine;

namespace Template25D.Character
{
    /// <summary>
    /// 8-way compass facing in the 2.5D plane, mapped directly to Eris Esra's 5-row sprite sheets:
    /// Row 0 = Down, Row 1 = DownRight (or DownLeft flipped), Row 2 = Right (or Left flipped),
    /// Row 3 = UpRight (or UpLeft flipped), Row 4 = Up.
    /// </summary>
    public enum Facing8 : byte
    {
        Down = 0,
        DownRight = 1,
        Right = 2,
        UpRight = 3,
        Up = 4,
        UpLeft = 5,
        Left = 6,
        DownLeft = 7
    }

    public static class SpriteDirection8
    {
        /// <summary>
        /// Converts a 2D planar direction (x = screen right, y = screen forward/away) into an 8-way Facing8.
        /// </summary>
        public static Facing8 FromPlanarInput(Vector2 planarDir, Facing8 fallback = Facing8.Down)
        {
            if (planarDir.sqrMagnitude < 0.01f)
                return fallback;

            // atan2(x, y): 0 deg = Up (+Y), +90 deg = Right (+X), 180/-180 = Down (-Y), -90 = Left (-X)
            float angle = Mathf.Atan2(planarDir.x, planarDir.y) * Mathf.Rad2Deg;
            if (angle < 0f) angle += 360f;

            int sector = Mathf.RoundToInt(angle / 45f) % 8;
            return sector switch
            {
                0 => Facing8.Up,
                1 => Facing8.UpRight,
                2 => Facing8.Right,
                3 => Facing8.DownRight,
                4 => Facing8.Down,
                5 => Facing8.DownLeft,
                6 => Facing8.Left,
                7 => Facing8.UpLeft,
                _ => fallback
            };
        }

        /// <summary>
        /// Maps Facing8 to the 5-row sprite-sheet index (0..4 from top to bottom) and SpriteRenderer.flipX flag.
        /// </summary>
        public static void ToSheetRowAndFlip(Facing8 facing, out int sheetRow, out bool flipX)
        {
            switch (facing)
            {
                case Facing8.Down:
                    sheetRow = 0; flipX = false; break;
                case Facing8.DownRight:
                    sheetRow = 1; flipX = false; break;
                case Facing8.Right:
                    sheetRow = 2; flipX = false; break;
                case Facing8.UpRight:
                    sheetRow = 3; flipX = false; break;
                case Facing8.Up:
                    sheetRow = 4; flipX = false; break;
                case Facing8.UpLeft:
                    sheetRow = 3; flipX = true; break;
                case Facing8.Left:
                    sheetRow = 2; flipX = true; break;
                case Facing8.DownLeft:
                    sheetRow = 1; flipX = true; break;
                default:
                    sheetRow = 0; flipX = false; break;
            }
        }

        public static Vector3 ToWorldForward(Facing8 facing, Transform cameraTransform)
        {
            Vector2 planar = facing switch
            {
                Facing8.Up => new Vector2(0f, 1f),
                Facing8.UpRight => new Vector2(0.7071f, 0.7071f),
                Facing8.Right => new Vector2(1f, 0f),
                Facing8.DownRight => new Vector2(0.7071f, -0.7071f),
                Facing8.Down => new Vector2(0f, -1f),
                Facing8.DownLeft => new Vector2(-0.7071f, -0.7071f),
                Facing8.Left => new Vector2(-1f, 0f),
                Facing8.UpLeft => new Vector2(-0.7071f, 0.7071f),
                _ => new Vector2(0f, -1f)
            };

            if (cameraTransform == null)
                return new Vector3(planar.x, 0f, planar.y).normalized;

            Vector3 camFwd = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
            Vector3 camRight = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
            return (camRight * planar.x + camFwd * planar.y).normalized;
        }
    }
}
