using Metroidvania.Combat;
using Metroidvania.Input;
using Metroidvania.Player;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Spark's Power Surge (GDD section 4): an electric bolt straight ahead that powers circuits at range (power nodes for
    /// doors, lifts, conveyors) and stings enemies. Hold Ability (Q / RT) to charge, on the ground or in the air, and let go
    /// to fire. The longer the hold, the bigger the bolt:
    ///  - phase 1, a tap (fires 0.35 s after the press): small bolt, base damage;
    ///  - phase 2, held 0.6 s: bigger, x2.5 damage;
    ///  - phase 3, held 1.4 s (kept until release): big, x5 damage, goes through enemies, and throws Spark back.
    /// While charging he stands still on the ground, or hangs in the air sinking slowly. With his model, the bolt leaves the
    /// cutter's tip on the frame the clip fires it (SparkAnimator.SurgeFired); without one it uses the same timing.
    /// A dodge cuts it short at any moment (no bolt if it hasn't left yet). Cooldown and cost come from the ability asset.
    /// </summary>
    public class PowerSurgeAbility : AbilityBehaviour, IHeldMove
    {
        const byte StartEvent = 1;        // partner's machine: he starts charging
        const byte ReleaseEvent = 10;     // + phase: he let go

        // The clips' timing (Spark_timing_table.md). Held this long: a tap fires from here on, and where the phases begin.
        const float TapTime = 0.28f, Phase2At = 0.60f, Phase3At = 1.40f;
        static readonly float[] ShotAt = { 0f, 0.07f, 0.08f, 0.10f };           // seconds into each Fire clip
        static readonly float[] FireLength = { 0f, 0.60f, 0.85f, 1.20f };       // Fire1..3 on the ground
        static readonly float[] AirFireLength = { 0f, 0.50f, 0.65f, 0.85f };    // Air_Fire1..3
        static readonly Vector2[] Muzzle = { default, new(0.97f, 1.30f), new(1.10f, 1.29f), new(1.17f, 1.18f) };
        static readonly Vector2[] AirMuzzle = { default, new(1.07f, 1.43f), new(1.10f, 1.50f), new(1.13f, 1.53f) };

        [SerializeField] PowerBolt boltPrefab;
        [SerializeField, Min(1f)] float boltSpeed = 22f;
        [SerializeField, Min(1f)] float boltRange = 10f;
        [Tooltip("Phase 1 damage. Phase 2 does x2.5 and phase 3 x5 (rounded up).")]
        [SerializeField, Min(1)] int damage = 1;
        [Tooltip("What the bolt can hit: walls, power nodes (Default) and enemy hurtboxes.")]
        [SerializeField] LayerMask hitLayers;
        [SerializeField] AudioClip fireClip;
        [SerializeField] Color sparkColor = new(0.55f, 0.95f, 1f);

        [Header("Phases")]
        [Tooltip("Highest phase he can reach, 1 to 3 (for upgrades later).")]
        [SerializeField, Range(1, 3)] int maxPhase = 3;
        [Tooltip("Bolt diameter for phases 1, 2 and 3, in metres.")]
        [SerializeField] Vector3 boltSize = new(0.25f, 0.5f, 0.9f);
        [Tooltip("Damage multiplier for phases 1, 2 and 3.")]
        [SerializeField] Vector3 damageScale = new(1f, 2.5f, 5f);
        [Tooltip("Phase 3 goes through enemies.")]
        [SerializeField] bool phase3Pierces = true;
        [Tooltip("Fired in the air, he is thrown back at this speed (m/s) for phases 1, 2 and 3.")]
        [SerializeField] Vector3 airRecoil = new(1.5f, 3.5f, 6f);
        [Tooltip("Phase 3 on the ground pushes him back this far, in metres, from 0.10 to 0.40 s into the shot.")]
        [SerializeField, Min(0f)] float groundRecoil3 = 0.5f;

        SparkAnimator model;

        // Where the character is controlled: the held move.
        bool active, charging, fired, firedInAir;
        int phase;
        float fireStart, boltAt, endAt, cancelAt;

        // The partner's copy.
        bool remoteActive, remoteFired;
        int remotePhase;
        float remoteStartedAt, remoteBoltAt;

        void Reset()
        {
            hitLayers = LayerMask.GetMask("Default", "Ground", "Hurtbox");
        }

        protected override void Awake()
        {
            base.Awake();
            model = GetComponentInChildren<SparkAnimator>(true);
            if (model != null)
                model.MaxSurgePhase = maxPhase;
        }

        void OnEnable()
        {
            if (model != null)
                model.SurgeFired += OnModelFired;
        }

        void OnDisable()
        {
            if (model != null)
                model.SurgeFired -= OnModelFired;
        }

        bool Local => Player != null && Player.isActiveAndEnabled;

        // ------------------------------------------------------------------ ability

        public override bool WantsActivation(in PlayerInputFrame input) =>
            input.AbilityPressed && boltPrefab != null && Player.CanStartCast(allowAir: true);

        public override void Activate(in PlayerInputFrame input)
        {
            if (!Player.EnterHeldMove(this, allowAir: true))
                return;
            active = charging = true;
            fired = false;
            phase = 0;
            if (model != null)
            {
                model.MaxSurgePhase = maxPhase;
                model.StartPowerSurge(Player.Facing);
            }
            SendRemoteEvent(StartEvent);
        }

        // ------------------------------------------------------------------ IHeldMove (the Surge state asks)

        public bool Charging => active && charging;

        public bool Cancellable => active && fired && !charging && cancelAtReached;
        bool cancelAtReached;

        public float Push { get; private set; }

        public bool Step(in PlayerInputFrame input, float time)
        {
            if (!active)
                return true;

            if (charging)
            {
                if (input.AbilityHeld)
                    return false;
                // Let go: the phase is how long he held it. The shot comes at once, or after a tap at the tap time.
                charging = false;
                int held = time >= Phase3At ? 3 : time >= Phase2At ? 2 : 1;
                int shown = model != null ? model.ReleasePowerSurge() : 0;
                phase = Mathf.Min(maxPhase, shown > 0 ? shown : held);
                fireStart = Mathf.Max(time, TapTime);
                boltAt = fireStart + ShotAt[phase];
                bool grounded = Player.IsGrounded;
                firedInAir = !grounded;
                endAt = fireStart + (grounded ? FireLength[phase] : AirFireLength[phase]);
                cancelAt = boltAt + (phase == 3 && grounded ? 0.32f : 0.15f);
                SendRemoteEvent((byte)(ReleaseEvent + phase));
                return false;
            }

            // Without a model (or if its clip was cut short) the bolt still leaves on time.
            if (!fired && time >= boltAt + (model != null ? 0.1f : 0f))
                Fire(phase, showOnly: false);

            cancelAtReached = time >= cancelAt;
            // Phase 3 on the ground throws him back: 0.5 m between 0.10 and 0.40 s into the shot.
            float intoShot = time - fireStart;
            Push = phase == 3 && !firedInAir && intoShot >= 0.10f && intoShot < 0.40f ? -Player.Facing * groundRecoil3 / 0.30f : 0f;
            return time >= endAt;
        }

        public void Ended()
        {
            active = charging = false;
            cancelAtReached = false;
            Push = 0f;
        }

        // ------------------------------------------------------------------ the bolt

        void OnModelFired(int modelPhase)
        {
            if (Local)
            {
                if (active && !charging && !fired)
                    Fire(phase, showOnly: false);
            }
            else if (remoteActive && remotePhase > 0 && !remoteFired)
            {
                remoteFired = true;
                Fire(remotePhase, showOnly: true);
            }
        }

        void Fire(int shotPhase, bool showOnly)
        {
            if (!showOnly)
                fired = true;
            if (boltPrefab == null || shotPhase < 1)
                return;
            int facing = Player.Facing;
            bool grounded = Player.IsGrounded;
            Vector2 offset = grounded ? Muzzle[shotPhase] : AirMuzzle[shotPhase];
            Vector3 start = transform.position + new Vector3(offset.x * facing, offset.y, 0f);
            if (model != null)
            {
                // From the cutter's tip, where the clip has it on this frame (if it is in front of him).
                Vector3 tip = model.CutterPosition;
                if ((tip.x - transform.position.x) * facing > 0.2f)
                    start = new Vector3(tip.x, tip.y, transform.position.z);
            }

            int i = shotPhase - 1;
            int shotDamage = Mathf.Max(1, Mathf.CeilToInt(damage * damageScale[i] - 0.001f));
            PowerBolt bolt = Instantiate(boltPrefab, start, Quaternion.identity);
            bolt.Launch(new Vector2(facing, 0f), boltSpeed, boltRange, shotDamage, gameObject, hitLayers, sparkColor, showOnly,
                boltSize[i] * 0.5f, phase3Pierces && shotPhase >= 3);

            if (!showOnly && !grounded)
            {
                firedInAir = true;
                Player.Push(-facing * airRecoil[i]);
            }
            else if (!showOnly)
                firedInAir = false;

            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
            {
                feedback.PlaySfx(fireClip, 0.6f + 0.15f * shotPhase, 1.15f - 0.12f * shotPhase);
                if (shotPhase >= 3 && Local)
                    feedback.ShakeCamera(0.25f);
            }
        }

        // ------------------------------------------------------------------ the partner's copy

        public override void OnRemoteEvent(byte code)
        {
            if (code == StartEvent)
            {
                remoteActive = true;
                remoteFired = false;
                remotePhase = 0;
                remoteStartedAt = Time.time;
                if (model != null)
                {
                    model.MaxSurgePhase = maxPhase;
                    model.StartPowerSurge(Player.Facing);
                }
                return;
            }
            if (code > ReleaseEvent && code <= ReleaseEvent + 3 && remoteActive)
            {
                remotePhase = code - ReleaseEvent;
                if (model != null)
                    model.ReleasePowerSurge();
                remoteBoltAt = Mathf.Max(Time.time, remoteStartedAt + TapTime) + ShotAt[remotePhase];
            }
        }

        void Update()
        {
            if (!remoteActive || Local)
                return;
            // The shot didn't come from the clip in time (or he has no model): show it anyway, unless he dodged out.
            if (remotePhase > 0 && !remoteFired && Time.time >= remoteBoltAt + 0.15f)
            {
                remoteFired = true;
                if (Player.ObservedState == PlayerStateId.Surge)
                    Fire(remotePhase, showOnly: true);
            }
            // Done, or cut short: stop waiting.
            if (Time.time - remoteStartedAt > 1.5f && Player.ObservedState != PlayerStateId.Surge)
                remoteActive = false;
        }
    }
}
