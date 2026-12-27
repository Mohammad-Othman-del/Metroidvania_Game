using System;

namespace Metroidvania.Combat
{
    /// <summary>One attack-button press: which button, and whether up was held (up + Heavy = launcher).</summary>
    public readonly struct ComboPress
    {
        public readonly ComboButton Button;
        public readonly bool Up;

        public ComboPress(ComboButton button, bool up)
        {
            Button = button;
            Up = up;
        }

        public bool IsLauncher => Button == ComboButton.Heavy && Up;

        public override string ToString() => IsLauncher ? "W+H" : Button == ComboButton.Light ? "L" : "H";
    }

    /// <summary>Where the current attack is in its startup → active → recovery timeline.</summary>
    public enum ComboPhase : byte { None, Startup, Active, Recovery }

    /// <summary>
    /// The combo rules, as plain C# (no Unity objects), so they can be tested on their own and run the
    /// same way for every character. It reads the trees from a <see cref="ComboDefinition"/> and the shared
    /// numbers from <see cref="CombatTuning"/>; the player's Attack state plays whatever step it starts.
    ///
    /// Rules (from the combo spec):
    /// - One press is stored, the latest, made any time after the current attack's startup.
    /// - A press that continues the combo starts at <see cref="CombatTuning.nextAttackOpensAt"/> into recovery.
    ///   A press that doesn't ("none"), or any press during a finisher, waits for the full recovery and
    ///   then starts a new combo. Presses are never thrown away.
    /// - Up + Heavy on the ground is the launcher, in place of the next attack (not during a finisher).
    /// - The combo resets <see cref="CombatTuning.comboResetDelay"/> after recovery ends.
    /// - In the air: air lights that hit hold the attacker up (at most <see cref="CombatTuning.maxAirFloats"/>
    ///   holds before landing), through the wind-up of the air finisher or slam that follows; the air finisher stops further attacks until landing; landing during an
    ///   air attack ends it; the air slam lasts until landing, then recovers.
    /// Being hurt, downed, killed, dodging or changing room calls <see cref="Reset"/>.
    /// </summary>
    public sealed class ComboRunner
    {
        readonly ComboDefinition combo;
        readonly CombatTuning tuning;

        ComboStep chain;        // the combo so far ends with this step; the next press continues from it
        bool chainIsAir;
        bool airTreeNext;       // a launcher hit: the next press continues in the air tree
        ComboPress? stored;
        float storedAge;
        float windowLeft;       // between attacks: seconds before the combo resets
        float attackEnd;        // when the current attack is over
        float nextOpensAt;      // when a press that continues the combo may start the next attack
        float recoveryStart;
        bool floatUsedThisAttack;
        bool launcherRising;
        bool slamLanded;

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

        public ComboPress? StoredPress => stored;

        /// <summary>The combo so far, e.g. "LLH" or "Air LL" (empty when there is no combo).</summary>
        public string ComboString => chain != null ? chain.id : "";

        /// <summary>The last combo completed (a finisher, or a step marked "completes combo" like L H L).</summary>
        public string LastCompleted { get; private set; } = "";

        /// <summary>Air holds left before landing.</summary>
        public int FloatsLeft { get; private set; }

        /// <summary>An air light hit: attacker (and target) stop falling until the combo window ends.</summary>
        public bool IsHolding { get; private set; }

        /// <summary>After the air finisher: no attacks until landing.</summary>
        public bool AirAttacksLocked { get; private set; }

        /// <summary>The current attack is an air-tree step.</summary>
        public bool CurrentIsAir => Current != null && combo.IsAirStep(Current);

        /// <summary>A launcher hit: the rise replaces its recovery.</summary>
        public bool IsLauncherRising => launcherRising;

        /// <summary>The air slam has touched down and is in its recovery.</summary>
        public bool SlamHasLanded => slamLanded;

        /// <summary>Seconds until the combo resets if nothing more is pressed.</summary>
        public float WindowLeft => IsAttacking ? attackEnd - AttackTime + tuning.comboResetDelay : chain != null ? windowLeft : 0f;

        public ComboPhase Phase
        {
            get
            {
                if (Current == null)
                    return ComboPhase.None;
                if (AttackTime < Current.attack.startup)
                    return ComboPhase.Startup;
                return AttackTime < recoveryStart ? ComboPhase.Active : ComboPhase.Recovery;
            }
        }

        /// <summary>
        /// Dodge or jump may cut the recovery short: any time in recovery for normal attacks, only from
        /// <see cref="CombatTuning.finisherCancelFrom"/> for finishers. Never during a launcher's rise or a slam's dive.
        /// </summary>
        public bool CanCancelRecovery
        {
            get
            {
                if (Phase != ComboPhase.Recovery || launcherRising)
                    return false;
                if (Current.attack.kind == AttackKind.AirSlam && !slamLanded)
                    return false;
                if (!Current.endsCombo)
                    return true;
                float length = attackEnd - recoveryStart;
                return length <= 0f || (AttackTime - recoveryStart) / length >= tuning.finisherCancelFrom;
            }
        }

        /// <summary>
        /// A dodge may cut the attack short now: in recovery as above, or at any moment for attacks that allow it (Spark),
        /// except during an air slam's dive.
        /// </summary>
        public bool CanDodgeCancel
        {
            get
            {
                if (Current == null)
                    return false;
                if (!Current.attack.dodgeCancelsAnytime)
                    return Current.attack.dodgeCancelsRecovery && CanCancelRecovery;
                return !(Current.attack.kind == AttackKind.AirSlam && Phase != ComboPhase.Startup && !slamLanded);
            }
        }

        /// <summary>
        /// A jump may cut the attack short now: in recovery as above, or for attacks that allow it (Spark) in the wind-up and
        /// anywhere in the recovery, but never during the swing, a launcher's rise or an air slam.
        /// </summary>
        public bool CanJumpCancel
        {
            get
            {
                if (Current == null)
                    return false;
                AttackDefinition attack = Current.attack;
                if (!attack.jumpCancelsOutsideSwing)
                    return attack.jumpCancelsRecovery && CanCancelRecovery;
                if (launcherRising || attack.kind == AttackKind.AirSlam)
                    return false;
                return Phase == ComboPhase.Startup || Phase == ComboPhase.Recovery;
            }
        }

        /// <summary>A step started (the first of a combo or the next one).</summary>
        public event Action<ComboStep> StepStarted;

        /// <summary>A combo was completed; carries the step id (e.g. "LLLL", "LHL").</summary>
        public event Action<string> ComboCompleted;

        /// <summary>The air slam touched down (landing impact, then its recovery on the ground).</summary>
        public event Action<ComboStep> SlamLanded;

        // ------------------------------------------------------------------ input

        /// <summary>
        /// Stores a press (the latest wins). Presses during the current attack's startup don't count.
        /// Returns whether it was stored.
        /// </summary>
        public bool Press(ComboButton button, bool upHeld)
        {
            if (Current != null && AttackTime < Current.attack.startup)
                return false;
            stored = new ComboPress(button, upHeld);
            storedAge = 0f;
            return true;
        }

        /// <summary>Is there a stored press that could start an attack right now (from idle, run, jump or fall)?</summary>
        public bool HasStartablePress(bool grounded) =>
            Current == null && stored.HasValue && Resolve(stored.Value, grounded, out _, out _);

        // ------------------------------------------------------------------ time

        /// <summary>
        /// Advances time. While attacking, returns the next step if a stored press just started it
        /// (otherwise null). Between attacks it counts down the combo window and the press buffer.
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
            ComboPress press = stored.Value;
            stored = null;
            return Resolve(press, grounded, out ComboStep next, out bool continues) ? StartStep(next, continues) : null;
        }

        ComboStep TickAttack(float dt, bool grounded)
        {
            AttackTime += dt;
            AttackDefinition attack = Current.attack;

            // An air light that missed: the hold from the previous hit ends with its active window.
            if (attack.kind == AttackKind.AirHold && !floatUsedThisAttack && IsHolding && AttackTime >= recoveryStart)
                IsHolding = false;

            if (attack.kind is AttackKind.AirKnockAway or AttackKind.AirSlam && AttackTime >= attack.startup)
                IsHolding = false; // the finisher or the slam strikes: both fall

            if (stored.HasValue)
            {
                if (Resolve(stored.Value, grounded, out ComboStep next, out bool continues))
                {
                    if (AttackTime >= (continues ? nextOpensAt : attackEnd))
                    {
                        stored = null;
                        return StartStep(next, continues);
                    }
                }
                else
                    stored = null; // can't attack at all now (after the air finisher, until landing)
            }

            if (AttackTime >= attackEnd)
                FinishAttack();
            return null;
        }

        // ------------------------------------------------------------------ what a press leads to

        /// <summary>
        /// Which step this press starts, and whether it continues the combo (true: may start early, at the
        /// opening in recovery) or starts a new one (false: waits for the full recovery).
        /// </summary>
        bool Resolve(ComboPress press, bool grounded, out ComboStep next, out bool continues)
        {
            bool air = !grounded;
            next = null;
            continues = false;

            if (air && AirAttacksLocked)
                return false;

            // Up + Heavy on the ground: the launcher, in place of the next attack (not during a finisher).
            if (!air && press.IsLauncher)
            {
                next = combo.Launcher;
                continues = Current == null || !Current.endsCombo;
                return next != null;
            }

            // After a launcher hit the combo carries on in the air tree.
            if (air && airTreeNext)
            {
                next = combo.FirstStep(press.Button, air: true);
                continues = true;
                return next != null;
            }

            bool sameTree = chain != null && chainIsAir == air;
            if (sameTree && !chain.endsCombo)
            {
                ComboStep follow = combo.Next(chain, press.Button);
                if (follow != null)
                {
                    next = follow;
                    continues = true;
                    return true;
                }
            }

            // Not part of this combo ("none"), after a finisher, or a different tree: a new combo.
            next = combo.FirstStep(press.Button, air);
            return next != null;
        }

        ComboStep StartStep(ComboStep step, bool continuesCombo)
        {
            if (!continuesCombo)
                EndCombo();

            AttackDefinition attack = step.attack;
            Current = step;
            AttackTime = 0f;
            chain = step;
            chainIsAir = combo.IsAirStep(step);
            airTreeNext = false;
            floatUsedThisAttack = false;
            launcherRising = false;
            slamLanded = false;

            recoveryStart = attack.startup + attack.active;
            attackEnd = attack.TotalTime;
            nextOpensAt = attack.NextOpensAt(tuning);

            // The air finisher and the slam end the hold, but only once their wind-up is over (see TickAttack): otherwise
            // attacker and enemy would be on the ground before a long wind-up is done.
            if (attack.kind is not (AttackKind.AirHold or AttackKind.AirKnockAway or AttackKind.AirSlam))
                IsHolding = false;
            if (attack.kind == AttackKind.AirKnockAway)
                AirAttacksLocked = true;   // no more attacks until landing

            if (step.completesCombo)
            {
                LastCompleted = step.id;
                ComboCompleted?.Invoke(step.id);
            }
            StepStarted?.Invoke(step);
            return step;
        }

        void FinishAttack()
        {
            bool finisher = Current.endsCombo;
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
            chainIsAir = false;
            airTreeNext = false;
            IsHolding = false;
            windowLeft = 0f;
        }

        // ------------------------------------------------------------------ events from the game

        /// <summary>
        /// An air light hit something. Returns true if the attacker should hold in the air (a float was
        /// available or already used by this attack).
        /// </summary>
        public bool OnAirHoldHit()
        {
            if (Current == null || Current.attack.kind != AttackKind.AirHold)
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
        /// The launcher hit: the rise replaces its recovery, the next press goes to the air tree, and the attacker
        /// hangs at the top for the combo window so the first air hit can connect (this doesn't use a float).
        /// </summary>
        public void OnLauncherHit()
        {
            if (Current == null || Current.attack.kind != AttackKind.Launcher || launcherRising)
                return;
            launcherRising = true;
            airTreeNext = true;
            IsHolding = true;
            float top = AttackTime + tuning.launchRiseTime;
            recoveryStart = Math.Min(recoveryStart, AttackTime);
            attackEnd = top;
            nextOpensAt = top;
        }

        /// <summary>Touched the ground: floats refill, air attacks end, the slam goes into its recovery.</summary>
        public void OnLanded()
        {
            FloatsLeft = tuning.maxAirFloats;
            AirAttacksLocked = false;
            IsHolding = false;

            if (Current != null && CurrentIsAir)
            {
                if (Current.attack.kind == AttackKind.AirSlam)
                {
                    if (!slamLanded)
                    {
                        slamLanded = true;
                        recoveryStart = AttackTime;
                        attackEnd = AttackTime + Current.attack.recovery;
                        nextOpensAt = attackEnd;
                        SlamLanded?.Invoke(Current);
                    }
                    return;
                }
                Reset(); // landed during an air attack: it ends, and so does the combo
            }
            else if (Current == null && chainIsAir)
                EndCombo();
        }

        /// <summary>
        /// Online: the host refused the launch or hold this machine predicted. Stop holding and fall normally;
        /// a launcher still rising stops where it is (its rise is over). The combo itself can carry on.
        /// </summary>
        public void EndHold()
        {
            IsHolding = false;
            if (launcherRising && Current != null)
            {
                launcherRising = false;
                airTreeNext = false;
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
            slamLanded = false;
            EndCombo();
        }
    }
}
