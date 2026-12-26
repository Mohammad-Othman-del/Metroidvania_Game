using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// Combo, launch and slam values shared by both characters (one asset, SO_CombatTuning).
    /// Per-attack numbers (timings, damage, hitbox, feel) live on each <see cref="AttackDefinition"/>.
    /// The F1 debug panel edits these while playing.
    /// </summary>
    [CreateAssetMenu(menuName = "Metroidvania/Combat Tuning", fileName = "SO_CombatTuning")]
    public class CombatTuning : ScriptableObject
    {
        [Header("Combo window")]
        [Tooltip("The next attack can start this far into the current attack's recovery (0.5 = halfway).")]
        [Range(0f, 1f)] public float nextAttackOpensAt = 0.5f;
        [Tooltip("Seconds after an attack's recovery ends before the combo resets. At least 0.55 so the first air hit "
               + "after a launch can connect.")]
        [Min(0f)] public float comboResetDelay = 0.55f;
        [Tooltip("A press made while the character can't attack (mid-dodge, landing) is remembered this long, in seconds.")]
        [Min(0f)] public float pressBufferTime = 0.35f;
        [Tooltip("Finishers: dodge and jump can cancel their recovery only from this share of it (0.5 = second half).")]
        [Range(0f, 1f)] public float finisherCancelFrom = 0.5f;

        [Header("Launcher")]
        [Tooltip("How high a launcher lifts the attacker (and the enemy), in metres. Never more than the character's full jump.")]
        [Min(0f)] public float launchHeight = 2.5f;
        [Tooltip("Seconds the rise takes. It replaces the launcher's recovery on a hit.")]
        [Min(0.05f)] public float launchRiseTime = 0.3f;

        [Header("Air combos")]
        [Tooltip("Air lights that hit hold attacker and enemy in the air. Most holds before landing (landing refills them).")]
        [Min(0)] public int maxAirFloats = 4;
        [Tooltip("Furthest the attacker is moved to stay at hitting distance during a hold, in metres.")]
        [Min(0f)] public float airFollowMax = 1f;

        [Header("Air Slam")]
        [Tooltip("Speed of the dive, in m/s.")]
        [Min(1f)] public float airSlamSpeed = 18f;

        [Header("Air attacks")]
        [Tooltip("Share of gravity during an air attack's wind-up and swing when it hasn't connected, so the swing "
               + "finishes before landing. 1 = normal gravity.")]
        [Range(0.05f, 1f)] public float airAttackGravityScale = 0.25f;
        [Tooltip("Seconds enemies carried down by the slam lie stunned.")]
        [Min(0f)] public float slamStunTime = 0.6f;

        [Header("Enemies in the air")]
        [Tooltip("Longest an enemy stays up, in seconds, however many hits it takes.")]
        [Min(0.5f)] public float enemyMaxAirTime = 4f;
        [Tooltip("Seconds after recovering before an enemy can be launched again.")]
        [Min(0f)] public float relaunchCooldown = 0.5f;

        [Header("Online")]
        [Tooltip("The host holds an airborne enemy this much longer than the combo window, so lag never drops it mid-combo.")]
        [Min(0f)] public float hostHoldExtra = 0.2f;
        [Tooltip("Timing slack the host allows when checking a client's combo hits, in seconds.")]
        [Min(0f)] public float hostTimingSlack = 0.25f;
    }
}
