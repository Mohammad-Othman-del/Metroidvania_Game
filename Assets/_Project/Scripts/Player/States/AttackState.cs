using Metroidvania.Combat;
using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Attacking, on the ground or in the air. Follows the attack's timings:
    /// startup (wind-up) → active (hitbox on) → recovery.
    ///
    /// With combos (Forge and Spark): the character's <see cref="ComboRunner"/> decides which step plays and
    /// when the next one starts; this state plays it (hitbox, movement) and follows along as the combo
    /// moves on. The player can turn between attacks, not during one. Recovery can be cancelled into a dodge
    /// or jump (finishers only in the second half), which ends the combo.
    ///
    /// Without combos (the test capsule): the single light attack, as before. An attack pressed during the
    /// swing is queued and starts as soon as this one finishes.
    /// </summary>
    public class AttackState : PlayerState
    {
        AttackDefinition attack;
        ComboStep playing;
        bool struck;
        bool diving; // the air slam's dive has started (its _Loop clip is playing)

        public AttackState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.Attack;

        ComboRunner Runner => Player.ComboRunner;

        public override void Enter()
        {
            struck = false;
            Player.ConsumeAttackRequest();

            if (Runner != null)
            {
                attack = null; // nothing plays unless the runner starts a step
                if (!Runner.IsAttacking)
                    Runner.TryStartStored(Player.Motor.IsGrounded);
                playing = null;
                if (Runner.Current != null)
                    BeginStep(Runner.Current);
                return;
            }

            attack = Player.Combat.LightAttack;
            Player.Combat.BeginSwing(attack);
        }

        public override void Exit()
        {
            Player.AirAttackGravityScale = 1f;
            Player.Combat.EndSwing();
            // Leaving mid-attack (hurt, dodge, jump cancel, an ability): the combo ends.
            if (Runner != null && Runner.IsAttacking)
                Runner.Reset();
            playing = null;
        }

        /// <summary>A combo step begins: face the way the stick points (only between attacks), shape the hitbox.</summary>
        void BeginStep(ComboStep step)
        {
            Player.Combat.EndSwing();
            playing = step;
            attack = step.attack;
            struck = false;
            diving = false;
            Player.FaceTowards(Player.LastInput.Move.x);
            Player.Combat.BeginSwing(attack);
            if (attack.kind == AttackKind.AirSlam)
                Player.Combat.RequestAnimation(attack.animationClip + "_Start", attack.startup);
            else
                Player.Combat.RequestAnimation(attack.animationClip, attack.TotalTime);
        }

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input)
        {
            return Runner != null ? ComboTransitions(input) : SingleAttackTransitions(input);
        }

        PlayerStateId? ComboTransitions(in PlayerInputFrame input)
        {
            ComboStep current = Runner.Current;
            if (current == null)
                return Finished(input);

            if (current != playing)
                BeginStep(current); // the combo moved on to its next step

            // Dodge and jump cut it short where the attack allows (recovery; for Spark a dash at any moment and a jump
            // outside the swing). Both reset the combo.
            if (Runner.CanDodgeCancel && Player.DodgeRequested && Player.CanDodge)
                return PlayerStateId.Dodge;
            if (Runner.CanJumpCancel && Player.JumpBuffered && Player.Motor.IsGrounded)
            {
                Runner.Reset();
                return PlayerStateId.Jump;
            }
            return null;
        }

        PlayerStateId? SingleAttackTransitions(in PlayerInputFrame input)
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
            return Finished(input);
        }

        PlayerStateId Finished(in PlayerInputFrame input)
        {
            if (!Player.Motor.IsGrounded)
                return PlayerStateId.Fall;
            return Player.IsMovingOrTryingTo(input) ? PlayerStateId.Run : PlayerStateId.Idle;
        }

        public override void Tick(in PlayerInputFrame input, float dt)
        {
            if (attack == null)
                return;

            bool live = Runner != null ? Runner.Phase >= ComboPhase.Active : TimeInState >= attack.startup;
            if (!struck && live)
            {
                struck = true;
                Player.Combat.Strike(attack);
            }

            // An air swing that hasn't connected: light gravity during the wind-up and the swing, so it finishes
            // before he lands (a full jump is too short for these clips).
            Player.AirAttackGravityScale = Runner != null && !Player.Motor.IsGrounded && !Player.IsComboHolding
                                           && attack.kind is AttackKind.AirHold or AttackKind.AirKnockAway
                                           && Runner.Phase != ComboPhase.Recovery
                ? Runner.Tuning.airAttackGravityScale
                : 1f;

            if (Runner != null)
            {
                // Launcher hit: the rise replaces its recovery.
                if (Runner.IsLauncherRising)
                {
                    Player.LauncherRiseMovement(dt);
                    return;
                }
                // Air slam: hang during the wind-up, then straight down until landing (no cancelling once it falls).
                if (attack.kind == AttackKind.AirSlam && !Runner.SlamHasLanded && !Player.Motor.IsGrounded)
                {
                    bool dive = Runner.Phase != ComboPhase.Startup;
                    if (dive && !diving)
                    {
                        diving = true;
                        Player.Combat.RequestAnimation(attack.animationClip + "_Loop", 0f);
                    }
                    Player.AirSlamMovement(dt, dive, Runner.Tuning.airSlamSpeed);
                    return;
                }
            }

            float moveShare = Player.Motor.IsGrounded ? attack.groundMoveMultiplier : attack.airMoveMultiplier;
            float attackTime = Runner != null ? Runner.AttackTime : TimeInState;
            Player.AttackMovement(input, dt, attack, attackTime, moveShare);
        }
    }
}
