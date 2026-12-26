using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// One attack's data (GDD section 7: attack data lives in ScriptableObjects).
    /// Timings follow the startup / active / recovery model from the GDD timing table:
    /// startup = wind-up before it can hit, active = the hitbox is on, recovery = the opening after.
    /// Combos (<see cref="ComboDefinition"/>) chain these; several combo steps can share one attack.
    /// </summary>
    [CreateAssetMenu(menuName = "Metroidvania/Attack Definition", fileName = "SO_Attack_New")]
    public class AttackDefinition : ScriptableObject
    {
        [Header("Timing (seconds)")]
        [Tooltip("Wind-up before the hit can land.")]
        [Min(0f)] public float startup = 0.1f;
        [Tooltip("How long the hitbox stays on.")]
        [Min(0.01f)] public float active = 0.1f;
        [Tooltip("Time after the hit before the attacker can act normally again.")]
        [Min(0f)] public float recovery = 0.2f;

        [Header("Hit")]
        [Min(1)] public int damage = 1;
        [Tooltip("Push speed in m/s given to the target.")]
        [Min(0f)] public float knockback = 6f;

        [Header("Hitbox (facing right, metres from the character's feet)")]
        public Vector2 hitboxCenter = new(0.9f, 1f);
        public Vector2 hitboxSize = new(1.2f, 1f);

        [Header("Movement while attacking")]
        [Tooltip("Share of run speed kept while attacking on the ground. 0 = planted.")]
        [Range(0f, 1f)] public float groundMoveMultiplier = 0.2f;
        [Tooltip("Share of air control kept while attacking in the air.")]
        [Range(0f, 1f)] public float airMoveMultiplier = 0.8f;

        [Header("Cancels (during recovery, unless allowed below)")]
        public bool dodgeCancelsRecovery = true;
        public bool jumpCancelsRecovery = true;
        [Tooltip("A dodge (dash) can cut the attack short at any moment, wind-up and swing included (Spark). Never during an air slam's dive.")]
        public bool dodgeCancelsAnytime;
        [Tooltip("On the ground, a jump can cut the attack short during its wind-up and anywhere in its recovery, finishers included, "
                 + "but not during the swing (Spark).")]
        public bool jumpCancelsOutsideSwing;

        [Header("Combo window")]
        [Tooltip("Seconds into the recovery at which the next attack of the combo may start. -1 = the shared share in SO_CombatTuning.")]
        public float nextAttackAfter = -1f;

        [Header("Combo behaviour")]
        [Tooltip("What the attack does beyond hitting: Normal, Launcher (W+H), AirHold (air lights keep both up), "
                 + "AirKnockAway (air finisher), AirSlam (H in the air).")]
        public AttackKind kind = AttackKind.Normal;
        [Tooltip("Metres the attacker steps forward during the wind-up (stops at walls, ledges and enemies). 0 = planted.")]
        [Min(0f)] public float forwardStep;
        [Tooltip("Upward push in m/s added to the knockback (air finisher, for example). Launches and holds ignore it.")]
        [Min(0f)] public float knockbackUp;

        [Header("Feel (-1 = use the shared SO_HitFeedback values)")]
        [Tooltip("Seconds the game freezes when this attack lands.")]
        public float hitStop = -1f;
        [Tooltip("Camera shake strength when this attack lands.")]
        public float cameraShake = -1f;
        [Tooltip("Played when the swing starts. Empty = the shared swing sound.")]
        public AudioClip swingClip;
        [Tooltip("Played when it lands. Empty = the shared hit sound.")]
        public AudioClip hitClip;

        [Header("Animation")]
        [Tooltip("Clip played for this attack. Its speed is fitted to the timings above; gameplay never waits on it. "
                 + "Air Slam uses <name>_Start, <name>_Loop and <name>_Land.")]
        public string animationClip = "";

        public float TotalTime => startup + active + recovery;

        /// <summary>Seconds after the start of this attack at which the next step of the combo may start.</summary>
        public float NextOpensAt(CombatTuning tuning) =>
            startup + active + (nextAttackAfter >= 0f ? Mathf.Min(nextAttackAfter, recovery) : recovery * (tuning != null ? tuning.nextAttackOpensAt : 0.5f));

        /// <summary>Hits that stay in the air with the target (air lights, launcher rise).</summary>
        public bool IsAirHold => kind == AttackKind.AirHold;
    }

    /// <summary>What an attack does beyond dealing damage. Kept small on purpose; behaviour lives in code, numbers in assets.</summary>
    public enum AttackKind : byte
    {
        Normal,
        Launcher,     // ground W+H: throws a launchable enemy up and rises with it
        AirHold,      // air light: on a hit, attacker and target stop falling for the combo window
        AirKnockAway, // air finisher: knocks the target away, then both fall
        AirSlam,      // air H: drives straight down to the ground, carrying hit enemies
    }
}
