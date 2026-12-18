using Metroidvania.Input;
using Metroidvania.World;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Clinging to a marked wall (Spark's Wall Cling): sliding down slowly, facing away from the wall.
    /// Jump = wall jump away from it. Pushing away, reaching the ground or leaving the marked wall lets go.
    /// </summary>
    public class WallClingState : PlayerState
    {
        const float LetGoInput = -0.5f; // how far away from the wall the stick must push to let go

        public WallClingState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.WallCling;

        public override void Enter() => Player.BeginWallCling();

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            if (Player.JumpBuffered)
            {
                Player.PrepareWallJump();
                return PlayerStateId.Jump;
            }
            if (Player.DodgeRequested && Player.CanDodge)
                return PlayerStateId.Dodge;
            if (Player.Motor.IsGrounded)
                return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;

            int wall = Player.WallClingDirection;
            bool stillOnWall = Player.Motor.WallDirection == wall && ClimbableSurface.Is(Player.Motor.WallCollider);
            if (!stillOnWall || input.Move.x * wall < LetGoInput)
                return PlayerStateId.Fall;
            return null;
        }

        public override void Tick(in PlayerInputFrame input, float dt) => Player.WallSlide(dt);
    }
}
