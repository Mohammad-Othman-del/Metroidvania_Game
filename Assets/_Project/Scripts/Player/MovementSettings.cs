using UnityEngine;

namespace Metroidvania.Player
{
    /// <summary>
    /// All the numbers that decide how a character moves. Forge and Spark each get their own asset.
    /// Jumps are described by height and time-to-apex; gravity and launch speed are derived from them.
    /// </summary>
    [CreateAssetMenu(menuName = "Metroidvania/Movement Settings", fileName = "SO_Movement_New")]
    public class MovementSettings : ScriptableObject
    {
        [Header("Run")]
        [Tooltip("Top horizontal speed in m/s.")]
        [Min(0f)] public float maxRunSpeed = 8f;
        [Tooltip("m/s² while speeding up on the ground.")]
        [Min(0f)] public float groundAcceleration = 80f;
        [Tooltip("m/s² while slowing down on the ground (no input).")]
        [Min(0f)] public float groundDeceleration = 90f;
        [Tooltip("m/s² while speeding up in the air.")]
        [Min(0f)] public float airAcceleration = 55f;
        [Tooltip("m/s² while slowing down in the air (no input).")]
        [Min(0f)] public float airDeceleration = 30f;
        [Tooltip("Acceleration multiplier when pushing against current motion, for snappy turns.")]
        [Min(1f)] public float turnMultiplier = 1.5f;
        [Tooltip("m/s² while turning round on the ground. Low = he slides. 0 = use turnMultiplier.")]
        [Min(0f)] public float groundTurnBrake = 0f;

        [Header("Jump")]
        [Tooltip("Apex height in metres of a full (held) jump.")]
        [Min(0.1f)] public float jumpHeight = 3.2f;
        [Tooltip("Seconds from take-off to the apex of a full jump.")]
        [Min(0.05f)] public float timeToApex = 0.38f;
        [Tooltip("Gravity multiplier while falling. Above 1 gives a snappier, less floaty fall.")]
        [Min(1f)] public float fallGravityMultiplier = 1.7f;
        [Tooltip("Gravity multiplier while rising with jump released. Higher = shorter tap jumps.")]
        [Min(1f)] public float jumpCutGravityMultiplier = 3f;
        [Tooltip("Terminal fall speed in m/s.")]
        [Min(0f)] public float maxFallSpeed = 22f;

        [Header("Forgiveness")]
        [Tooltip("Seconds after walking off a ledge during which a jump still works.")]
        [Min(0f)] public float coyoteTime = 0.1f;
        [Tooltip("Seconds a jump press is remembered before landing.")]
        [Min(0f)] public float jumpBufferTime = 0.12f;

        [Header("Ground")]
        [Tooltip("Steepest slope, in degrees, that counts as ground.")]
        [Range(0f, 89f)] public float maxSlopeAngle = 45f;
        [Tooltip("How far down the character is pulled to stay on slopes and small steps.")]
        [Min(0f)] public float groundSnapDistance = 0.35f;
        [Tooltip("Seconds one-way platforms are ignored after down + jump.")]
        [Min(0f)] public float dropThroughTime = 0.25f;

        [Header("Dodge")]
        [Tooltip("Horizontal speed in m/s during a dodge. Gravity is off while dodging.")]
        [Min(0f)] public float dodgeSpeed = 16f;
        [Tooltip("Seconds a dodge lasts. Distance = speed x duration.")]
        [Min(0.01f)] public float dodgeDuration = 0.2f;
        [Tooltip("Seconds after a dodge ends before the next one can start.")]
        [Min(0f)] public float dodgeCooldown = 0.35f;
        [Tooltip("Dodges allowed per jump/fall before touching the ground again.")]
        [Min(0)] public int airDodges = 1;
        [Tooltip("Seconds into the dodge when invulnerability starts. 0 = from the first frame.")]
        [Min(0f)] public float dodgeInvulnerableStart = 0f;
        [Tooltip("How long the dodge's invulnerability lasts. GDD starting value: 0.2 s, the whole dash. " +
                 "Shorter makes dodging stricter.")]
        [Min(0f)] public float dodgeInvulnerableTime = 0.2f;

        [Header("Backward dash")]
        [Tooltip("Dashing against the way his body faces while running is a hop backwards: he keeps facing the way he ran.")]
        public bool backDash = false;
        [Tooltip("Seconds after changing direction in a run during which his body still faces the old way. Forge 0.15, Spark 0.28.")]
        [Min(0f)] public float turnTime = 0.15f;

        [Header("Getting hit")]
        [Tooltip("Seconds without control after taking a hit.")]
        [Min(0f)] public float hurtStunTime = 0.25f;
        [Tooltip("Seconds out of control after a heavy hit (2+ damage or strong knockback). Spark's heavy hit clip wants 0.5. "
               + "Below Hurt Stun Time (e.g. 0) = heavy hits stagger as long as light ones.")]
        [Min(0f)] public float heavyHurtStunTime;
        [Tooltip("Wall jump: seconds the character coils on the wall before pushing off (Spark's clip: 0.2). 0 = at once.")]
        [Min(0f)] public float wallJumpWindup;
        [Tooltip("Minimum sideways push (m/s) when hit; the attack's own knockback is used if stronger.")]
        [Min(0f)] public float hurtKnockback = 6f;
        [Tooltip("Upward pop (m/s) when hit, so the knockback reads clearly.")]
        [Min(0f)] public float hurtPopUp = 6f;

        /// <summary>Upward gravity in m/s² (positive number).</summary>
        public float Gravity => 2f * jumpHeight / (timeToApex * timeToApex);

        /// <summary>Launch speed that reaches <see cref="jumpHeight"/> under <see cref="Gravity"/>.</summary>
        public float JumpVelocity => 2f * jumpHeight / timeToApex;
    }
}
