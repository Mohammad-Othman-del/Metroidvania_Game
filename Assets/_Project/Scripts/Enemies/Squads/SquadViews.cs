using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>One enemy as the squad brain sees it this tick. Filled in by <see cref="SquadDirector"/> from the scene.</summary>
    public struct SquadMemberView
    {
        public int Id;
        public SquadRole Role;
        public Vector2 Position;
        public int Zone;
        public bool Alive;
        /// <summary>Has noticed a player and not given up since.</summary>
        public bool Alerted;
        /// <summary>Can't act: launched, held, stunned, dazed, or holding a player.</summary>
        public bool Busy;
        /// <summary>Launched, held, stunned or dazed (not holding a player): a team move it is part of stops.</summary>
        public bool Disabled;
        /// <summary>Its warning is on (Telegraph).</summary>
        public bool Warning;
        /// <summary>Its attack is happening (Attack).</summary>
        public bool Attacking;
        public float HealthShare;
        public int Facing;
        /// <summary>The player it notices with its own senses (-1 = none). The squad only knows what its members see.</summary>
        public int Sensed;
        /// <summary>Seconds its warning lasts.</summary>
        public float WarningTime;
        /// <summary>Seconds its attack can hurt after the warning; below 0 = the role's default.</summary>
        public float HurtTime;
        /// <summary>The player it holds (Cargo Claw), -1 = none.</summary>
        public int Holding;
    }

    /// <summary>One player as the squad brain sees them: only what a human could see (positions and animations, no buttons).</summary>
    public struct SquadPlayerView
    {
        public int Id;
        public Vector2 Position;
        /// <summary>Measured from positions (the partner's controller is switched off on the host).</summary>
        public Vector2 Velocity;
        public int Facing;
        public bool Grounded;
        /// <summary>Downed, dead or respawning: nobody attacks them.</summary>
        public bool Down;
        public bool Held;
        /// <summary>Standing next to a downed partner.</summary>
        public bool Reviving;
        public bool Dashing;
        public bool Attacking;
        /// <summary>Seconds attacking so far (0 = not attacking).</summary>
        public float AttackTime;
        /// <summary>Seconds in the air so far (0 on the ground).</summary>
        public float AirTime;
        /// <summary>Seconds standing still healing so far (0 = not healing).</summary>
        public float HealTime;
        /// <summary>Seconds since their last dash ended (large = long ago).</summary>
        public float SinceDash;
        /// <summary>Least seconds between two attacks reaching them (dash time + cooldown + margin).</summary>
        public float Gap;
        /// <summary>Metres a dodge carries them.</summary>
        public float DashDistance;
        /// <summary>Metres an air dash carries them (Spark once unlocked), otherwise the dodge.</summary>
        public float AirDashDistance;
        /// <summary>m/s² pulling them down while falling.</summary>
        public float Gravity;
    }

    /// <summary>What the squad tells one enemy this tick.</summary>
    public struct SquadOrder
    {
        /// <summary>Its squad's number; -1 = it fights on its own, exactly as before.</summary>
        public int Squad;
        /// <summary>The player to fight (-1 = its own choice).</summary>
        public int Target;
        /// <summary>The squad was just killed down: it waits before attacking again.</summary>
        public bool Hesitate;
        /// <summary>A friend saw this player: notice them now (-1 = nothing).</summary>
        public int AlertTo;
        /// <summary>Its role lets it start an attack now (it still needs a turn).</summary>
        public bool MayAttack;
        /// <summary>It should stand near <see cref="GoalX"/> instead of walking at its target.</summary>
        public bool HasGoal;
        public float GoalX;
        /// <summary>Turrets: aim here instead of at the middle of the target.</summary>
        public bool HasAim;
        public Vector2 Aim;
        /// <summary>The aim is a predicted landing point (for the debug view).</summary>
        public bool AimIsPrediction;
        /// <summary>Flyers: which side of the player to hover on (-1 left, 1 right, 0 = its own choice).</summary>
        public int HoverSide;
        /// <summary>The team move it is part of (for the debug view), null = none.</summary>
        public string Move;

        public static SquadOrder Alone => new() { Squad = -1, Target = -1, AlertTo = -1, MayAttack = true };
    }

    /// <summary>A squad decision, for the fight log in the debug view. Made only when something happens (never every frame).</summary>
    public struct SquadLogEntry
    {
        public enum Type : byte { Formed, Broken, Alerted, TurnGiven, TurnReturned, TurnTimedOut, MoveSignal, MoveStarted, MoveStopped }

        public float Time;
        public Type Kind;
        public int Squad;
        public int Enemy;
        public int Player;
        /// <summary>Formed/Broken: squad size. Broken: 1 if killed.</summary>
        public int Value;
        /// <summary>Team moves: its name. Stopped: why.</summary>
        public string Text;
    }
}
