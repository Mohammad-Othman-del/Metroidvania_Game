using System.Collections.Generic;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Flame Turret: same aiming as the Sentry Turret, but it sweeps fire. During the orange warning its nozzle turns to one
    /// side of the player; then it breathes fire and swings across to the other side. Get out of reach, dodge through the
    /// flame, or let Forge block it with Shield Brace (facing the turret). Walls stop the fire.
    /// Mounting and aiming are in <see cref="TurretBase"/>. The host decides who is burned; everyone sees the flame.
    /// </summary>
    public class FlameTurret : TurretBase
    {
        static readonly Collider[] Overlaps = new Collider[8];

        [Header("Flame (damage, warning and rest time are in its data)")]
        [Tooltip("How far the fire reaches from the head.")]
        [SerializeField, Min(1f)] float flameLength = 5.5f;
        [SerializeField, Min(0.1f)] float flameWidth = 0.6f;
        [Tooltip("Degrees from the start to the end of the sweep.")]
        [SerializeField, Range(10f, 170f)] float sweepAngle = 80f;
        [Tooltip("Seconds one sweep takes.")]
        [SerializeField, Min(0.2f)] float sweepTime = 1.5f;
        [Tooltip("Child of the barrel, 1 m long along +X. Stretched to the fire's length.")]
        [SerializeField] Transform flame;
        [SerializeField] AudioClip flameClip;

        readonly HashSet<Hurtbox> burned = new();
        float sweepFrom; // degrees from straight out
        float sweepTo;
        int side = 1;
        bool wasBurning;

        protected override float WantedAngle => state == State.Telegraph ? RestAngle + sweepFrom : base.WantedAngle;

        protected override bool CanHit(Health player) =>
            Vector2.Distance(head.position, CenterOf(player)) <= flameLength && base.CanHit(player);

        protected override void BeginAttack()
        {
            float middle = Mathf.DeltaAngle(RestAngle, AngleTo(head.position, CenterOf(target)));
            side = -side; // starts on the other side each time
            sweepFrom = Mathf.Clamp(middle - side * sweepAngle * 0.5f, -maxTurn, maxTurn);
            sweepTo = Mathf.Clamp(middle + side * sweepAngle * 0.5f, -maxTurn, maxTurn);
            burned.Clear();
        }

        protected override void Attack()
        {
            AimAngle = RestAngle + Mathf.Lerp(sweepFrom, sweepTo, stateTime / sweepTime);
            BurnPlayers();
            if (stateTime >= sweepTime)
                Rest();
        }

        /// <summary>Everyone the flame touches is burned once per sweep. Dodging through it is safe.</summary>
        void BurnPlayers()
        {
            Physics.SyncTransforms(); // characters move in Update
            float length = Reach(AimAngle);
            Vector3 center = head.position + (Vector3)DirectionOf(AimAngle) * (length * 0.5f);
            int count = Physics.OverlapBoxNonAlloc(center, new Vector3(length * 0.5f, flameWidth * 0.5f, 1f), Overlaps,
                Quaternion.Euler(0f, 0f, AimAngle), CombatLayers.HurtboxMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (!Overlaps[i].TryGetComponent(out Hurtbox hurtbox) || hurtbox.Team != Team.Players || burned.Contains(hurtbox))
                    continue;
                // The side the turret is on, like its shots: Shield Brace blocks it if Forge faces that side.
                float away = hurtbox.transform.position.x >= transform.position.x ? 1f : -1f;
                if (DamageSystem.Apply(hurtbox, new DamageInfo(data.AttackDamage, new Vector2(away, 0f), data.AttackKnockback, Team.Enemies, gameObject)))
                    burned.Add(hurtbox);
            }
        }

        /// <summary>How far the fire gets in this direction before a wall stops it.</summary>
        float Reach(float angle) =>
            Physics.Raycast(head.position, DirectionOf(angle), out RaycastHit hit, flameLength, solidLayers, QueryTriggerInteraction.Ignore)
                ? hit.distance
                : flameLength;

        // ------------------------------------------------------------------ looks (every machine)

        protected override void ShowState(State s)
        {
            bool burning = s == State.Attack;
            if (flame != null)
                flame.gameObject.SetActive(burning);
            CombatFeedback feedback = CombatFeedback.Instance;
            if (burning && !wasBurning && feedback != null && flameClip != null && AttackWarning.IsNearCamera(transform.position, 20f))
                feedback.PlaySfx(flameClip, 0.7f, 0.6f);
            wasBurning = burning;
        }

        public override void ShowAim(float angle)
        {
            base.ShowAim(angle);
            if (flame == null || !flame.gameObject.activeInHierarchy)
                return;
            float flicker = 1f + 0.18f * Mathf.Sin(Time.time * 45f);
            flame.localScale = new Vector3(Mathf.Max(0.1f, Reach(angle) - flame.localPosition.x), flicker, 1f);
        }
    }
}
