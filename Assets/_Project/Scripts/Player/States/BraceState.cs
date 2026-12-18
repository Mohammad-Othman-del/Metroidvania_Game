using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Shield raised (Forge's Shield Brace): facing is locked and the character walks slowly, so it can
    /// push forward through steam or hold a position. Lasts while the Ability button is held.
    /// Jump or dodge cancels it. Which hits it blocks is decided by ShieldBraceAbility.
    /// </summary>
    public class BraceState : PlayerState
    {
        public BraceState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.Brace;

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            if (Player.DodgeRequested && Player.CanDodge)
                return PlayerStateId.Dodge;
            if (Player.JumpBuffered && Player.Motor.IsGrounded)
                return PlayerStateId.Jump;
            if (!Player.Motor.IsGrounded)
                return PlayerStateId.Fall;
            if (!input.AbilityHeld)
                return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;
            return null;
        }

        // No FaceTowards: the shield keeps pointing the same way while walking.
        public override void Tick(in PlayerInputFrame input, float dt) =>
            Player.StandardMovement(input, dt, Player.BraceMoveShare);
    }
}
