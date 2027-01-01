using System;
using Metroidvania.Combat;
using Metroidvania.World;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Spark's spike once it leaves his hand (Spike Throw, GDD section 4). It flies straight, up to its range, and
    /// sticks only in a <see cref="SoftMetalPanel"/>; off anything else (or after hitting an enemy) it flies back to
    /// his hand. While stuck it is a small one-way step that either player can stand on.
    /// Every machine runs this the same way; online the host's result wins (see NetworkSpikeThrow).
    /// It lives at the scene root, not under Spark, so it stays put while he moves.
    /// </summary>
    public class ThrownSpike : MonoBehaviour
    {
        public enum SpikeState : byte { Held, Flying, Stuck, Returning }

        const float Radius = 0.12f;
        const float CatchDistance = 0.35f;
        static readonly RaycastHit[] Hits = new RaycastHit[16];

        [Tooltip("The spike's visible bar, pointing along +X.")]
        [SerializeField] Transform visual;
        [Tooltip("The step players stand on while it is stuck (a box on the OneWayPlatform layer).")]
        [SerializeField] BoxCollider step;
        [Tooltip("How far the step sticks out of the panel, in metres. Wide enough for Forge to stand on.")]
        [SerializeField, Min(0.3f)] float stepLength = 0.8f;
        [Tooltip("What the spike can hit: walls and floors (Default, Ground) and hurtboxes.")]
        [SerializeField] LayerMask hitLayers;

        SpikeThrowAbility thrower;
        Vector3 direction;
        float speed;
        float rangeLeft;
        float stuckSince;

        public SpikeState State { get; private set; }

        /// <summary>Where it went in, and which way the panel faces (+1: the step sticks out to the right).</summary>
        public Vector2 StuckPoint { get; private set; }
        public float StuckSide { get; private set; }

        /// <summary>Raised whenever the state changes (the host syncs it).</summary>
        public event Action<SpikeState> StateChanged;

        internal void Init(SpikeThrowAbility owner)
        {
            thrower = owner;
            Show(false);
            SetStep(false);
        }

        // ------------------------------------------------------------------ actions

        public void Throw(Vector2 origin, Vector2 dir, float flySpeed, float range)
        {
            transform.position = new Vector3(origin.x, origin.y, 0f);
            direction = new Vector3(dir.x, dir.y, 0f).normalized;
            if (direction == Vector3.zero)
                direction = Vector3.right;
            speed = flySpeed;
            rangeLeft = range;
            SetStep(false);
            Orient(direction);
            Show(true);
            Set(SpikeState.Flying);
        }

        /// <summary>Sticks in a panel at <paramref name="point"/>; the step points out towards <paramref name="side"/> (+1 right, -1 left).</summary>
        public void StickAt(Vector2 point, float side)
        {
            side = side >= 0f ? 1f : -1f;
            StuckPoint = point;
            StuckSide = side;
            stuckSince = Time.time;
            transform.position = new Vector3(point.x, point.y, 0f);
            transform.rotation = Quaternion.identity;
            if (visual != null)
            {
                visual.localRotation = Quaternion.identity;
                visual.localPosition = new Vector3(side * stepLength * 0.5f, 0f, 0f);
            }
            if (step != null)
                step.center = new Vector3(side * stepLength * 0.5f, -0.02f, 0f);
            Show(true);
            SetStep(true);
            Physics.SyncTransforms(); // players' motors see the new step this frame
            Set(SpikeState.Stuck);
        }

        /// <summary>Call it back: from flight or from a panel, it flies to Spark's hand.</summary>
        public void Recall()
        {
            if (State is SpikeState.Flying or SpikeState.Stuck)
            {
                SetStep(false);
                Set(SpikeState.Returning);
            }
        }

        /// <summary>Back in the hand at once (Spark disabled, respawned, or the host says so).</summary>
        public void SnapToHand()
        {
            SetStep(false);
            Show(false);
            Set(SpikeState.Held);
        }

        // ------------------------------------------------------------------ flight

        void Update()
        {
            if (thrower == null)
                return;
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return; // frozen by hit-stop: it hasn't reached the end of its range
            switch (State)
            {
                case SpikeState.Flying:
                    Fly(dt);
                    break;
                case SpikeState.Stuck:
                    if (Time.time - stuckSince >= thrower.AutoReturnTime)
                        Recall(); // comes back by itself
                    break;
                case SpikeState.Returning:
                    ReturnToHand(dt);
                    break;
            }
        }

        void Fly(float dt)
        {
            float distance = Mathf.Min(speed * dt, rangeLeft);
            if (distance <= 0f)
            {
                Recall(); // out of range
                return;
            }

            if (TryHit(distance, out RaycastHit hit))
            {
                if (hit.collider.TryGetComponent(out Hurtbox hurtbox))
                {
                    thrower.OnSpikeHitEnemy(hurtbox, direction);
                    Impact(hit.point, new Color(1f, 0.85f, 0.45f));
                    Recall();
                }
                else if (SoftMetalPanel.Is(hit.collider))
                {
                    float side = Mathf.Abs(hit.normal.x) > 0.1f ? Mathf.Sign(hit.normal.x) : -Mathf.Sign(direction.x);
                    Vector3 tip = hit.point - direction * Radius;
                    StickAt(new Vector2(hit.point.x, tip.y), side);
                    thrower.OnSpikeStuck();
                }
                else
                {
                    Impact(hit.point, new Color(0.8f, 0.85f, 0.9f)); // clangs off and comes back
                    Recall();
                }
                return;
            }

            transform.position += direction * distance;
            rangeLeft -= distance;
        }

        bool TryHit(float distance, out RaycastHit closest)
        {
            closest = default;
            int count = Physics.SphereCastNonAlloc(transform.position, Radius, direction, Hits, distance, hitLayers,
                QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = Hits[i];
                if (h.distance <= 0f && h.point == Vector3.zero)
                    continue; // started inside something
                if (h.collider.transform.root == thrower.transform.root || h.collider == step)
                    continue;
                if (h.collider.TryGetComponent(out Hurtbox hurtbox))
                {
                    if (hurtbox.Team == Team.Players)
                        continue; // flies past players: no friendly fire
                }
                else if (h.collider.isTrigger)
                    continue; // power nodes, shrine areas, door sensors...
                if (h.distance < best)
                {
                    best = h.distance;
                    closest = h;
                }
            }
            return best < float.MaxValue;
        }

        void ReturnToHand(float dt)
        {
            Vector3 hand = thrower.HandPosition;
            Vector3 toHand = hand - transform.position;
            float distance = toHand.magnitude;
            if (distance <= CatchDistance || distance <= thrower.ReturnSpeed * dt)
            {
                SnapToHand();
                return;
            }
            Vector3 dir = toHand / distance;
            Orient(-dir); // point first along its flight back
            transform.position += dir * (thrower.ReturnSpeed * dt);
        }

        // ------------------------------------------------------------------ helpers

        void Orient(Vector3 flightDirection)
        {
            transform.rotation = Quaternion.FromToRotation(Vector3.right, flightDirection);
            if (visual != null)
                visual.localPosition = Vector3.zero;
        }

        void Show(bool on)
        {
            if (visual != null && visual.gameObject.activeSelf != on)
                visual.gameObject.SetActive(on);
        }

        void SetStep(bool on)
        {
            if (step != null)
                step.enabled = on;
        }

        void Set(SpikeState next)
        {
            if (State == next)
                return;
            State = next;
            StateChanged?.Invoke(next);
        }

        static void Impact(Vector3 point, Color color)
        {
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
                feedback.PlayImpact(point, Vector2.zero, color, 6);
        }
    }
}
