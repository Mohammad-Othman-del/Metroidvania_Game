using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>
    /// Every number the enemy squads use (ScriptableObjects/Enemies/SO_SquadTuning). Read while playing, so edits show at once.
    /// A squad is 3 or more enemies that have noticed a player, close together in the same room (or <see cref="SquadZone"/>).
    /// The fairness rules (turns, gaps, caps) always beat the team moves.
    /// </summary>
    [CreateAssetMenu(fileName = "SO_SquadTuning", menuName = "Metroidvania/Squad Tuning")]
    public class SquadTuning : ScriptableObject
    {
        [Header("Forming")]
        [Tooltip("Enemies this close to each other (metres, in a chain) can form a squad.")]
        [Min(1f)] public float formRadius = 14f;
        [Tooltip("A squad needs this many enemies that have noticed a player. Fewer fight on their own, as before.")]
        [Min(2)] public int minSquadSize = 3;
        [Tooltip("Seconds the survivors hesitate when the squad is killed down below its size.")]
        [Min(0f)] public float breakHesitation = 0.6f;
        [Tooltip("When one notices a player, the others notice this many seconds later (random between the two).")]
        [Min(0f)] public float alertDelayMin = 0.3f;
        [Min(0f)] public float alertDelayMax = 0.6f;
        [Tooltip("Squad decisions per second (host only).")]
        [Range(2f, 30f)] public float thinkRate = 8f;

        [Header("Attack turns (fairness, beats every team move)")]
        [Tooltip("A turn nobody gave back is taken away after this many seconds.")]
        [Min(0.5f)] public float turnTimeout = 4f;
        [Tooltip("Close attacks (front, flyer, claw, charger) on one standing player at a time.")]
        [Min(1)] public int closePerPlayer = 1;
        [Tooltip("Ranged attacks (gunner, turret) on one standing player at a time.")]
        [Min(1)] public int rangedPerPlayer = 1;
        [Tooltip("Attacks under way at once, on everybody together.")]
        [Min(1)] public int maxTurnsTotal = 3;
        [Tooltip("Attackers at once on a player who is reviving their partner.")]
        [Min(1)] public int maxOnReviver = 1;
        [Tooltip("Added to each player's dash time + dash cooldown: the least time between two attacks reaching them.")]
        [Min(0f)] public float gapMargin = 0.05f;
        [Tooltip("Never reacts to something a player did faster than this (seconds).")]
        [Min(0.25f)] public float reactionTime = 0.25f;

        [Header("How long each attack can hurt, after its warning (for the gap rule)")]
        [Min(0.05f)] public float frontHurtTime = 0.3f;
        [Min(0.05f)] public float flyerHurtTime = 0.45f;
        [Min(0.05f)] public float trapperHurtTime = 0.4f;
        [Min(0.05f)] public float chargerHurtTime = 1.2f;
        [Tooltip("Shots: this, plus the flight time at shot speed.")]
        [Min(0.05f)] public float rangedHurtTime = 0.1f;
        [Tooltip("Turret bursts: this, plus the flight time at shot speed.")]
        [Min(0.05f)] public float turretHurtTime = 0.45f;
        [Tooltip("Metres per second, for the flight time of shots.")]
        [Min(1f)] public float shotSpeed = 11f;

        [Header("Targets")]
        [Tooltip("With two players, each enemy already on a player makes that player this many metres 'further away'.")]
        [Min(0f)] public float splitPenalty = 6f;
        [Tooltip("Metres of preference for the player it is already on, so targets don't flicker.")]
        [Min(0f)] public float targetStickiness = 2f;

        [Header("Positions")]
        [Tooltip("Fronts without the turn wait this far from the player.")]
        [Min(1.5f)] public float frontWaitDistance = 3.5f;
        [Tooltip("Waiting fronts keep at least this far from each other.")]
        [Min(0.5f)] public float frontSpacing = 1.2f;
        [Tooltip("Waiting enemies sway this far around their spot so they never stand frozen.")]
        [Min(0f)] public float swayDistance = 0.4f;
        [Tooltip("A front below this share of its health gives up its turn and steps back behind another front.")]
        [Range(0f, 1f)] public float lowHealthShare = 0.5f;
        [Tooltip("Ranged with a front alive: stays this far from the player (between the two).")]
        [Min(1f)] public float rangedNearWithFront = 6f;
        [Min(1f)] public float rangedFarWithFront = 9f;
        [Tooltip("Ranged with no front left.")]
        [Min(1f)] public float rangedNearAlone = 4f;
        [Min(1f)] public float rangedFarAlone = 6f;
        [Tooltip("The claw waits this far behind the player, on the side they are pushed towards.")]
        [Min(0.5f)] public float trapperNear = 2f;
        [Min(0.5f)] public float trapperFar = 3f;
        [Tooltip("The charger only charges if no friend stands within this many metres of its lane.")]
        [Min(0f)] public float chargerLaneWidth = 0.8f;
        [Tooltip("Metres the flyer hovers to the side of the player.")]
        [Min(0f)] public float flyerSide = 1.8f;

        [Header("Dash prediction")]
        [Tooltip("Dashes remembered per player.")]
        [Range(1, 16)] public int dashMemory = 6;
        [Tooltip("With fewer dashes remembered, it assumes the player dashes away from the attacker.")]
        [Min(0)] public int dashesToTrust = 3;
        [Tooltip("Share of turret shots that aim at the predicted landing point (never twice in a row on the same player).")]
        [Range(0f, 1f)] public float predictionChance = 0.65f;
        [Tooltip("Longest lead (seconds of the player's movement) when aiming ahead of them.")]
        [Min(0f)] public float maxLeadTime = 0.8f;
        [Tooltip("Seconds of positions used to measure a player's speed.")]
        [Min(0.05f)] public float velocityWindow = 0.15f;

        [Header("Team moves")]
        [Tooltip("Seconds between the end of one team move and the start of the next.")]
        [Min(0f)] public float teamMoveGap = 6f;
        [Tooltip("Seconds between the signal (blink + beep) and the move.")]
        [Min(0f)] public float signalLead = 0.5f;
        [Tooltip("A team move ends after this many seconds whatever happens.")]
        [Min(1f)] public float teamMoveTimeout = 5f;
        [Tooltip("Catch the landing: the player has been in the air this long.")]
        [Min(0.25f)] public float catchAirTime = 0.8f;
        [Min(0f)] public float catchCooldown = 8f;
        [Tooltip("Heal shot: the player has stood still healing this long.")]
        [Min(0.25f)] public float healStillTime = 0.4f;
        [Min(0f)] public float healCooldown = 6f;
        [Tooltip("The flyer may dive this long after the player dashed or attacked someone else (after the reaction time).")]
        [Min(0.1f)] public float openingTime = 0.9f;
    }
}
