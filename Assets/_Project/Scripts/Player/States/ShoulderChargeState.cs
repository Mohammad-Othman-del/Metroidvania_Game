using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Forge's Furnace Charge: a short wind-up held in place, then a level shoulder dash the way he faces. It can't be
    /// steered or cancelled; a solid wall stops it early. What it smashes and hits is up to FurnaceChargeAbility.
    /// </summary>
    public class ShoulderChargeState : PlayerState
    {
        public ShoulderChargeState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.ShoulderCharge;

        public override void Enter() => Player.BeginShoulderCharge();

        public override void Exit() => Player.EndShoulderCharge();

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            bool dashing = TimeInState >= Player.ShoulderWindup;
            bool blocked = dashing && TimeInState > Player.ShoulderWindup + 0.03f && Player.Motor.WallDirection == Player.Facing;
            if (TimeInState < Player.ShoulderWindup + Player.ShoulderDuration && !blocked)
                return null;
            if (!Player.Motor.IsGrounded)
                return PlayerStateId.Fall;
            return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;
        }

        public override void Tick(in PlayerInputFrame input, float dt) =>
            Player.ShoulderChargeMovement(dt, TimeInState >= Player.ShoulderWindup);
    }
}
