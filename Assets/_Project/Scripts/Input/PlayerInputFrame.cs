using UnityEngine;

namespace Metroidvania.Input
{
    /// <summary>
    /// What a player wants to do during one simulation step. Plain data, so the same struct can come
    /// from a keyboard or gamepad, the AI companion, or (later) the network.
    /// </summary>
    public struct PlayerInputFrame
    {
        /// <summary>x: -1 left to 1 right. y: -1 down to 1 up.</summary>
        public Vector2 Move;

        /// <summary>Jump button is currently down (used for variable jump height).</summary>
        public bool JumpHeld;

        /// <summary>Jump was pressed since the previous read.</summary>
        public bool JumpPressed;

        /// <summary>Dodge was pressed since the previous read.</summary>
        public bool DodgePressed;

        /// <summary>Attack was pressed since the previous read (the one attack button).</summary>
        public bool AttackPressed;

        /// <summary>
        /// Up is held (W, up arrow, stick or D-pad up), now or at the moment Attack was pressed, so a quick up + attack
        /// is never missed. Up + attack on the ground is the launcher.
        /// </summary>
        public bool UpHeld;

        /// <summary>Heal button is currently down (healing is a hold).</summary>
        public bool HealHeld;

        /// <summary>Ability was pressed since the previous read.</summary>
        public bool AbilityPressed;

        /// <summary>Ability button is currently down (for held abilities like Shield Brace).</summary>
        public bool AbilityHeld;

        /// <summary>Second ability button (R / RB) was pressed since the previous read: Spike Throw, Furnace Charge.</summary>
        public bool Ability2Pressed;

        /// <summary>Second ability button is currently down.</summary>
        public bool Ability2Held;

        /// <summary>Third ability button (F / R3) was pressed since the previous read: Cut Through, Heat Shield.</summary>
        public bool Ability3Pressed;

        /// <summary>Third ability button is currently down (Cut Through charges while it is held).</summary>
        public bool Ability3Held;

        /// <summary>Interact was pressed since the previous read (pick up and throw, later benches and levers).</summary>
        public bool InteractPressed;

        /// <summary>
        /// Two reads in a row as one (e.g. input kept during hit-stop): every press from either, what is held now from the
        /// later one. Up counts if it is held now or was held when an attack in the earlier read was pressed.
        /// </summary>
        public static PlayerInputFrame Combine(in PlayerInputFrame earlier, in PlayerInputFrame later)
        {
            PlayerInputFrame frame = later;
            frame.JumpPressed |= earlier.JumpPressed;
            frame.DodgePressed |= earlier.DodgePressed;
            frame.AttackPressed |= earlier.AttackPressed;
            frame.UpHeld |= earlier.AttackPressed && earlier.UpHeld;
            frame.AbilityPressed |= earlier.AbilityPressed;
            frame.Ability2Pressed |= earlier.Ability2Pressed;
            frame.Ability3Pressed |= earlier.Ability3Pressed;
            frame.InteractPressed |= earlier.InteractPressed;
            return frame;
        }
    }
}
