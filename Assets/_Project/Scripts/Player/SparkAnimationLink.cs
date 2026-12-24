using Metroidvania.Combat;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Player
{
    /// <summary>
    /// Feeds Spark's real movement to her model's <see cref="SparkAnimator"/> every frame: what the player
    /// presses, the velocity, whether she is on the ground, and when a ground dodge starts.
    /// Where Spark is controlled, it reads the controller directly. On the partner's screen (online) the
    /// controller doesn't run, so it measures the velocity from how the synced position moves and reads
    /// the synced state instead. SparkAnimator turns the model; the controller leaves the facing to it.
    /// </summary>
    [DefaultExecutionOrder(100)] // after PlayerController has moved her this frame
    [RequireComponent(typeof(PlayerController))]
    [DisallowMultipleComponent]
    public class SparkAnimationLink : MonoBehaviour
    {
        const float InputDeadzone = 0.1f;

        [Tooltip("The SparkAnimator on the model (under Visual).")]
        [SerializeField] SparkAnimator model;

        PlayerController controller;
        PlayerCombat combat;
        Vector3 lastPosition;
        Vector2 remoteVelocity;
        PlayerStateId lastState;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            combat = GetComponent<PlayerCombat>();
            if (model == null)
                model = GetComponentInChildren<SparkAnimator>(true);
        }

        void OnEnable()
        {
            lastPosition = transform.position;
            remoteVelocity = Vector2.zero;
            if (model != null)
                model.SnapFacing(controller.Facing);
            if (combat != null)
                combat.AnimationRequested += OnAnimationRequested;
        }

        void OnDisable()
        {
            if (combat != null)
                combat.AnimationRequested -= OnAnimationRequested;
        }

        // Each attack (and each step of a combo, and each part of the air slam) plays its clip, fitted to its
        // timing. No clip yet: nothing happens here and the slash placeholder shows the attack.
        void OnAnimationRequested(string clip, float duration)
        {
            if (model == null)
                return;
            model.SnapFacing(controller.Facing); // the player may turn between attacks; face that way now
            model.PlayAttack(clip, duration);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (model == null || dt <= 0f)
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

            // Direction: what the player presses (here) or the way she moves (on the partner's screen).
            int facing = controller.Facing;
            float direction = 0f;
            if (CanSteer(state))
            {
                if (local)
                {
                    float x = controller.LastInput.Move.x;
                    if (Mathf.Abs(x) > InputDeadzone)
                        direction = Mathf.Sign(x);
                }
                else if (Mathf.Abs(velocity.x) > 0.5f)
                    direction = facing;
            }

            // Turned without running (e.g. a tap the other way, or the partner's turn): just face that way.
            if (direction == 0f && model.Facing != facing)
                model.SnapFacing(facing);

            if (state == PlayerStateId.Dodge && lastState != PlayerStateId.Dodge && grounded)
                model.Dash();

            // The attack was cut short (dodge, hit, jump cancel, landing): back to the movement clips.
            if (state != PlayerStateId.Attack && model.IsAttacking)
                model.StopAttack();

            // Cut Through: the arc cutter glows while charging and cutting (on every screen).
            model.SetPower(state == PlayerStateId.Cut);

            model.SetMotion(direction, velocity, grounded);
            lastState = state;
        }

        /// <summary>States where the stick moves her; in the others (healing, getting hit...) she stands her ground.</summary>
        static bool CanSteer(PlayerStateId state) =>
            state is PlayerStateId.Idle or PlayerStateId.Run or PlayerStateId.Jump or PlayerStateId.Fall
                or PlayerStateId.Dodge or PlayerStateId.AirDash;

        /// <summary>On the partner's screen there is no ground probe, so guess from the synced state.</summary>
        static bool LooksGrounded(PlayerStateId state, Vector2 velocity) => state switch
        {
            PlayerStateId.Idle or PlayerStateId.Run or PlayerStateId.Heal or PlayerStateId.Brace or PlayerStateId.Dead => true,
            PlayerStateId.Dodge or PlayerStateId.Attack or PlayerStateId.Hurt => Mathf.Abs(velocity.y) < 0.5f,
            _ => false,
        };
    }
}
