using System;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A floor slab that shatters under Forge's Ground Slam (GDD gate: cracked floor), opening the way
    /// down. Give it the dark tan cracked material so players learn to spot it. Stays broken by default;
    /// test rooms can make it rebuild for repeat tries. Online, the host owns whether it is broken.
    /// </summary>
    [DisallowMultipleComponent]
    public class CrackedFloor : MonoBehaviour, ISlamTarget, ISaveable
    {
        [Tooltip("Seconds until it rebuilds after breaking. 0 = stays broken (normal in the game).")]
        [SerializeField, Min(0f)] float rebuildAfter;
        [SerializeField] AudioClip breakClip;
        [SerializeField] Color debrisColor = new(0.65f, 0.55f, 0.42f);

        Collider[] colliders;
        Renderer[] renderers;
        double rebuildAt = double.PositiveInfinity;

        public bool IsBroken { get; private set; }

        public event Action NetworkStateChanged;
        public int NetworkState => IsBroken ? 1 : 0;
        public double NetworkTime => rebuildAt;

        void Awake()
        {
            colliders = GetComponentsInChildren<Collider>();
            renderers = GetComponentsInChildren<Renderer>();
        }

        public void OnSlammed(GameObject slammer) => Break();

        public void Break()
        {
            if (IsBroken || GateNetwork.TryForward(this, 0))
                return;
            rebuildAt = rebuildAfter > 0f ? DamageSystem.SharedTime + rebuildAfter : double.PositiveInfinity;
            SetBroken(true);
            NetworkStateChanged?.Invoke();
        }

        public void PerformNetworkAction(int action) => Break();

        public void ApplyNetworkState(int state, double time)
        {
            rebuildAt = time;
            SetBroken(state == 1);
        }

        public bool IsDone => IsBroken && rebuildAfter <= 0f;
        public void RestoreDone() => SetBroken(true);

        void Update()
        {
            if (IsBroken && DamageSystem.IsAuthority && DamageSystem.SharedTime >= rebuildAt)
            {
                rebuildAt = double.PositiveInfinity;
                SetBroken(false);
                NetworkStateChanged?.Invoke();
            }
        }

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
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
            {
                Bounds b = renderers.Length > 0 ? renderers[0].bounds : new Bounds(transform.position, Vector3.one);
                feedback.PlayImpact(b.center, Vector2.down, debrisColor, 26);
                feedback.PlaySfx(breakClip, 0.9f, 0.7f);
            }
        }
    }
}
