using Metroidvania.Combat;
using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Light attack, on the ground or in the air. Follows the attack's timings:
    /// startup (wind-up) → active (hitbox on) → recovery. Facing is locked for the whole swing.
    /// Recovery can be cancelled into a dodge or a jump, and an attack pressed during the swing
    /// is queued and starts as soon as this one finishes.
    /// </summary>
    public class AttackState : PlayerState
    {
        AttackDefinition attack;
        bool struck;

        public AttackState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.Attack;

        public override void Enter()
        {
            attack = Player.Combat.LightAttack;
            struck = false;
            Player.ConsumeAttackRequest();
            Player.Combat.BeginSwing(attack);
        }

        public override void Exit() => Player.Combat.EndSwing();

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            bool inRecovery = TimeInState >= attack.startup + attack.active;
            if (inRecovery)
            {
                if (attack.dodgeCancelsRecovery && Player.DodgeRequested && Player.CanDodge)
                    return PlayerStateId.Dodge;
                if (attack.jumpCancelsRecovery && Player.JumpBuffered && Player.Motor.IsGrounded)
                    return PlayerStateId.Jump;
            }

            if (TimeInState < attack.TotalTime)
                return null;

            // Finished. A queued attack chains straight into the next swing.
            if (Player.AttackRequested)
            {
                Exit();
                TimeInState = 0f;
                Enter();
                return null;
            }

            if (!Player.Motor.IsGrounded)
                return PlayerStateId.Fall;
            return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;
        }

        public override void Tick(in PlayerInputFrame input, float dt)
        {
            if (!struck && TimeInState >= attack.startup)
            {
                struck = true;
                Player.Combat.Strike(attack);
            }

            float moveShare = Player.Motor.IsGrounded ? attack.groundMoveMultiplier : attack.airMoveMultiplier;
            Player.StandardMovement(input, dt, moveShare);
        }
    }
}
