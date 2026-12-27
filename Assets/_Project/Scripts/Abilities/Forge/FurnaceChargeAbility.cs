using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.Input;
using Metroidvania.Player.States;
using Metroidvania.World;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Forge's Furnace Charge (full game ability): a shoulder dash on Ability 2 (R / RB). A short wind-up, then about
    /// 6 m straight ahead, on the ground or in the air. <see cref="WeakWall"/>s in the way shatter and the dash carries
    /// on; enemies it passes through take a heavy hit; a solid wall stops it.
    /// Online the charging player's machine breaks walls at once (the host makes it official) and detects the hits
    /// (the host checks them).
    /// </summary>
    public class FurnaceChargeAbility : AbilityBehaviour
    {
        static readonly Collider[] Overlaps = new Collider[16];

        [Tooltip("Seconds of wind-up, held in place.")]
        [SerializeField, Min(0f)] float windup = 0.12f;
        [SerializeField, Min(1f)] float speed = 18f;
        [Tooltip("Seconds the dash lasts. Distance = speed x duration (default about 6.3 m).")]
        [SerializeField, Min(0.05f)] float duration = 0.35f;
        [SerializeField, Min(1)] int damage = 3;
        [SerializeField, Min(0f)] float knockback = 14f;
        [Tooltip("Trail shown while charging (also on the partner's screen).")]
        [SerializeField] TrailRenderer trail;
        [SerializeField] AudioClip chargeClip;

        readonly HashSet<IDamageable> hitThisCharge = new();
        float sinceStart;

        public override bool WantsActivation(in PlayerInputFrame input) => input.Ability2Pressed && Player.CanStartShoulderCharge;

        public override void Activate(in PlayerInputFrame input)
        {
            if (!Player.EnterShoulderCharge(windup, speed, duration))
                return;
            hitThisCharge.Clear();
            sinceStart = 0f;
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
            {
                feedback.ShakeCamera(0.15f);
                if (chargeClip != null)
                    feedback.PlaySfx(chargeClip, 0.8f, 0.75f);
            }
        }

        // Runs every step before the character moves: clear walls just ahead and hit enemies in the way.
        public override void Tick(in PlayerInputFrame input, float dt)
        {
            if (Player.State != PlayerStateId.ShoulderCharge)
                return;
            sinceStart += dt;
            if (sinceStart + dt < windup)
                return; // still winding up on the spot: nothing breaks yet
            SmashWallsAhead(speed * Mathf.Max(dt, 1f / 60f) + 0.25f);
            HitEnemies();
        }

        void SmashWallsAhead(float lookAhead)
        {
            Bounds body = BodyBounds();
            int facing = Player.Facing;
            var center = new Vector3(body.center.x + facing * (body.extents.x + lookAhead * 0.5f), body.center.y, 0f);
            var halfExtents = new Vector3(lookAhead * 0.5f, body.extents.y * 0.9f, 1.5f);
            int count = Physics.OverlapBoxNonAlloc(center, halfExtents, Overlaps, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                WeakWall wall = WeakWall.FindIntact(Overlaps[i]);
                if (wall != null)
                    wall.Smash();
            }
        }

        void HitEnemies()
        {
            if (!DamageSystem.SimulatesHitsFor(gameObject))
                return; // online: the charging player's machine detects its hits
            Bounds body = BodyBounds();
            int facing = Player.Facing;
            var center = new Vector3(body.center.x + facing * 0.3f, body.center.y, 0f);
            var halfExtents = new Vector3(body.extents.x + 0.4f, body.extents.y, 1f);
            int count = Physics.OverlapBoxNonAlloc(center, halfExtents, Overlaps, Quaternion.identity, CombatLayers.HurtboxMask,
                QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (!Overlaps[i].TryGetComponent(out Hurtbox hurtbox) || hurtbox.Owner == null || hurtbox.OwnerObject == gameObject)
                    continue;
                if (hurtbox.Team == Team.Players || !hitThisCharge.Add(hurtbox.Owner))
                    continue; // never the partner, and each enemy once per charge
                DamageSystem.Apply(hurtbox, new DamageInfo(damage, new Vector2(facing, 0f), knockback, Team.Players, gameObject));
            }
        }

        Bounds BodyBounds() =>
            TryGetComponent(out CapsuleCollider capsule) ? capsule.bounds : new Bounds(transform.position + Vector3.up, new Vector3(1f, 2f, 1f));

        void LateUpdate()
        {
            if (trail != null)
                trail.emitting = Player != null && Player.ObservedState == PlayerStateId.ShoulderCharge;
        }
    }
}
