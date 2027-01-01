using System;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A breakable barrier only Forge's Furnace Charge smashes (GDD section 4: "breakable barriers"). Not a cracked floor
    /// (Ground Slam) and not cuttable (Cut Through): nothing else breaks it. Once broken it stays broken.
    /// Online the host owns the state. The charging player's machine breaks it at once, so the dash never stops at a wall
    /// that is about to break, and tells the host, which breaks it for everyone.
    /// </summary>
    [DisallowMultipleComponent]
    public class WeakWall : MonoBehaviour, ISaveable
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

        /// <summary>Furnace Charge hit it. Breaks here at once; online a client also asks the host.</summary>
        public void Smash()
        {
            if (IsBroken)
                return;
            SetBroken(true);
            if (GateNetwork.TryForward(this, 0))
                return; // a client: shown broken already, the host makes it official
            NetworkStateChanged?.Invoke();
        }

        public void PerformNetworkAction(int action) => Smash();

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
            if (!broken)
                return;
            Physics.SyncTransforms();
            var feedback = Combat.CombatFeedback.Instance;
            if (feedback == null)
                return;
            Vector3 middle = transform.position + Vector3.up * 2f;
            feedback.PlayImpact(middle, Vector2.right, new Color(0.55f, 0.35f, 0.3f), 18);
            feedback.PlayImpact(middle, Vector2.left, new Color(0.55f, 0.35f, 0.3f), 18);
            feedback.ShakeCamera(0.3f);
            if (breakClip != null)
                feedback.PlaySfx(breakClip, 0.9f, 0.8f);
        }

        /// <summary>Does this collider belong to a weak wall that's still standing? Returns it if so.</summary>
        public static WeakWall FindIntact(Collider collider)
        {
            WeakWall wall = collider != null ? collider.GetComponentInParent<WeakWall>() : null;
            return wall != null && !wall.IsBroken ? wall : null;
        }
    }
}
