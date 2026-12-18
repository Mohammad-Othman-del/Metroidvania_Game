namespace Metroidvania.Abilities
{
    /// <summary>
    /// Which of the two characters something belongs to. Abilities belong to the character slot,
    /// not to the person playing it (GDD section 6), so either player can host or join as either one.
    /// </summary>
    public enum CharacterSlot : byte
    {
        None,
        Forge,
        Spark,
    }
}
