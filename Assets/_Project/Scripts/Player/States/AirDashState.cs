using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Spark's Air Dash: a short wind-up held still in the air, then a long, level dash with no gravity, for crossing
    /// wide gaps. Ends after its duration (or when it hits a wall, so Wall Cling can grab it).
    /// </summary>
    public class AirDashState : PlayerState
    {
        public AirDashState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.AirDash;

        public override void Exit() => Player.EndAirDash();

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            float windup = Player.AirDashWindup;
            bool done = TimeInState >= windup + Player.AirDashDuration
                        || TimeInState > windup && Player.Motor.WallDirection == Player.Facing;
            if (!done)
                return null;
            if (Player.Motor.IsGrounded)
                return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;
            return PlayerStateId.Fall;
        }

        public override void Tick(in PlayerInputFrame input, float dt) =>
            Player.AirDashMove(dt, TimeInState >= Player.AirDashWindup);
    }
}
