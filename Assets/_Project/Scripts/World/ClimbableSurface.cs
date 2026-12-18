using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// Marks a wall that Spark can cling to and wall-jump from (Wall Cling, GDD section 4).
    /// Give marked walls the teal climbable material so players can read them at a glance;
    /// ordinary walls can't be climbed.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClimbableSurface : MonoBehaviour
    {
        /// <summary>Is this collider part of a climbable wall?</summary>
        public static bool Is(Collider collider) =>
            collider != null && collider.GetComponentInParent<ClimbableSurface>() != null;
    }
}
