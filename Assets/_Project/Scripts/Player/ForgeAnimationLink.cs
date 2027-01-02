using System;
using Metroidvania.Abilities;
using Metroidvania.Combat;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Player
{
    /// <summary>
    /// Feeds Forge's real movement to his model's <see cref="ForgeAnimator"/> every frame, the same way SparkAnimationLink
    /// does for Spark: the direction pressed, the velocity, whether he is on the ground, attacks, dashes, hits, going down
    /// and getting up. Shield Brace, Ground Slam and Furnace Charge follow his movement state, Heat Shield its timer;
    /// Heavy Throw starts its own clips and this keeps the crate held up afterwards.
    /// On the partner's screen (online) the controller doesn't run, so it uses the synced state and measures the velocity
    /// from how the synced position moves.
    /// </summary>
    [DefaultExecutionOrder(100)] // after PlayerController has moved him this frame
    [RequireComponent(typeof(PlayerController))]
    [DisallowMultipleComponent]
    public class ForgeAnimationLink : MonoBehaviour
    {
        const float InputDeadzone = 0.1f;
        const float LiftClipLength = 1.5f;
        const float ThrowOver = 1f;          // seconds into the throw from which he can act again
        const float SmashShown = 0.35f;      // running into a solid wall shows at least this long
        const float RemoteStateGrace = 0.25f; // online, a clip can start this long before its state arrives

        // What is left of an ability's clip once he can act again: it plays on only while he stands and does nothing.
        static readonly string[] Endings =
        {
            "ShieldBrace_End", "HeatShield_", "HeavyThrow_", "FurnaceCharge_Smash", "FurnaceCharge_Stop", "ChargedFists_Receive",
        };

        [Tooltip("The ForgeAnimator on the model (under Visual).")]
        [SerializeField] ForgeAnimator model;

        PlayerController controller;
        PlayerCombat combat;
        Health health;
        PlayerLife life;
        HeavyThrowAbility heavyThrow;
        HeatShieldAbility heatShield;
        ChargedFistsAbility fists;
        Vector3 lastPosition;
        Vector2 remoteVelocity;
        PlayerStateId lastState;
        bool wasShielded;

        public ForgeAnimator Model => model;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            combat = GetComponent<PlayerCombat>();
            health = GetComponent<Health>();
            life = GetComponent<PlayerLife>();
            heavyThrow = GetComponent<HeavyThrowAbility>();
            heatShield = GetComponent<HeatShieldAbility>();
            fists = GetComponent<ChargedFistsAbility>();
            if (model == null)
                model = GetComponentInChildren<ForgeAnimator>(true);
        }

        void OnEnable()
        {
            lastPosition = transform.position;
            remoteVelocity = Vector2.zero;
            lastState = controller.ObservedState;
            if (model != null)
                model.SnapFacing(controller.Facing);
            if (combat != null)
                combat.AnimationRequested += OnAnimationRequested;
            if (health != null)
            {
                health.Damaged += OnDamaged;
                health.Blocked += OnBlocked;
            }
            if (life != null)
                life.StateChanged += OnLifeChanged;
            if (fists != null)
                fists.ReceiveStarted += OnReceiveStarted;
        }

        void OnDisable()
        {
            if (combat != null)
                combat.AnimationRequested -= OnAnimationRequested;
            if (health != null)
            {
                health.Damaged -= OnDamaged;
                health.Blocked -= OnBlocked;
            }
            if (life != null)
                life.StateChanged -= OnLifeChanged;
            if (fists != null)
                fists.ReceiveStarted -= OnReceiveStarted;
        }

        // ------------------------------------------------------------------ moments

        // Each combo step plays its clip, fitted to its timing, facing like the hitbox.
        void OnAnimationRequested(string clip, float duration)
        {
            if (model != null)
                model.PlayAttack(clip, duration, controller.Facing);
        }

        // A hit, on every machine. A lethal one goes straight to the knock-down.
        void OnDamaged(DamageInfo info)
        {
            if (model == null || health.IsDead || (life != null && life.State != LifeState.Alive))
                return;
            bool fromBehind = info.Direction.x * model.Facing > 0.01f; // pushed the way he faces
            model.Hit(PlayerController.IsHeavyHit(info), fromBehind);
        }

        void OnBlocked(DamageInfo info)
        {
            if (model != null)
                model.BraceHit(); // only does something while he braces
        }

        void OnLifeChanged(LifeState previous, LifeState next)
        {
            if (model == null)
                return;
            switch (next)
            {
                case LifeState.Downed:
                    model.KnockDown();
                    break;
                case LifeState.Respawning:
                    model.Die(); // from lying down it takes 1.6 s; the respawn waits a little longer
                    break;
                case LifeState.Alive when previous == LifeState.Respawning:
                    model.Respawn();
                    model.SnapFacing(controller.Facing);
                    break;
                case LifeState.Alive when previous == LifeState.Downed:
                    model.GetUp(); // the controller keeps him down (and safe) while he stands up
                    break;
            }
        }

        // Spark sends current into his gauntlets: standing still, he turns to Spark and holds them out. It is only a pose:
        // moving ends it, and he is charged either way.
        void OnReceiveStarted(Vector3 from)
        {
            if (model == null || model.IsAttacking || model.IsDown || controller.ObservedState != PlayerStateId.Idle)
                return;
            int towards = from.x >= transform.position.x ? 1 : -1;
            if (controller.isActiveAndEnabled)
                controller.ShowFacing(towards);
            model.ReceiveCharge(towards);
        }

        // ------------------------------------------------------------------ every frame

        void Update()
        {
            float dt = Time.deltaTime;
            if (model == null || dt <= 0f)
                return;
            // Hit-stop: the model holds its pose (its animator doesn't run) and picks up where it was afterwards.
            bool paused = HitStop.IsPaused(gameObject);
            if (model.enabled == paused)
                model.enabled = !paused;
            if (paused)
                return;

            bool local = controller.isActiveAndEnabled;
            PlayerStateId state = controller.ObservedState;

            Vector2 velocity;
            if (local)
                velocity = controller.Velocity;
            else
            {
                Vector2 measured = (transform.position - lastPosition) / dt;
                remoteVelocity = Vector2.Lerp(remoteVelocity, measured, 1f - Mathf.Exp(-20f * dt)); // smooth out network steps
                velocity = remoteVelocity;
            }
            lastPosition = transform.position;

            bool grounded = local ? controller.IsGrounded : LooksGrounded(state, velocity);
            int facing = controller.Facing;

            if (state != lastState)
                OnStateChanged(lastState, state, velocity, grounded, facing, local);

            // The hero landing (a fall of more than 6 m): the controller holds him in place for its first moment.
            if (local)
                controller.HardLandingHeld = model.IsLandingHard;

            // Direction: what the player presses (here) or the way he moves (on the partner's screen).
            float direction = 0f;
            bool steering = CanSteer(state);
            if (steering)
            {
                if (local)
                {
                    float x = controller.LastInput.Move.x;
                    if (Mathf.Abs(x) > InputDeadzone)
                        direction = Mathf.Sign(x);
                }
                else if (Mathf.Abs(velocity.x) > 0.5f && !(velocity.x * facing < 0f && model.Clip != null
                         && model.Clip.StartsWith("Dash_Back", StringComparison.Ordinal)))
                    direction = facing; // landing from the backward dash he still moves backwards: that is not running
                else if (state == PlayerStateId.Run && model.Clip != null && model.Clip.StartsWith("Turn_", StringComparison.Ordinal))
                    direction = facing; // sliding round, his speed passes through 0: he is turning, not stopping
            }

            // A clip the current state doesn't own was cut short (dodge, jump, landing, moving out of a move): back to
            // the movement clips.
            if (model.IsAttacking && !StateKeepsClip(state, direction, local))
                model.StopAttack();

            LastingMoves(state, direction, grounded, facing);

            // Turned without running (a tap the other way, or the partner's turn): just face that way. Never in the
            // middle of a clip (it faces the way it started) or while he is down.
            if (steering && direction == 0f && model.Facing != facing && !model.IsAttacking && !model.IsDown)
                model.SnapFacing(facing);

            model.SetMotion(direction, velocity, grounded);
            lastState = state;
        }

        void OnStateChanged(PlayerStateId from, PlayerStateId to, Vector2 velocity, bool grounded, int facing, bool local)
        {
            bool onFoot = grounded && to is PlayerStateId.Idle or PlayerStateId.Run;
            if (from == PlayerStateId.Brace && onFoot)
                model.EndBrace();
            else if (from == PlayerStateId.ShoulderCharge && onFoot)
            {
                // Stopped by a solid wall, or simply at the end of the run. The partner's screen can't tell: he brakes there.
                if (local && controller.Motor.WallDirection == facing)
                    model.ChargeSmash();
                else
                    model.StopCharge();
            }

            switch (to)
            {
                case PlayerStateId.Dodge: // in the air the model plays Dash_Air by itself
                    if (grounded && controller.IsDodgingBack)
                        model.DashBack(facing);
                    else
                        model.Dash();
                    break;
                case PlayerStateId.Slam:
                    model.SetMotion(0f, velocity, false); // the slam always starts in the air, also where that is only a guess
                    model.GroundSlam(facing);
                    break;
                case PlayerStateId.Dead:
                    model.KnockDown();
                    break;
            }
        }

        /// <summary>
        /// The abilities that last: raised or started here, and again if a hit held the clip back for a moment. Also ends the
        /// ones that are over.
        /// </summary>
        void LastingMoves(PlayerStateId state, float direction, bool grounded, int facing)
        {
            if (state == PlayerStateId.Brace && !model.IsBracing)
                model.StartBrace(facing);
            else if (state == PlayerStateId.ShoulderCharge && model.Holding != ForgeAnimator.Stance.Charge)
                model.StartCharge(facing);

            // Heavy Throw: the lift ends in the carrying pose by itself; after a jump, a dash or a hit he goes back to it.
            bool carrying = heavyThrow != null && heavyThrow.IsCarrying;
            string clip = model.Clip;
            if (carrying && CanCarryIn(state))
            {
                bool throwing = clip == "HeavyThrow_Throw" && model.ClipTime < ThrowOver;
                bool wrongWay = clip == "HeavyThrow_Hold" && direction == 0f && model.Facing != facing;
                if (!throwing && (!model.IsCarrying || wrongWay))
                    model.CarryLoad(facing);
            }
            else if (!carrying && model.IsCarrying && !(clip == "HeavyThrow_Lift" && model.ClipTime < LiftClipLength - 0.05f))
                model.StopAttack(); // set down, or the crate was never lifted

            // Heat Shield: he closes up only while he stands; moving, he runs as usual with the shell around him.
            bool shielded = heatShield != null && heatShield.IsActive;
            if (shielded && !wasShielded && grounded && direction == 0f && state == PlayerStateId.Idle && !model.IsAttacking)
                model.StartHeatShield(facing);
            else if (!shielded && wasShielded)
                model.EndHeatShield(); // only does something while he is still closed up
            wasShielded = shielded;
        }

        /// <summary>Does this state keep the clip on the model playing (an attack, a move, a hit, lying down)?</summary>
        bool StateKeepsClip(PlayerStateId state, float direction, bool local)
        {
            if (state is PlayerStateId.Attack or PlayerStateId.Cast or PlayerStateId.Brace or PlayerStateId.Slam
                or PlayerStateId.ShoulderCharge or PlayerStateId.Hurt or PlayerStateId.Dead)
                return true;
            if (model.IsCarrying && CanCarryIn(state))
                return true;

            string clip = model.Clip;
            if (clip == null || !Array.Exists(Endings, ending => clip.StartsWith(ending, StringComparison.Ordinal)))
                return false;
            if (!local && model.ClipTime < RemoteStateGrace)
                return true;
            if (state is not (PlayerStateId.Idle or PlayerStateId.Run))
                return false;
            return direction == 0f || (clip == "FurnaceCharge_Smash" && model.ClipTime < SmashShown);
        }

        /// <summary>States in which he keeps a crate over his head.</summary>
        static bool CanCarryIn(PlayerStateId state) =>
            state is PlayerStateId.Idle or PlayerStateId.Run or PlayerStateId.Jump or PlayerStateId.Fall or PlayerStateId.Heal;

        /// <summary>States where the stick moves him; in the others (healing, getting hit, a move...) he stands his ground.</summary>
        static bool CanSteer(PlayerStateId state) =>
            state is PlayerStateId.Idle or PlayerStateId.Run or PlayerStateId.Jump or PlayerStateId.Fall or PlayerStateId.Dodge;

        /// <summary>
        /// On the partner's screen the motor doesn't run: the synced state settles it where it can, otherwise a short look
        /// down for floor under his feet.
        /// </summary>
        bool LooksGrounded(PlayerStateId state, Vector2 velocity)
        {
            switch (state)
            {
                case PlayerStateId.Idle or PlayerStateId.Run or PlayerStateId.Heal or PlayerStateId.Brace or PlayerStateId.Dead
                    or PlayerStateId.HardLanding:
                    return true;
                case PlayerStateId.Jump:
                    return false;
            }
            if (velocity.y > 0.5f)
                return false;
            CharacterMotor motor = controller.Motor;
            LayerMask floor = motor != null ? motor.FloorLayers : (LayerMask)Physics.DefaultRaycastLayers;
            return Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down, 0.2f, floor, QueryTriggerInteraction.Ignore);
        }
    }
}
