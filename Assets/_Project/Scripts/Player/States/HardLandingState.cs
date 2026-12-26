using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// The first moment of a landing from high up (Spark's hero landing, 0.35 s): planted, and jump, dodge and attack
    /// presses are ignored. Lasts while <see cref="PlayerController.HardLandingHeld"/> is set (never longer than half a second).
    /// </summary>
    public class HardLandingState : PlayerState
    {
        const float LongestHold = 0.5f;

        public HardLandingState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.HardLanding;

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            if (!Player.Motor.IsGrounded)
                return PlayerStateId.Fall;
            if (Player.HardLandingHeld && TimeInState < LongestHold)
                return null;
            return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;
        }

        // Planted: no steering, gravity only.
        public override void Tick(in PlayerInputFrame input, float dt) => Player.StandardMovement(input, dt, 0f);
    }
}
