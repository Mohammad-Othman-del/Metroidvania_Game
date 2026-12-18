using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A floor slab that shatters under Forge's Ground Slam (GDD gate: cracked floor), opening the way
    /// down. Give it the dark tan cracked material so players learn to spot it.
    /// Stays broken by default; test rooms can make it rebuild for repeat tries.
    /// (Phase 4's last task moves its broken state to the host so both players agree.)
    /// </summary>
    [DisallowMultipleComponent]
    public class CrackedFloor : MonoBehaviour, ISlamTarget
    {
        [Tooltip("Seconds until it rebuilds after breaking. 0 = stays broken (normal in the game).")]
        [SerializeField, Min(0f)] float rebuildAfter;
        [SerializeField] AudioClip breakClip;
        [SerializeField] Color debrisColor = new(0.65f, 0.55f, 0.42f);

        Collider[] colliders;
        Renderer[] renderers;

        public bool IsBroken { get; private set; }

        void Awake()
        {
            colliders = GetComponentsInChildren<Collider>();
            renderers = GetComponentsInChildren<Renderer>();
        }

        public void OnSlammed(GameObject slammer) => Break();

        public void Break()
        {
            if (IsBroken)
                return;
            IsBroken = true;
            SetSolid(false);

            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
            {
                Bounds b = renderers.Length > 0 ? renderers[0].bounds : new Bounds(transform.position, Vector3.one);
                feedback.PlayImpact(b.center, Vector2.down, debrisColor, 26);
                feedback.PlaySfx(breakClip, 0.9f, 0.7f);
            }

            if (rebuildAfter > 0f)
                Invoke(nameof(Rebuild), rebuildAfter);
        }

        public void Rebuild()
        {
            IsBroken = false;
            SetSolid(true);
        }

        void SetSolid(bool solid)
        {
            foreach (Collider c in colliders)
                c.enabled = solid;
            foreach (Renderer r in renderers)
                r.enabled = solid;
        }
    }
}
