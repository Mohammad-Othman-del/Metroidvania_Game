namespace Metroidvania.World
{
    /// <summary>
    /// A gate the save file remembers once it is done for good: a door opened, a floor broken, bars cut, an arena cleared.
    /// It needs a <see cref="SaveId"/> next to it (Tools > Metroidvania > World > Give Save Ids adds them).
    /// The gate raises <see cref="INetworkedGate.NetworkStateChanged"/> on the host when it changes, which is when it is remembered.
    /// </summary>
    public interface ISaveable : INetworkedGate
    {
        /// <summary>Done for good. Things that undo themselves (a timed power node) always answer false.</summary>
        bool IsDone { get; }

        /// <summary>The room was loaded again, or a save was: show it as done straight away.</summary>
        void RestoreDone();
    }
}
