using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Just got hit: knocked away from the attacker and briefly out of control.
    /// Entered from any state when Health reports damage (see PlayerController).
    /// </summary>
    public class HurtState : PlayerState
    {
        public HurtState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.Hurt;

        public override void Enter() => Player.BeginHurt();

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            if (TimeInState < Player.Settings.hurtStunTime)
                return null;
            if (!Player.Motor.IsGrounded)
                return PlayerStateId.Fall;
            return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;
        }

        public override void Tick(in PlayerInputFrame input, float dt) => Player.UncontrolledMovement(dt);
    }
}
