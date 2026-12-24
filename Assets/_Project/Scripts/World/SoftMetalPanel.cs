using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// Marks a soft metal panel: the only surface Spark's thrown spike sticks in (Spike Throw, GDD section 4).
    /// A stuck spike is a step either player can stand on, which is how these panels gate ledges.
    /// Give panels the dull copper "soft metal" material so players can read them at a glance; off anything
    /// else the spike bounces back to Spark's hand.
    /// </summary>
    [DisallowMultipleComponent]
    public class SoftMetalPanel : MonoBehaviour
    {
        /// <summary>Is this collider part of a soft metal panel?</summary>
        public static bool Is(Collider collider) =>
            collider != null && collider.GetComponentInParent<SoftMetalPanel>() != null;
    }
}
