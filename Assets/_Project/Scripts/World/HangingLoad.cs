using System;
using System.Collections.Generic;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A heavy block hanging from a cuttable chain (Cut Through, GDD section 4). Cutting the chain drops it straight
    /// down. On the way it damages enemies (never players) and breaks floors marked for it
    /// (<see cref="LoadBreakableFloor"/>; never the cracked floors that need Ground Slam). Where it lands it stays as a
    /// solid block players can stand on, a new platform.
    /// The fall is worked out from the release time on the shared clock, so every machine drops it the same way;
    /// online the host decides when it is released and does the damage and breaking.
    /// </summary>
    [DisallowMultipleComponent]
    public class HangingLoad : MonoBehaviour, ISaveable
    {
        const float MaxDrop = 60f;

        [Tooltip("The load's solid box (Ground layer) on this object. Players can stand on it, hanging or landed.")]
        [SerializeField] BoxCollider body;
        [SerializeField, Min(1f)] float gravity = 30f;
        [SerializeField, Min(1)] int damage = 3;
        [SerializeField, Min(0f)] float knockback = 8f;
        [Tooltip("What it lands on: Default, Ground, OneWayPlatform. Marked floors are passed through (and broken).")]
        [SerializeField] LayerMask floorLayers;
        [SerializeField] AudioClip landClip;

        readonly HashSet<Hurtbox> hitThisFall = new();
        readonly List<LoadBreakableFloor> floorsBelow = new();
        readonly List<float> floorTops = new();
        readonly Collider[] overlaps = new Collider[16];
        float startY;
        float landY;
        double releaseTime;
        bool released;
        bool landed;

        public bool IsReleased => released;

        public event Action NetworkStateChanged;
        public int NetworkState => released ? 1 : 0;
        public double NetworkTime => releaseTime;

        /// <summary>The top centre, where a chain attaches.</summary>
        public Vector3 TopPoint => body != null ? new Vector3(body.bounds.center.x, body.bounds.max.y, 0f) : transform.position;

        /// <summary>The chain was cut. Host or offline only (the chain calls this); clients follow the synced state.</summary>
        public void Release()
        {
            if (released)
                return;
            Begin(DamageSystem.SharedTime);
            NetworkStateChanged?.Invoke();
        }

        public void PerformNetworkAction(int action) { } // released only by its chain, on the host

        public void ApplyNetworkState(int state, double time)
        {
            if (state == 1 && !released)
                Begin(time);
        }

        public bool IsDone => released;

        /// <summary>It fell long ago: it lies where it landed, without a thud.</summary>
        public void RestoreDone() => Begin(double.NegativeInfinity);

        void Begin(double time)
        {
            released = true;
            releaseTime = time;
            startY = transform.position.y;
            ComputeLanding();
        }

        /// <summary>Sweeps the box straight down: the first floor it meets is where it lands; marked floors don't stop it.</summary>
        void ComputeLanding()
        {
            floorsBelow.Clear();
            floorTops.Clear();
            Bounds b = body.bounds;
            RaycastHit[] hits = Physics.BoxCastAll(b.center, b.extents * 0.98f, Vector3.down, Quaternion.identity, MaxDrop,
                floorLayers, QueryTriggerInteraction.Ignore);
            float nearest = MaxDrop;
            foreach (RaycastHit h in hits)
            {
                if (h.collider == body || h.collider.transform.IsChildOf(transform))
                    continue;
                LoadBreakableFloor floor = LoadBreakableFloor.Find(h.collider);
                if (floor != null)
                {
                    floorsBelow.Add(floor);
                    floorTops.Add(h.collider.bounds.max.y);
                    continue;
                }
                if (h.distance <= 0f && h.point == Vector3.zero)
                    continue; // already touching it at the start
                nearest = Mathf.Min(nearest, h.distance);
            }
            landY = startY - nearest;
        }

        void Update()
        {
            if (!released || landed)
                return;

            float t = (float)(DamageSystem.SharedTime - releaseTime);
            float y = startY - 0.5f * gravity * t * t;
            bool reachedFloor = y <= landY;
            if (reachedFloor)
                y = landY;
            Vector3 p = transform.position;
            transform.position = new Vector3(p.x, y, p.z);
            Physics.SyncTransforms();

            if (DamageSystem.IsAuthority)
            {
                float bottom = body.bounds.min.y;
                for (int i = 0; i < floorsBelow.Count; i++)
                    if (!floorsBelow[i].IsBroken && bottom <= floorTops[i])
                        floorsBelow[i].Break();
                DamageEnemiesUnderneath();
            }

            if (reachedFloor)
                Land(t);
        }

        void DamageEnemiesUnderneath()
        {
            Bounds b = body.bounds;
            int count = Physics.OverlapBoxNonAlloc(b.center, b.extents, overlaps, Quaternion.identity, CombatLayers.HurtboxMask,
                QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (!overlaps[i].TryGetComponent(out Hurtbox hurtbox) || hurtbox.Team == Team.Players || !hitThisFall.Add(hurtbox))
                    continue; // never players, and each enemy once per fall
                float side = hurtbox.transform.position.x >= b.center.x ? 1f : -1f;
                DamageSystem.Apply(hurtbox, new DamageInfo(damage, new Vector2(side, 0f), knockback, Team.Players, null));
            }
        }

        void Land(float fallTime)
        {
            landed = true;
            if (DamageSystem.IsAuthority)
                PushEnemiesOut();

            // A late joiner finds it already down: no thud for them.
            float fallDuration = Mathf.Sqrt(2f * Mathf.Max(startY - landY, 0f) / gravity);
            if (fallTime > fallDuration + 0.5f)
                return;
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback == null)
                return;
            feedback.ShakeCamera(0.35f);
            Vector3 feet = new(body.bounds.center.x, body.bounds.min.y + 0.1f, 0f);
            feedback.PlayImpact(feet, Vector2.right, new Color(0.75f, 0.7f, 0.62f), 12);
            feedback.PlayImpact(feet, Vector2.left, new Color(0.75f, 0.7f, 0.62f), 12);
            if (landClip != null)
                feedback.PlaySfx(landClip, 0.9f, 0.7f);
        }

        /// <summary>Enemies the load landed on are shoved out to the nearer side, so none ends up inside the block.</summary>
        void PushEnemiesOut()
        {
            Bounds b = body.bounds;
            int count = Physics.OverlapBoxNonAlloc(b.center, b.extents * 0.95f, overlaps, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider c = overlaps[i];
                if (c == body || !c.TryGetComponent(out Health health) || health.Team == Team.Players)
                    continue;
                float radius = c.bounds.extents.x;
                float side = c.transform.position.x >= b.center.x ? 1f : -1f;
                Vector3 p = c.transform.position;
                c.transform.position = new Vector3(b.center.x + side * (b.extents.x + radius + 0.05f), p.y, p.z);
            }
        }
    }
}
