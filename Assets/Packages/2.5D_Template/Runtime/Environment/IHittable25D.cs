using UnityEngine;

namespace Template25D.Environment
{
    /// <summary>
    /// Interface for world props, foliage, torches, destructibles, or enemies that react to player attacks.
    /// </summary>
    public interface IHittable25D
    {
        void OnHit25D(Vector3 hitOrigin, Vector3 hitDirection);
    }
}
