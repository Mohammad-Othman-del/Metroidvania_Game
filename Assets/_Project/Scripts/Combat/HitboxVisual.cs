using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// Placeholder "slash": shows a box matching the hitbox while it is active, so attacks can be
    /// read before animations exist. Remove it once real attack animations and VFX are in.
    /// </summary>
    [RequireComponent(typeof(Hitbox))]
    public class HitboxVisual : MonoBehaviour
    {
        [Tooltip("Renderer on a child unit cube; it is moved and scaled to fit the hitbox.")]
        [SerializeField] Renderer slash;
        [Tooltip("Depth of the visible box, thin so it reads as a swipe.")]
        [SerializeField, Min(0.01f)] float depth = 0.3f;

        Hitbox hitbox;

        void Awake()
        {
            hitbox = GetComponent<Hitbox>();
            if (slash != null)
                slash.enabled = false;
        }

        void LateUpdate()
        {
            if (slash == null)
                return;

            bool on = hitbox.IsActive;
            if (slash.enabled != on)
                slash.enabled = on;
            if (!on)
                return;

            Transform t = slash.transform;
            t.localPosition = hitbox.Center;
            t.localScale = new Vector3(hitbox.Size.x, hitbox.Size.y, depth);
        }
    }
}
