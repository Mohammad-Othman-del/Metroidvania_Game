using System;
using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// The damaging part of an attack: a box that, while active, hits every hurtbox it overlaps,
    /// each target at most once per activation. Put it under the character's mirrored Visual child
    /// so it flips with facing automatically.
    /// Attacks turn it on for their "active" frames (GDD timing table) with <see cref="Activate"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public class Hitbox : MonoBehaviour
    {
        [SerializeField] Team team = Team.Players;
        [Tooltip("Box centre, in this object's local space.")]
        [SerializeField] Vector3 center = Vector3.zero;
        [Tooltip("Box size in metres (before this object's scale).")]
        [SerializeField] Vector3 size = new(1.2f, 1f, 2f);
        [SerializeField, Min(1)] int damage = 1;
        [Tooltip("Push speed in m/s given to whatever is hit.")]
        [SerializeField, Min(0f)] float knockback = 6f;
        [Tooltip("The attacker. Leave empty to use the root of this hierarchy.")]
        [SerializeField] GameObject owner;

        readonly Collider[] overlaps = new Collider[16];
        readonly HashSet<IDamageable> alreadyHit = new();
        float activeUntil = float.NegativeInfinity;
        int swingDamage;
        float swingKnockback;
        AttackDefinition swingAttack;
        bool swingShock;
        bool swingBreaksGuard;

        public bool IsActive => Time.time < activeUntil;

        /// <summary>Counts activations: hits with the same number come from the same swing.</summary>
        public int SwingNumber { get; private set; }

        /// <summary>The attack this hitbox is currently swinging (null for plain activations, e.g. enemies).</summary>
        public AttackDefinition CurrentAttack => swingAttack;
        public Team Team => team;
        public Vector3 Center => center;
        public Vector3 Size => size;

        /// <summary>Reshapes the box (local space). Attacks call this so one hitbox can serve several attacks.</summary>
        public void SetShape(Vector3 localCenter, Vector3 boxSize)
        {
            center = localCenter;
            size = boxSize;
        }

        /// <summary>Raised for every target this hitbox damages (not when a shield or a brace blocked it).</summary>
        public event Action<Hurtbox, DamageInfo> Hit;

        void Awake()
        {
            if (owner == null)
                owner = transform.root.gameObject;
        }

        /// <summary>Starts hitting for <paramref name="duration"/> seconds. Each target can be hit once per call.</summary>
        public void Activate(float duration) => Activate(duration, damage, knockback);

        /// <summary>Same as <see cref="Activate(float)"/> but with different damage and knockback for this swing only.</summary>
        public void Activate(float duration, int swingDamageAmount, float swingKnockbackSpeed) =>
            Activate(duration, swingDamageAmount, swingKnockbackSpeed, null, false);

        /// <summary>A player attack: its active time, damage and knockback, and hits remember which attack it was.</summary>
        public void Activate(AttackDefinition attack) => Activate(attack.active, attack.damage, attack.knockback, attack, false);

        /// <summary>A shock punch (Charged Fists): the attack plus <paramref name="bonusDamage"/>, harder knockback, breaks shields.</summary>
        public void ActivateShock(AttackDefinition attack, int bonusDamage, float knockbackScale) =>
            Activate(attack.active, attack.damage + bonusDamage, attack.knockback * knockbackScale, attack, true);

        /// <summary>Forge's Ground Slam shockwave: breaks an Enforcer's guard.</summary>
        public void ActivateGuardBreak(float duration, int swingDamageAmount, float swingKnockbackSpeed) =>
            Activate(duration, swingDamageAmount, swingKnockbackSpeed, null, false, true);

        void Activate(float duration, int swingDamageAmount, float swingKnockbackSpeed, AttackDefinition attack, bool shock,
            bool breaksGuard = false)
        {
            swingAttack = attack;
            swingShock = shock;
            swingBreaksGuard = breaksGuard;
            swingDamage = Mathf.Max(1, swingDamageAmount);
            swingKnockback = Mathf.Max(0f, swingKnockbackSpeed);
            alreadyHit.Clear();
            SwingNumber++;
            activeUntil = Time.time + duration;
            CheckHits(); // check right away so very short windows can't be missed between frames
        }

        public void Deactivate() => activeUntil = float.NegativeInfinity;

        void Update()
        {
            if (!IsActive)
                return;
            // Hit-stop: its attacker's swing is paused, so its window waits too (it would otherwise run out during the pause).
            if (HitStop.IsPaused(owner))
            {
                activeUntil += Time.deltaTime;
                return;
            }
            CheckHits();
        }

        void CheckHits()
        {
            // Online, each hit is detected on exactly one machine (see ICombatNetwork).
            if (!DamageSystem.SimulatesHitsFor(owner))
                return;

            // Characters move in Update; make sure the physics world sees where hurtboxes are right now.
            Physics.SyncTransforms();

            Vector3 worldCenter = transform.TransformPoint(center);
            Vector3 scale = transform.lossyScale;
            Vector3 halfExtents = new Vector3(
                Mathf.Abs(size.x * scale.x),
                Mathf.Abs(size.y * scale.y),
                Mathf.Abs(size.z * scale.z)) * 0.5f;

            int count = Physics.OverlapBoxNonAlloc(worldCenter, halfExtents, overlaps, Quaternion.identity,
                CombatLayers.HurtboxMask, QueryTriggerInteraction.Collide);

            for (int i = 0; i < count; i++)
            {
                if (!overlaps[i].TryGetComponent(out Hurtbox hurtbox) || hurtbox.Owner == null)
                    continue;
                if (hurtbox.OwnerObject == owner)
                    continue; // never hit yourself
                if (team != Team.Neutral && hurtbox.Team == team)
                    continue; // no friendly fire
                if (alreadyHit.Contains(hurtbox.Owner))
                    continue;

                Vector2 toTarget = hurtbox.transform.position - owner.transform.position;
                Vector2 direction = new Vector2(toTarget.x >= 0f ? 1f : -1f, 0f);
                var info = new DamageInfo(swingDamage, direction, swingKnockback, team, owner, swingAttack, shock: swingShock,
                    breaksGuard: swingBreaksGuard);
                // Asked before the hit: an enemy may turn or drop its shield because of it.
                bool blocked = hurtbox.Owner is Health targetHealth && targetHealth.WouldBlock(info);

                // A target that is dodging isn't marked as hit, so the swing can still connect
                // if its invulnerability ends while the hitbox is active.
                if (DamageSystem.Apply(hurtbox, info))
                {
                    alreadyHit.Add(hurtbox.Owner);
                    if (!blocked)
                        Hit?.Invoke(hurtbox, info); // a blocked launcher doesn't launch, and gives no charge
                }
            }
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            Gizmos.color = IsActive ? new Color(1f, 0.2f, 0.2f, 0.9f) : new Color(1f, 0.6f, 0.2f, 0.35f);
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.identity, transform.lossyScale);
            Gizmos.DrawWireCube(center, size);
            Gizmos.matrix = Matrix4x4.identity;
        }

        [ContextMenu("Test: activate for 0.1 s (Play mode)")]
        void TestActivate()
        {
            if (Application.isPlaying)
                Activate(0.1f);
        }
#endif
    }
}
