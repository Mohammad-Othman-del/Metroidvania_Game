using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Forge's Ground Slam: a short hang in the air (wind-up), a straight dive down (can't be hit),
    /// the impact (shockwave and floor-breaking happen in GroundSlamAbility), then a brief recovery.
    /// A dodge or a jump cuts the recovery short. If the floor breaks under the impact, the character simply keeps falling.
    /// </summary>
    public class SlamState : PlayerState
    {
        enum Phase { Windup, Plunge, Recover }

        Phase phase;
        float recoverStarted;
        bool struck;

        public SlamState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.Slam;

        public override void Enter()
        {
            phase = Phase.Windup;
            struck = false;
            Player.HoldInAir();
        }

        public override void Exit() => Player.SetSlamPlunging(false);

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            if (phase != Phase.Recover || !struck)
                return null;
            if (!Player.Motor.IsGrounded)
                return PlayerStateId.Fall; // the floor broke: keep falling
            if (Player.DodgeRequested && Player.CanDodge)
                return PlayerStateId.Dodge;
            if (Player.JumpBuffered)
                return PlayerStateId.Jump;
            if (TimeInState - recoverStarted < Player.SlamRecovery)
                return null;
            return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;
        }

        public override void Tick(in PlayerInputFrame input, float dt)
        {
            switch (phase)
            {
                case Phase.Windup:
                    Player.HoldInAir();
                    if (TimeInState >= Player.SlamWindup)
                    {
                        phase = Phase.Plunge;
                        Player.SetSlamPlunging(true);
                    }
                    break;

                case Phase.Plunge:
                    Player.Plunge(dt);
                    if (Player.Motor.IsGrounded)
                    {
                        phase = Phase.Recover;
                        recoverStarted = TimeInState;
                        StrikeWhenDue();
                    }
                    break;

                case Phase.Recover:
                    Player.StandardMovement(input, dt, 0f); // planted for a moment after the impact
                    StrikeWhenDue();
                    break;
            }
        }

        /// <summary>The impact, once the fists have reached the floor (a moment after the feet).</summary>
        void StrikeWhenDue()
        {
            if (struck || TimeInState - recoverStarted < Player.SlamImpactDelay)
                return;
            struck = true;
            Player.SetSlamPlunging(false);
            Player.NotifySlamImpact();
        }
    }
}
