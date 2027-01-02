using System;
using Metroidvania.Combat;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Player
{
    /// <summary>
    /// Feeds Spark's real movement to his model's <see cref="SparkAnimator"/> every frame: what the player presses, the
    /// velocity, whether he is on the ground, and the moments the clips must follow (attacks, dashes, wall cling, hits,
    /// going down, getting up, dying and respawning). Abilities play their own moves (Power Surge, Spike Throw, Cut
    /// Through, Charged Fists) on the model; this keeps those clips running while their state lasts and ends any clip
    /// that a state change cut short.
    /// Where Spark is controlled, it reads the controller directly. On the partner's screen (online) the controller
    /// doesn't run, so it measures the velocity from how the synced position moves and reads the synced state instead.
    /// Hits and life changes reach every machine through Health and PlayerLife.
    /// </summary>
    [DefaultExecutionOrder(100)] // after PlayerController has moved him this frame
    [RequireComponent(typeof(PlayerController))]
    [DisallowMultipleComponent]
    public class SparkAnimationLink : MonoBehaviour
    {
        const float InputDeadzone = 0.1f;

        [Tooltip("The SparkAnimator on the model (under Visual).")]
        [SerializeField] SparkAnimator model;

        PlayerController controller;
        PlayerCombat combat;
        Health health;
        PlayerLife life;
        Vector3 lastPosition;
        Vector2 remoteVelocity;
        PlayerStateId lastState;
        bool coilShown;

        public SparkAnimator Model => model;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            combat = GetComponent<PlayerCombat>();
            health = GetComponent<Health>();
            life = GetComponent<PlayerLife>();
            if (model == null)
                model = GetComponentInChildren<SparkAnimator>(true);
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
                health.Damaged += OnDamaged;
            if (life != null)
                life.StateChanged += OnLifeChanged;
        }

        void OnDisable()
        {
            if (combat != null)
                combat.AnimationRequested -= OnAnimationRequested;
            if (health != null)
                health.Damaged -= OnDamaged;
            if (life != null)
                life.StateChanged -= OnLifeChanged;
        }

        // Each attack (each step of a combo) plays its clip, fitted to its timing,
        // facing the same way as the hitbox. No clip yet: nothing happens here and the slash placeholder shows it.
        void OnAnimationRequested(string clip, float duration)
        {
            if (model != null)
                model.PlayAttack(clip, duration, controller.Facing);
        }

        // A hit (on every machine: mirrors hear about it from the host). A lethal one goes straight to the knock-down.
        // Pushed the way he faces = the blow came from behind: he is thrown forward.
        void OnDamaged(DamageInfo info)
        {
            if (model == null || health.IsDead || (life != null && life.State != LifeState.Alive))
                return;
            bool fromBehind = info.Direction.x * model.Facing > 0.01f;
            model.Hit(PlayerController.IsHeavyHit(info), fromBehind);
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
                    model.Die(); // from lying down it takes 1.7 s; the respawn waits a little longer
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
                OnStateChanged(lastState, state, grounded, facing);

            // The hero landing (a fall of more than 6 m): the controller holds him in place for its first moment.
            if (local)
                controller.HardLandingHeld = model.IsLandingHard;

            // Wall jump: he coils on the wall first (only seen where he is controlled; the partner sees the jump).
            bool coiling = local && controller.IsWallJumpCoiling;
            if (coiling && !coilShown)
                model.WallJump(facing);
            coilShown = coiling;

            // A clip the current state doesn't own was cut short (dodge, jump, landing, moving out of a move): back to
            // the movement clips.
            if (model.IsAttacking && !StateKeepsClip(state, grounded, model.Clip))
                model.StopAttack();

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
                else if (state == PlayerStateId.Run && model.IsChangingDirection)
                    direction = facing; // changing direction, his speed passes through 0: he is turning, not stopping
            }

            // Turned without running (a tap the other way, or the partner's turn): just face that way. Never in the
            // middle of a clip (it faces the way it started) or while he is down.
            if (steering && direction == 0f && model.Facing != facing && !model.IsAttacking && !model.IsDown)
                model.SnapFacing(facing);

            model.SetMotion(direction, velocity, grounded);
            lastState = state;
        }

        void OnStateChanged(PlayerStateId from, PlayerStateId to, bool grounded, int facing)
        {
            switch (to)
            {
                case PlayerStateId.Dodge: // in the air the model plays Dash_Air by itself
                    if (grounded && controller.IsDodgingBack)
                        model.DashBack(facing);
                    else
                        model.Dash();
                    break;
                case PlayerStateId.AirDash:
                    model.PlayMove("AirDash", facing);
                    break;
                case PlayerStateId.WallCling:
                    model.GrabWall(facing); // facing points away from the wall
                    break;
                case PlayerStateId.Dead:
                    model.KnockDown();
                    break;
            }
        }

        /// <summary>Does this state keep the clip on the model playing (an attack, a move, a hit, lying down)?</summary>
        static bool StateKeepsClip(PlayerStateId state, bool grounded, string clip) => state switch
        {
            PlayerStateId.Attack or PlayerStateId.Cast or PlayerStateId.Surge or PlayerStateId.Cut or PlayerStateId.WallCling
                or PlayerStateId.AirDash or PlayerStateId.Hurt or PlayerStateId.Dead => true,
            PlayerStateId.Idle => clip == "SpikeCatch", // catching the returning sword while standing
            // in the air: the wall jump's push-off, the air dash's recovery, and catching the sword
            PlayerStateId.Jump or PlayerStateId.Fall => !grounded && (clip == "WallJump" || clip == "AirDash" || clip == "SpikeCatch_Air"),
            _ => false,
        };

        /// <summary>States where the stick moves him; in the others (healing, getting hit, a move...) he stands his ground.</summary>
        static bool CanSteer(PlayerStateId state) =>
            state is PlayerStateId.Idle or PlayerStateId.Run or PlayerStateId.Jump or PlayerStateId.Fall
                or PlayerStateId.Dodge or PlayerStateId.AirDash;

        /// <summary>
        /// On the partner's screen the motor doesn't run: the synced state settles it where it can, otherwise a short look
        /// down for floor under his feet.
        /// </summary>
        bool LooksGrounded(PlayerStateId state, Vector2 velocity)
        {
            switch (state)
            {
                case PlayerStateId.Idle or PlayerStateId.Run or PlayerStateId.Heal or PlayerStateId.Brace or PlayerStateId.Dead
                    or PlayerStateId.Cut or PlayerStateId.HardLanding:
                    return true;
                case PlayerStateId.Jump or PlayerStateId.WallCling or PlayerStateId.AirDash:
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
