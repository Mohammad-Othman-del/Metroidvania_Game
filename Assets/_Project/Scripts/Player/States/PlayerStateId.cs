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
        Cast,     // a timed move that plays out on its own (Spike Throw, Spark's Charged Fists)
        Surge,    // a held move: charge while the button is held, fire on release (Spark's Power Surge)
        HardLanding, // the first moment of a landing from high up: planted, no actions
        Grabbed, // held by a Cargo Claw: carried along, no actions, until the partner frees him or it lets go
    }
}
