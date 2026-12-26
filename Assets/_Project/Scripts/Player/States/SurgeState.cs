using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// A held move (Spark's Power Surge): he charges while the button is held, planted on the ground or hanging in the air
    /// and sinking slowly, then fires on release and recovers. What it does and when it ends is up to the ability driving
    /// it (<see cref="IHeldMove"/>). A dodge cuts it short at any moment; once the move allows it, moving or jumping too.
    /// </summary>
    public class SurgeState : PlayerState
    {
        public SurgeState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.Surge;

        public override void Exit() => Player.EndHeldMove();

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            if (Player.DodgeRequested && Player.CanDodge)
                return PlayerStateId.Dodge;

            IHeldMove move = Player.HeldMove;
            bool grounded = Player.Motor.IsGrounded;
            if (move == null || move.Step(input, TimeInState))
            {
                if (!grounded)
                    return PlayerStateId.Fall;
                return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;
            }
            if (move.Cancellable && grounded)
            {
                if (Player.JumpBuffered)
                    return PlayerStateId.Jump;
                if (Player.IsMovingOrTryingTo(input))
                    return PlayerStateId.Run;
            }
            return null;
        }

        public override void Tick(in PlayerInputFrame input, float dt) => Player.HeldMoveMovement(dt);
    }
}
