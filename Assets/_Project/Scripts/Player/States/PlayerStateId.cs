namespace Metroidvania.Player.States
{
    /// <summary>
    /// Identifies a movement state. Small and serialisable, so it can drive animation,
    /// show up in the debug panel, and later be sent over the network.
    /// </summary>
    public enum PlayerStateId : byte
    {
        Idle,
        Run,
        Jump,
        Fall,
        Dodge,
        Attack, // keep new states at the end: the number is what gets sent over the network
        Hurt,
        Dead,
        Heal,
        Brace,
        WallCling,
        Slam,
        AirDash,
        Cut,      // charging and making a cut (Spark's Cut Through)
        ShoulderCharge, // Forge's Furnace Charge dash
    }
}
