using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// The host's check on a client's combo (GDD: the host validates all damage). The client announces each
    /// step it starts (step id + a counter); this remembers the last few and decides whether each one could
    /// really follow the one before, and whether a hit claimed for a step is possible: that step was
    /// announced and accepted, the hit comes inside its timing, and the target is within its reach.
    /// Damage then comes from the host's own attack data, never from the client.
    /// Plain C# so it can be tested on its own.
    /// </summary>
    public sealed class ComboValidator
    {
        const int History = 4;
        const float ReachSlack = 2f;      // metres: positions differ a little between machines online
        const float VerticalSlack = 2.5f; // metres: launches and holds are a little out of step online
        const float SlamReach = 6f;       // the slam hits on the way down

        struct Entry
        {
            public ComboStep Step;
            public byte Serial;
            public double Time;
            public bool Valid;
        }

        readonly ComboDefinition combo;
        readonly CombatTuning tuning;
        readonly Entry[] entries = new Entry[History];
        int count;

        public ComboValidator(ComboDefinition combo, CombatTuning tuning)
        {
            this.combo = combo;
            this.tuning = tuning;
        }

        float Slack => tuning != null ? tuning.hostTimingSlack : 0.25f;

        /// <summary>The last step announced, valid or not (debugging).</summary>
        public ComboStep LastStep => count > 0 ? entries[0].Step : null;

        /// <summary>
        /// A client started step <paramref name="index"/> (network id) at <paramref name="time"/>. Returns whether it
        /// could follow the previous step: a start step (L, H, W+H, Air L, Air H) after the previous attack reached
        /// its recovery, or the step the tree says comes next, no earlier than the opening in recovery.
        /// Allows <see cref="CombatTuning.hostTimingSlack"/> for lag.
        /// </summary>
        public bool OnStepStarted(int index, byte serial, double time)
        {
            ComboStep step = combo != null ? combo.At(index) : null;
            bool valid = step != null && step.attack != null;

            if (valid && count > 0 && entries[0].Step != null)
            {
                ComboStep previous = entries[0].Step;
                AttackDefinition a = previous.attack;
                double gap = time - entries[0].Time;

                bool follows = combo.Next(previous, ComboButton.Light) == step || combo.Next(previous, ComboButton.Heavy) == step
                               || (step == combo.Launcher && !previous.endsCombo && !combo.IsAirStep(previous));
                bool isStart = IsStartStep(step);

                if (follows)
                {
                    // Continuing: not before the opening in recovery (a launcher's rise only needs its wind-up).
                    float opening = a.kind == AttackKind.Launcher ? a.startup : a.NextOpensAt(tuning);
                    valid = gap >= opening - Slack;
                }
                else if (isStart)
                {
                    // A new combo: not before the previous attack at least reached its recovery (dodge cancels,
                    // landings and launcher rises can start one before the full recovery).
                    // Attacks a dash may cut short at any moment (Spark) can be followed by a new combo at any time.
                    valid = a.dodgeCancelsAnytime || gap >= a.startup + (a.kind == AttackKind.Launcher ? 0f : a.active) - Slack;
                }
                else
                    valid = false; // a mid-combo step that can't follow this one
            }
            else if (valid)
                valid = IsStartStep(step); // the first step must be one that starts a combo

            for (int i = History - 1; i > 0; i--)
                entries[i] = entries[i - 1];
            entries[0] = new Entry { Step = step, Serial = serial, Time = time, Valid = valid };
            count = Mathf.Min(count + 1, History);
            return valid;
        }

        /// <summary>
        /// Can a hit claimed for step <paramref name="index"/> (announced with <paramref name="serial"/>) land at
        /// <paramref name="time"/> on a target <paramref name="offset"/> away from the attacker (target minus attacker,
        /// facing ignored)? Returns the host's own attack for it.
        /// </summary>
        public bool CheckHit(int index, byte serial, double time, Vector2 offset, out AttackDefinition attack)
        {
            attack = null;
            for (int i = 0; i < count; i++)
            {
                Entry e = entries[i];
                if (e.Serial != serial || e.Step == null || combo.IndexOf(e.Step) != index)
                    continue;
                if (!e.Valid)
                    return false;

                AttackDefinition a = e.Step.attack;
                double since = time - e.Time;
                float latest = a.TotalTime + (a.kind == AttackKind.Launcher ? tuning.launchRiseTime : 0f) + Slack;
                if (since < a.startup - Slack || since > latest)
                    return false; // before it could strike, or long after it ended

                float reachX = Mathf.Abs(a.hitboxCenter.x) + a.hitboxSize.x * 0.5f + ReachSlack;
                float reachY = a.kind == AttackKind.AirSlam ? SlamReach : Mathf.Abs(a.hitboxCenter.y) + a.hitboxSize.y * 0.5f + VerticalSlack;
                if (Mathf.Abs(offset.x) > reachX || Mathf.Abs(offset.y) > reachY)
                    return false;

                attack = a;
                return true;
            }
            return false; // never announced (or too long ago)
        }

        /// <summary>Is the most recent accepted step of this kind (for launch, hold, knock-away and slam requests)?</summary>
        public bool CurrentStepIs(AttackKind kind, double time)
        {
            if (count == 0 || !entries[0].Valid || entries[0].Step == null)
                return false;
            AttackDefinition a = entries[0].Step.attack;
            float latest = a.TotalTime + tuning.launchRiseTime + tuning.comboResetDelay + Slack;
            return a.kind == kind && time - entries[0].Time <= latest;
        }

        bool IsStartStep(ComboStep step) =>
            step == combo.FirstStep(ComboButton.Light, false) || step == combo.FirstStep(ComboButton.Heavy, false)
            || step == combo.Launcher
            || step == combo.FirstStep(ComboButton.Light, true) || step == combo.FirstStep(ComboButton.Heavy, true);
    }
}
