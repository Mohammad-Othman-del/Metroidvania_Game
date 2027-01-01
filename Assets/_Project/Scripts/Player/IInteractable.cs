namespace Metroidvania.Player
{
    /// <summary>
    /// Something a player standing next to it can use with Interact (E): a bench, later levers and terminals. It puts
    /// itself into <see cref="PlayerController.Nearby"/>. It goes before Forge's Heavy Throw, which uses the same button.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>What the HUD shows, e.g. "REST".</summary>
        string Prompt { get; }

        void Interact(PlayerController player);
    }
}
