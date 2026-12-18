using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Holding Heal on the ground: standing still, the character spends charge to restore health.
    /// Each completed hold heals once; keep holding to heal again. Letting go, dodging, leaving the
    /// ground or getting hit cancels the heal in progress without spending charge.
    /// </summary>
    public class HealState : PlayerState
    {
        float progress;

        public HealState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.Heal;

        /// <summary>0 to 1 through the current heal (for HUD and effects).</summary>
        public float Progress => progress;

        public override void Enter() => progress = 0f;

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            if (Player.DodgeRequested && Player.CanDodge)
                return PlayerStateId.Dodge;
            if (!Player.Motor.IsGrounded)
                return PlayerStateId.Fall;
            if (!input.HealHeld || !Player.CanHeal)
                return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;
            return null;
        }

        public override void Tick(in PlayerInputFrame input, float dt)
        {
            Player.StandardMovement(input, dt, 0f); // rooted: slide to a stop, no steering

            progress += dt / Player.Charge.HealTime;
            if (progress < 1f)
                return;

            progress = 0f;
            Player.CompleteHeal();
        }
    }
}
