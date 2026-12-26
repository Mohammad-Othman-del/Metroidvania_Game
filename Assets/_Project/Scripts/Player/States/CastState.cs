using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// A timed move whose clip has a fixed length (Spark's Power Surge, Spike Throw, Charged Fists): no steering while
    /// it plays, and its effect (bolt, spike, current) happens at a set moment. A dodge cancels it at any time; from the
    /// move's cancel point on, moving or jumping ends it too. On the ground he is planted; in the air he falls as usual.
    /// What the move does is up to its ability.
    /// </summary>
    public class CastState : PlayerState
    {
        public CastState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.Cast;

        public override void Exit() => Player.EndCast();

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            if (Player.DodgeRequested && Player.CanDodge)
                return PlayerStateId.Dodge;

            Player.CastStep(TimeInState);

            bool grounded = Player.Motor.IsGrounded;
            if (TimeInState >= Player.CastCancelFrom)
            {
                if (grounded && Player.JumpBuffered)
                    return PlayerStateId.Jump;
                if (grounded && Player.IsMovingOrTryingTo(input))
                    return PlayerStateId.Run;
            }
            if (TimeInState < Player.CastDuration)
                return null;
            if (!grounded)
                return PlayerStateId.Fall;
            return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;
        }

        // No steering: planted on the ground, falling straight in the air.
        public override void Tick(in PlayerInputFrame input, float dt) => Player.StandardMovement(input, dt, 0f);
    }
}
