using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A steam vent gate (GDD: Shield Brace opens steam vents): blasts steam sideways from the vent on a
    /// rhythm. The steam always comes from the vent, so Forge braced towards it blocks every blast.
    /// Set direction, length and height here and the hitbox and steam strip shape themselves.
    /// </summary>
    [RequireComponent(typeof(Hitbox), typeof(PeriodicHitbox))]
    public class SteamVent : MonoBehaviour
    {
        [Tooltip("-1 blows to the left, +1 to the right.")]
        [SerializeField] int blowDirection = -1;
        [SerializeField, Min(0.5f)] float length = 8f;
        [SerializeField, Min(0.5f)] float height = 2.4f;
        [Tooltip("Strip that shows the steam's warning and active colours.")]
        [SerializeField] Transform steamStrip;

        void Awake() => Apply();

        void OnValidate() => Apply();

        void Apply()
        {
            float dir = blowDirection >= 0 ? 1f : -1f;
            if (TryGetComponent(out Hitbox hitbox))
                hitbox.SetShape(new Vector3(dir * length * 0.5f, height * 0.5f, 0f), new Vector3(length, height, 2f));
            if (steamStrip != null)
            {
                steamStrip.localPosition = new Vector3(dir * length * 0.5f, height - 0.1f, 0f);
                steamStrip.localScale = new Vector3(length, 0.2f, 2f);
            }
        }
    }
}
