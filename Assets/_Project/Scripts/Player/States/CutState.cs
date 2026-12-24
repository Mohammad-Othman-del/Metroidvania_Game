using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Charging and making a cut (Spark's Cut Through). Planted: the character stands still while the sword charges,
    /// as long as its button (Ability 3, F / R3) stays held. Once charged, the slash happens and a short recovery
    /// follows. Letting go early, or dodging, cancels it with no slash. What the slash does is up to CutThroughAbility.
    /// </summary>
    public class CutState : PlayerState
    {
        const float Recovery = 0.2f;

        public CutState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.Cut;

        public override void Exit() => Player.EndChargedAction();

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            if (Player.DodgeRequested && Player.CanDodge)
                return PlayerStateId.Dodge;
            if (!Player.Motor.IsGrounded)
                return PlayerStateId.Fall;

            if (!Player.ChargeDone)
            {
                if (!PlayerController.IsHeld(input, Player.ChargeButton))
                    return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle; // let go: no cut
                if (TimeInState >= Player.ChargeTime)
                    Player.CompleteChargedAction();
                return null;
            }

            if (TimeInState >= Player.ChargeTime + Recovery)
                return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;
            return null;
        }

        // Planted: no steering, gravity only.
        public override void Tick(in PlayerInputFrame input, float dt) => Player.StandardMovement(input, dt, 0f);
    }
}
