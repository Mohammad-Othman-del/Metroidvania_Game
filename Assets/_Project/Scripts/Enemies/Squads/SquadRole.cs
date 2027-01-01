namespace Metroidvania.Enemies.Squads
{
    /// <summary>
    /// What an enemy does in a squad. Set per enemy type in its <see cref="EnemyData"/>
    /// (Tools > Metroidvania > Combat > Set Up Squads fills them in).
    /// </summary>
    public enum SquadRole : byte
    {
        /// <summary>Not part of squads: it always fights on its own.</summary>
        None,
        /// <summary>Close fighters that take turns going in (Line Worker, Furnace Worker, Enforcer).</summary>
        Front,
        /// <summary>Walks and shoots from behind the fronts (Rivet Gunner).</summary>
        Ranged,
        /// <summary>Fixed shooters that aim where the player will be (Sentry Turret, Flame Turret).</summary>
        Turret,
        /// <summary>Hovers on the far side and dives at openings (Inspection Drone).</summary>
        Flyer,
        /// <summary>Waits where the player is being pushed to (Cargo Claw).</summary>
        Trapper,
        /// <summary>Charges only when no friend is in the way (Hauler).</summary>
        Charger,
    }

    /// <summary>Which attack-turn slot an attack uses: each standing player gets one of each at a time.</summary>
    public enum AttackKind : byte { Close, Ranged }

    public static class SquadRoles
    {
        public static AttackKind KindOf(SquadRole role) =>
            role is SquadRole.Ranged or SquadRole.Turret ? AttackKind.Ranged : AttackKind.Close;

        /// <summary>Fixed in place: needs a clear line to be told where a player is.</summary>
        public static bool IsFixed(SquadRole role) => role is SquadRole.Turret or SquadRole.Trapper;

        public static string ShortName(SquadRole role) => role switch
        {
            SquadRole.Front => "FRONT",
            SquadRole.Ranged => "RANGED",
            SquadRole.Turret => "TURRET",
            SquadRole.Flyer => "FLYER",
            SquadRole.Trapper => "TRAPPER",
            SquadRole.Charger => "CHARGER",
            _ => "-",
        };
    }
}
