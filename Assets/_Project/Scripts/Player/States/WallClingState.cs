using Metroidvania.Input;
using Metroidvania.World;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Clinging to a marked wall (Spark's Wall Cling): sliding down slowly, facing away from the wall.
    /// Jump = wall jump away from it: with a wind-up (Spark's clip) he first coils on the wall, then pushes off.
    /// Pushing away, reaching the ground or leaving the marked wall lets go.
    /// </summary>
    public class WallClingState : PlayerState
    {
        const float LetGoInput = -0.5f; // how far away from the wall the stick must push to let go

        public WallClingState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.WallCling;

        float coilStartedAt;

        public override void Enter() => Player.BeginWallCling();

        public override void Exit() => Player.EndWallCoil();

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            if (Player.IsWallJumpCoiling)
            {
                if (TimeInState - coilStartedAt < Player.Settings.wallJumpWindup)
                    return null; // coiling: committed to the jump
                Player.EndWallCoil();
                Player.PrepareWallJump(fullHeight: true);
                return PlayerStateId.Jump;
            }
            if (Player.JumpBuffered)
            {
                if (Player.Settings.wallJumpWindup > 0f)
                {
                    Player.StartWallCoil();
                    coilStartedAt = TimeInState;
                    return null;
                }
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

        public override void Tick(in PlayerInputFrame input, float dt)
        {
            if (Player.IsWallJumpCoiling)
                Player.WallCoilHold(dt);
            else
                Player.WallSlide(dt);
        }
    }
}
