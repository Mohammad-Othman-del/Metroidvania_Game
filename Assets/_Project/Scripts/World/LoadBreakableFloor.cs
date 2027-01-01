using System;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A floor marked to break under a falling <see cref="HangingLoad"/> (Cut Through, GDD section 4). Only loads break
    /// it: it is not a cracked floor, which needs Forge's Ground Slam, and a load never breaks those. Online the host
    /// owns whether it is broken.
    /// </summary>
    [DisallowMultipleComponent]
    public class LoadBreakableFloor : MonoBehaviour, ISaveable
    {
        [SerializeField] AudioClip breakClip;

        Collider[] colliders;
        Renderer[] renderers;

        public bool IsBroken { get; private set; }

        public event Action NetworkStateChanged;
        public int NetworkState => IsBroken ? 1 : 0;
        public double NetworkTime => 0d;

        void Awake()
        {
            colliders = GetComponentsInChildren<Collider>(true);
            renderers = GetComponentsInChildren<Renderer>(true);
        }

        /// <summary>A falling load reached it. Host or offline only; clients see it through the synced state.</summary>
        public void Break()
        {
            if (IsBroken)
                return;
            SetBroken(true);
            NetworkStateChanged?.Invoke();
        }

        public void PerformNetworkAction(int action) { } // only loads break it, and they fall on the host

        public void ApplyNetworkState(int state, double time) => SetBroken(state == 1);

        public bool IsDone => IsBroken;
        public void RestoreDone() => SetBroken(true);

        void SetBroken(bool broken)
        {
            if (broken == IsBroken)
                return;
            IsBroken = broken;
            foreach (Collider c in colliders)
                c.enabled = !broken;
            foreach (Renderer r in renderers)
                r.enabled = !broken;
            if (broken)
            {
                var feedback = Combat.CombatFeedback.Instance;
                if (feedback != null)
                {
                    feedback.PlayImpact(transform.position + Vector3.up * 0.2f, Vector2.zero, new Color(0.8f, 0.7f, 0.55f), 16);
                    if (breakClip != null)
                        feedback.PlaySfx(breakClip, 0.9f, 0.85f);
                }
            }
        }

        public static LoadBreakableFloor Find(Collider collider) =>
            collider != null ? collider.GetComponentInParent<LoadBreakableFloor>() : null;
    }
}
