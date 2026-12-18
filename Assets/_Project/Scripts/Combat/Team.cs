namespace Metroidvania.Combat
{
    /// <summary>
    /// Which side something fights for. A hitbox never damages a hurtbox of its own team, so
    /// Forge and Spark can't hurt each other. Neutral hitboxes (hazards such as steam) hit everyone.
    /// </summary>
    public enum Team : byte
    {
        Neutral,
        Players,
        Enemies,
    }
}
