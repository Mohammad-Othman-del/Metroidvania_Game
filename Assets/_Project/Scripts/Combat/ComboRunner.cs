using System;

namespace Metroidvania.Combat
{
    /// <summary>Where the current attack is in its startup → active → recovery timeline.</summary>
    public enum ComboPhase : byte { None, Startup, Active, Recovery }

    /// <summary>
    /// The combo rules, as plain C# (no Unity objects), so they can be tested on their own and run the same way for every
    /// character. It plays the lists of a <see cref="ComboDefinition"/> with the shared numbers from
    /// <see cref="CombatTuning"/>; the player's Attack state plays whatever step it starts.
    ///
    /// Rules:
    /// - One attack button. A press is stored at any time (the latest one wins) and used as soon as the next attack may
    ///   start: the current attack's <see cref="AttackDefinition.NextOpensAt"/>. One press is one attack.
    /// - On the ground each press plays the next ground hit; after the last one (the finisher) the next press starts a new
    ///   combo, from about halfway through its recovery (its nextAttackAfter).
    /// - Up + attack on the ground is the launcher, in place of the next ground hit. During the last hit it waits like a new
    ///   combo would. A launcher hit carries the combo into the air.
    /// - In the air each press plays the next air hit (after a launcher or a normal jump; up doesn't matter). Air hits that
    ///   land hold attacker and enemy up (at most <see cref="CombatTuning.maxAirFloats"/> holds before landing), through
    ///   the wind-up of the hit after; the last air hit knocks the enemy away and no air attack starts until landing.
    ///   Landing during an air attack ends it.
    /// - The combo resets <see cref="CombatTuning.comboResetDelay"/> after an attack ends if nothing follows.
    /// Being hurt, downed, killed, dodging or changing room calls <see cref="Reset"/>.
    /// </summary>
    public sealed class ComboRunner
    {
        readonly ComboDefinition combo;
        readonly CombatTuning tuning;

        ComboStep chain;        // the combo so far ends with this step; the next press continues from it
        bool airNext;           // a launcher hit: the next press starts the air hits
        bool? stored;           // the stored press: null = none, true = up was held
        float storedAge;
        float windowLeft;       // between attacks: seconds before the combo resets
        float attackEnd;        // when the current attack is over
        float nextOpensAt;      // when the next attack (of this combo or a new one) may start
        float recoveryStart;
        bool floatUsedThisAttack;
        bool launcherRising;

        public ComboRunner(ComboDefinition combo, CombatTuning tuning)
        {
            this.combo = combo;
            this.tuning = tuning;
            FloatsLeft = tuning.maxAirFloats;
        }

        public ComboDefinition Definition => combo;
        public CombatTuning Tuning => tuning;

        // ------------------------------------------------------------------ state

        /// <summary>The step playing now, or null between attacks.</summary>
        public ComboStep Current { get; private set; }

        /// <summary>Seconds since the current attack started.</summary>
        public float AttackTime { get; private set; }

        public bool IsAttacking => Current != null;

        /// <summary>The stored press: null = none, true = up was held with it.</summary>
        public bool? StoredPress => stored;

        /// <summary>The last step of the combo so far, e.g. "Ground 2" (empty when there is no combo).</summary>
        public string ComboName => chain != null ? chain.Name : "";

        /// <summary>Air holds left before landing.</summary>
        public int FloatsLeft { get; private set; }

        /// <summary>An air hit landed: attacker (and target) stop falling until the combo window ends.</summary>
        public bool IsHolding { get; private set; }

        /// <summary>After the last air hit: no air attacks until landing.</summary>
        public bool AirAttacksLocked { get; private set; }

        /// <summary>The current attack is an air hit.</summary>
        public bool CurrentIsAir => Current != null && Current.Kind == ComboStepKind.Air;

        /// <summary>A launcher hit: the rise replaces its recovery.</summary>
        public bool IsLauncherRising => launcherRising;

        /// <summary>Seconds until the combo resets if nothing more is pressed.</summary>
        public float WindowLeft => IsAttacking ? attackEnd - AttackTime + tuning.comboResetDelay : chain != null ? windowLeft : 0f;

        public ComboPhase Phase
        {
            get
            {
                if (Current == null)
                    return ComboPhase.None;
                if (AttackTime < Current.Attack.startup)
                    return ComboPhase.Startup;
                return AttackTime < recoveryStart ? ComboPhase.Active : ComboPhase.Recovery;
            }
        }

        /// <summary>
        /// Dodge or jump may cut the recovery short: any time in recovery for normal hits, only from
        /// <see cref="CombatTuning.finisherCancelFrom"/> for the last hits. Never during a launcher's rise.
        /// </summary>
        public bool CanCancelRecovery
        {
            get
            {
                if (Phase != ComboPhase.Recovery || launcherRising)
                    return false;
                if (!Current.IsLast)
                    return true;
                float length = attackEnd - recoveryStart;
                return length <= 0f || (AttackTime - recoveryStart) / length >= tuning.finisherCancelFrom;
            }
        }

        /// <summary>A dodge may cut the attack short now: in recovery as above, or at any moment for attacks that allow it (Spark).</summary>
        public bool CanDodgeCancel
        {
            get
            {
                if (Current == null)
                    return false;
                if (!Current.Attack.dodgeCancelsAnytime)
                    return Current.Attack.dodgeCancelsRecovery && CanCancelRecovery;
                return true;
            }
        }

        /// <summary>
        /// A jump may cut the attack short now: in recovery as above, or for attacks that allow it (Spark) in the wind-up and
        /// anywhere in the recovery, but never during the swing or a launcher's rise.
        /// </summary>
        public bool CanJumpCancel
        {
            get
            {
                if (Current == null)
                    return false;
                AttackDefinition attack = Current.Attack;
                if (!attack.jumpCancelsOutsideSwing)
                    return attack.jumpCancelsRecovery && CanCancelRecovery;
                if (launcherRising)
                    return false;
                return Phase == ComboPhase.Startup || Phase == ComboPhase.Recovery;
            }
        }

        /// <summary>An ability may cut the attack short now: in its wind-up or recovery, never during the swing or a launcher's rise.</summary>
        public bool CanBeInterrupted => Current != null && !launcherRising && Phase is ComboPhase.Startup or ComboPhase.Recovery;

        /// <summary>A step started (the first of a combo or the next one).</summary>
        public event Action<ComboStep> StepStarted;

        // ------------------------------------------------------------------ input

        /// <summary>Stores a press (the latest wins), at any time. <paramref name="upHeld"/>: up was held when it was pressed.</summary>
        public void Press(bool upHeld)
        {
            stored = upHeld;
            storedAge = 0f;
        }

        /// <summary>Is there a stored press that could start an attack right now (from idle, run, jump or fall)?</summary>
        public bool HasStartablePress(bool grounded) =>
            Current == null && stored.HasValue && Resolve(stored.Value, grounded, out _);

        // ------------------------------------------------------------------ time

        /// <summary>
        /// Advances time. While attacking, returns the next step if a stored press just started it (otherwise null).
        /// Between attacks it counts down the combo window and the press buffer.
        /// </summary>
        public ComboStep Tick(float dt, bool grounded)
        {
            if (Current != null)
                return TickAttack(dt, grounded);

            if (chain != null)
            {
                windowLeft -= dt;
                if (windowLeft <= 0f)
                    EndCombo();
            }
            if (stored.HasValue)
            {
                storedAge += dt;
                if (storedAge > tuning.pressBufferTime)
                    stored = null;
            }
            return null;
        }

        /// <summary>From idle, run, jump or fall: starts the stored press. Returns the step, or null if none.</summary>
        public ComboStep TryStartStored(bool grounded)
        {
            if (Current != null || !stored.HasValue)
                return null;
            bool up = stored.Value;
            stored = null;
            return Resolve(up, grounded, out ComboStep next) ? StartStep(next) : null;
        }

        ComboStep TickAttack(float dt, bool grounded)
        {
            AttackTime += dt;
            AttackDefinition attack = Current.Attack;

            // An air hit that missed: the hold from the previous hit ends with its active window.
            if (attack.kind == AttackKind.AirHold && !floatUsedThisAttack && IsHolding && AttackTime >= recoveryStart)
                IsHolding = false;

            if (attack.kind == AttackKind.AirKnockAway && AttackTime >= attack.startup)
                IsHolding = false; // the last air hit strikes: both fall

            if (stored.HasValue)
            {
                if (!Resolve(stored.Value, grounded, out ComboStep next))
                    stored = null; // can't attack at all now (after the last air hit, until landing)
                else if (AttackTime >= nextOpensAt)
                {
                    stored = null;
                    return StartStep(next);
                }
            }

            if (AttackTime >= attackEnd)
                FinishAttack();
            return null;
        }

        // ------------------------------------------------------------------ what a press leads to

        /// <summary>Which step a press starts now: the next hit of the combo, or the first of a new one.</summary>
        bool Resolve(bool up, bool grounded, out ComboStep next)
        {
            next = null;
            if (!grounded)
            {
                if (AirAttacksLocked)
                    return false;
                bool continues = !airNext && chain != null && chain.Kind == ComboStepKind.Air && !chain.IsLast;
                next = continues ? combo.Next(chain) : combo.FirstAir;
                return next != null;
            }

            if (up)
            {
                next = combo.Launcher;
                return next != null;
            }
            bool goesOn = chain != null && chain.Kind == ComboStepKind.Ground && !chain.IsLast;
            next = goesOn ? combo.Next(chain) : combo.FirstGround;
            return next != null;
        }

        ComboStep StartStep(ComboStep step)
        {
            // Anything but the next hit of this combo (or the air hits after a launcher hit) starts a new combo.
            bool continues = chain != null && (combo.Next(chain) == step
                                               || (step.Kind == ComboStepKind.Launcher && chain.Kind == ComboStepKind.Ground)
                                               || (airNext && step == combo.FirstAir));
            if (!continues)
                EndCombo();

            AttackDefinition attack = step.Attack;
            Current = step;
            AttackTime = 0f;
            chain = step;
            airNext = false;
            floatUsedThisAttack = false;
            launcherRising = false;

            recoveryStart = attack.startup + attack.active;
            attackEnd = attack.TotalTime;
            nextOpensAt = attack.NextOpensAt(tuning);

            // The last air hit ends the hold, but only once its wind-up is over (see TickAttack): otherwise attacker and
            // enemy would be on the ground before a long wind-up is done.
            if (attack.kind is not (AttackKind.AirHold or AttackKind.AirKnockAway))
                IsHolding = false;
            if (attack.kind == AttackKind.AirKnockAway)
                AirAttacksLocked = true; // no more air attacks until landing

            StepStarted?.Invoke(step);
            return step;
        }

        void FinishAttack()
        {
            bool finisher = Current.IsLast;
            Current = null;
            AttackTime = 0f;
            launcherRising = false;
            windowLeft = tuning.comboResetDelay;
            if (finisher)
                EndCombo(); // the next press starts a new combo anyway
        }

        void EndCombo()
        {
            chain = null;
            airNext = false;
            IsHolding = false;
            windowLeft = 0f;
        }

        // ------------------------------------------------------------------ events from the game

        /// <summary>
        /// An air hit landed. Returns true if the attacker should hold in the air (a float was available or already used by
        /// this attack).
        /// </summary>
        public bool OnAirHoldHit()
        {
            if (Current == null || Current.Attack.kind != AttackKind.AirHold)
                return false;
            if (floatUsedThisAttack)
                return IsHolding;
            if (FloatsLeft <= 0)
                return false;
            FloatsLeft--;
            floatUsedThisAttack = true;
            IsHolding = true;
            return true;
        }

        /// <summary>
        /// The launcher hit: the rise replaces its recovery, the next press starts the air hits, and the attacker hangs at the
        /// top for the combo window so the first air hit can connect (this doesn't use a float).
        /// </summary>
        public void OnLauncherHit()
        {
            if (Current == null || Current.Attack.kind != AttackKind.Launcher || launcherRising)
                return;
            launcherRising = true;
            airNext = true;
            IsHolding = true;
            float top = AttackTime + tuning.launchRiseTime;
            recoveryStart = Math.Min(recoveryStart, AttackTime);
            attackEnd = top;
            nextOpensAt = top;
        }

        /// <summary>Touched the ground: floats refill, air attacks are allowed again, and an air attack (and its combo) ends.</summary>
        public void OnLanded()
        {
            FloatsLeft = tuning.maxAirFloats;
            AirAttacksLocked = false;
            IsHolding = false;

            if (CurrentIsAir)
                Reset();
            else if (Current == null && chain != null && chain.Kind == ComboStepKind.Air)
                EndCombo();
        }

        /// <summary>
        /// Online: the host refused the launch or hold this machine predicted. Stop holding and fall normally; a launcher
        /// still rising stops where it is (its rise is over). The combo itself can carry on.
        /// </summary>
        public void EndHold()
        {
            IsHolding = false;
            if (launcherRising && Current != null)
            {
                launcherRising = false;
                airNext = false;
                recoveryStart = Math.Min(recoveryStart, AttackTime);
                attackEnd = AttackTime;
                nextOpensAt = AttackTime;
            }
        }

        /// <summary>Hurt, downed, killed, dodged or changed room: the combo and the stored press are gone.</summary>
        public void Reset()
        {
            Current = null;
            AttackTime = 0f;
            stored = null;
            launcherRising = false;
            EndCombo();
        }
    }
}
