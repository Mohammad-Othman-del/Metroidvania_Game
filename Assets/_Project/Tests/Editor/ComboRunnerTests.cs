using System;
using System.Collections.Generic;
using System.Linq;
using Metroidvania.Combat;
using Metroidvania.EditorTools;
using NUnit.Framework;
using UnityEditor;

namespace Metroidvania.Tests
{
    /// <summary>
    /// Window > General > Test Runner > EditMode > Run All.
    /// Runs the combo rules on their own (no scene, no Play mode) with the default combos and values from
    /// Tools > Metroidvania > Combat > Create Combo Assets, for both characters. Each press is made the moment the previous
    /// attack starts, the way an eager player would.
    /// </summary>
    public class ComboRunnerTests
    {
        const float Dt = 1f / 120f;

        // ------------------------------------------------------------------ helpers

        static ComboRunner NewRunner(string character)
        {
            ComboDefinition combo = ComboSetup.BuildInMemory(character, out CombatTuning tuning);
            return new ComboRunner(combo, tuning);
        }

        /// <summary>One player step: time passes; when not attacking, a stored press starts (Idle/Run/Fall → Attack).</summary>
        static void Step(ComboRunner runner, bool grounded)
        {
            runner.Tick(Dt, grounded);
            if (!runner.IsAttacking)
                runner.TryStartStored(grounded);
        }

        static void Wait(ComboRunner runner, float seconds, bool grounded)
        {
            for (float t = 0f; t < seconds; t += Dt)
                Step(runner, grounded);
        }

        /// <summary>Ticks until the current attack's hitbox is live.</summary>
        static void WaitForActive(ComboRunner runner, bool grounded)
        {
            for (int guard = 0; runner.Phase == ComboPhase.Startup; guard++)
            {
                Assert.Less(guard, 1000, "attack never reached its active phase");
                Step(runner, grounded);
            }
        }

        /// <summary>Ticks while <paramref name="step"/> is playing; returns how far into it the next one started.</summary>
        static float WaitForNextStep(ComboRunner runner, ComboStep step, bool grounded)
        {
            float time = runner.AttackTime;
            for (int guard = 0; runner.Current == step; guard++)
            {
                Assert.Less(guard, 1000, $"{step} never ended");
                time = runner.AttackTime;
                Step(runner, grounded);
            }
            return time + Dt;
        }

        /// <summary>
        /// Presses "A" (attack) or "U" (up + attack) tokens in order, each the moment the previous step starts, and returns
        /// the names of the steps they started. <paramref name="onStart"/> runs right after each step starts (e.g. to report
        /// a hit).
        /// </summary>
        static List<string> Play(ComboRunner runner, string presses, bool grounded, Action<ComboStep> onStart = null)
        {
            var started = new List<string>();
            int count = 0;
            void Count(ComboStep _) => count++;
            runner.StepStarted += Count;
            try
            {
                foreach (string token in presses.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    runner.Press(token == "U");
                    int before = count;
                    for (int guard = 0; count == before; guard++)
                    {
                        Step(runner, grounded);
                        Assert.Less(guard, 4000, $"'{token}' never started an attack (so far: {string.Join(" ", started)})");
                    }
                    started.Add(runner.Current.Name);
                    onStart?.Invoke(runner.Current);
                }
            }
            finally
            {
                runner.StepStarted -= Count;
            }
            return started;
        }

        static string Presses(int count) => string.Join(" ", Enumerable.Repeat("A", count));

        static void AssertSteps(IEnumerable<string> expected, List<string> actual) =>
            Assert.AreEqual(string.Join(" | ", expected), string.Join(" | ", actual));

        /// <summary>Plays the whole air combo in the air, with every hit but the last one landing and holding.</summary>
        static void PlayAirCombo(ComboRunner runner)
        {
            int hits = runner.Definition.airHits.Count;
            Play(runner, Presses(hits), grounded: false, step =>
            {
                if (step.IsLast)
                    return;
                WaitForActive(runner, false);
                Assert.IsTrue(runner.OnAirHoldHit(), $"{step} holds");
            });
        }

        // ------------------------------------------------------------------ ground combo

        [TestCase("Forge", 3)]
        [TestCase("Spark", 4)]
        public void GroundComboPlaysEveryHitInOrder(string character, int hits)
        {
            ComboRunner runner = NewRunner(character);
            Assert.AreEqual(hits, runner.Definition.groundHits.Count);
            List<string> steps = Play(runner, Presses(hits), grounded: true);
            AssertSteps(Enumerable.Range(1, hits).Select(i => $"Ground {i}"), steps);
            Assert.IsTrue(runner.Current.IsLast, "the last hit is the finisher");
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void PressDuringTheWindUpStartsTheNextHitAtItsOpening(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "A", grounded: true);
            ComboStep first = runner.Current;
            Assert.AreEqual(ComboPhase.Startup, runner.Phase);

            runner.Press(false); // during the wind-up: kept, not thrown away
            Assert.AreEqual(false, runner.StoredPress);
            float startedAt = WaitForNextStep(runner, first, true);

            Assert.AreEqual("Ground 2", runner.Current.Name);
            Assert.That(startedAt, Is.EqualTo(first.Attack.NextOpensAt(runner.Tuning)).Within(Dt + 1e-4f),
                "used as soon as the next hit is allowed");
        }

        [Test]
        public void OnePressIsOneAttack()
        {
            ComboRunner runner = NewRunner("Spark");
            Play(runner, "A", grounded: true);
            runner.Press(false);
            runner.Press(false); // two presses in one wind-up still store one
            ComboStep first = runner.Current;
            WaitForNextStep(runner, first, true);
            ComboStep second = runner.Current;
            Assert.AreEqual("Ground 2", second.Name);
            Wait(runner, second.Attack.TotalTime + 0.05f, true);
            Assert.IsFalse(runner.IsAttacking, "no third hit without a third press");
        }

        [Test]
        public void LatestPressWins()
        {
            ComboRunner runner = NewRunner("Forge");
            Play(runner, "A", grounded: true);
            runner.Press(false);
            runner.Press(true); // up + attack pressed last: the launcher replaces the next hit
            WaitForNextStep(runner, runner.Current, true);
            Assert.AreEqual(ComboStepKind.Launcher, runner.Current.Kind);
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void NewComboStartsHalfwayThroughTheLastHitsRecovery(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, Presses(runner.Definition.groundHits.Count), grounded: true);
            ComboStep finisher = runner.Current;
            AttackDefinition a = finisher.Attack;
            runner.Press(false);
            float startedAt = WaitForNextStep(runner, finisher, true);

            Assert.AreEqual("Ground 1", runner.Current.Name, "after the finisher a new combo starts");
            float halfway = a.startup + a.active + a.recovery * 0.5f;
            Assert.That(startedAt, Is.EqualTo(halfway).Within(Dt + 1e-4f), "about halfway through the recovery");
            Assert.Less(startedAt, a.TotalTime, "no dead time: it doesn't wait for the whole recovery");
        }

        // ------------------------------------------------------------------ launcher

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void LauncherFromIdle(string character)
        {
            ComboRunner runner = NewRunner(character);
            AssertSteps(new[] { "Launcher" }, Play(runner, "U", grounded: true));
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void LauncherReplacesTheNextHitOfAGroundCombo(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "A", grounded: true);
            ComboStep first = runner.Current;
            runner.Press(true);
            float startedAt = WaitForNextStep(runner, first, true);
            Assert.AreEqual("Launcher", runner.Current.Name);
            Assert.That(startedAt, Is.EqualTo(first.Attack.NextOpensAt(runner.Tuning)).Within(Dt + 1e-4f), "in place of Ground 2");
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void LauncherDoesntStartDuringTheLastHit(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, Presses(runner.Definition.groundHits.Count), grounded: true);
            ComboStep finisher = runner.Current;
            WaitForActive(runner, true);
            runner.Press(true);
            float startedAt = WaitForNextStep(runner, finisher, true);
            Assert.AreEqual("Launcher", runner.Current.Name);
            Assert.GreaterOrEqual(startedAt, finisher.Attack.NextOpensAt(runner.Tuning) - 1e-4f,
                "it waits like a new combo, it doesn't cut the finisher short");
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void LauncherHitThenTheAirCombo(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "A U", grounded: true, step =>
            {
                if (step.Kind != ComboStepKind.Launcher)
                    return;
                WaitForActive(runner, true);
                runner.OnLauncherHit();
            });
            Assert.IsTrue(runner.IsLauncherRising);
            int hits = runner.Definition.airHits.Count;
            AssertSteps(Enumerable.Range(1, hits).Select(i => $"Air {i}"), Play(runner, Presses(hits), grounded: false));
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void LauncherHitHangsAtTheTopWithoutUsingAFloat(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "U", grounded: true);
            WaitForActive(runner, true);
            runner.OnLauncherHit();
            Assert.IsTrue(runner.IsHolding, "attacker hangs at the top so the first air hit connects");
            Assert.AreEqual(runner.Tuning.maxAirFloats, runner.FloatsLeft, "the launcher doesn't use a float");

            Wait(runner, runner.Tuning.launchRiseTime + runner.Tuning.comboResetDelay + 0.05f, false);
            Assert.IsFalse(runner.IsHolding, "nothing pressed: when the window ends, both fall");
            Assert.AreEqual("", runner.ComboName);
        }

        // ------------------------------------------------------------------ air combo

        [TestCase("Forge", 3)]
        [TestCase("Spark", 4)]
        public void AirComboAfterANormalJump(string character, int hits)
        {
            ComboRunner runner = NewRunner(character);
            Assert.AreEqual(hits, runner.Definition.airHits.Count);
            AssertSteps(Enumerable.Range(1, hits).Select(i => $"Air {i}"), Play(runner, Presses(hits), grounded: false));
        }

        [Test]
        public void UpPlusAttackInTheAirIsANormalAirAttack()
        {
            ComboRunner runner = NewRunner("Forge");
            AssertSteps(new[] { "Air 1", "Air 2" }, Play(runner, "U U", grounded: false));
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void AirHitsHoldThenTheLastOneKnocksAway(string character)
        {
            ComboRunner runner = NewRunner(character);
            int hits = runner.Definition.airHits.Count;
            Play(runner, Presses(hits - 1), grounded: false, _ =>
            {
                WaitForActive(runner, false);
                Assert.IsTrue(runner.OnAirHoldHit());
            });
            Play(runner, "A", grounded: false);
            ComboStep last = runner.Current;
            Assert.IsTrue(last.IsLast);
            Assert.AreEqual(AttackKind.AirKnockAway, last.Attack.kind, "the last air hit knocks the enemy away");
            Assert.IsFalse(runner.OnAirHoldHit(), "and doesn't hold");
            Assert.AreEqual(ComboPhase.Startup, runner.Phase);
            Assert.IsTrue(runner.IsHolding, "still held up while it winds up");
            WaitForActive(runner, false);
            Assert.IsFalse(runner.IsHolding, "both fall once it strikes");
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void NoAirAttacksUntilLanding(string character)
        {
            ComboRunner runner = NewRunner(character);
            PlayAirCombo(runner);
            Assert.IsTrue(runner.AirAttacksLocked);
            Wait(runner, 2f, false); // the whole last hit
            runner.Press(false);
            Wait(runner, 0.5f, false);
            Assert.IsFalse(runner.IsAttacking, "no air attacks after the last air hit until landing");

            runner.OnLanded();
            Assert.IsFalse(runner.AirAttacksLocked);
            AssertSteps(new[] { "Ground 1" }, Play(runner, "A", grounded: true));
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void FloatLimitUntilLanding(string character)
        {
            ComboRunner runner = NewRunner(character);
            int max = runner.Tuning.maxAirFloats;
            string holding = Presses(runner.Definition.airHits.Count - 1); // every hit but the knock-away
            var holds = new List<bool>();
            void HitAndRecord(ComboStep _)
            {
                WaitForActive(runner, false);
                holds.Add(runner.OnAirHoldHit());
            }

            // Air hits land, the window runs out, and new air combos use up the rest.
            for (int round = 0; round < 3; round++)
            {
                Play(runner, holding, grounded: false, HitAndRecord);
                Wait(runner, 1.5f, false);
                Assert.IsFalse(runner.IsHolding, "when the window runs out, both fall");
            }

            Assert.AreEqual(max, holds.FindAll(h => h).Count, $"at most {max} holds before landing");
            Assert.IsFalse(holds[^1], "no holds left");
            Assert.AreEqual(0, runner.FloatsLeft);

            runner.OnLanded();
            Assert.AreEqual(max, runner.FloatsLeft, "landing refills the holds");
        }

        [Test]
        public void MissedAirHitKeepsFalling()
        {
            ComboRunner runner = NewRunner("Spark");
            Play(runner, "A", grounded: false, _ =>
            {
                WaitForActive(runner, false);
                Assert.IsTrue(runner.OnAirHoldHit());
            });
            Assert.IsTrue(runner.IsHolding);
            Play(runner, "A", grounded: false); // this one misses
            while (runner.Phase != ComboPhase.Recovery)
                Step(runner, false);
            Assert.IsFalse(runner.IsHolding, "a miss ends the hold");
        }

        [Test]
        public void LandingDuringAnAirHitResetsTheCombo()
        {
            ComboRunner runner = NewRunner("Spark");
            Play(runner, "A A", grounded: false);
            runner.OnLanded();
            Assert.IsFalse(runner.IsAttacking);
            Assert.AreEqual("", runner.ComboName);
        }

        // ------------------------------------------------------------------ timing out

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void ComboTimesOut(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "A", grounded: true);
            Wait(runner, runner.Current.Attack.TotalTime + runner.Tuning.comboResetDelay + 0.05f, true);
            Assert.AreEqual("", runner.ComboName, "the combo resets comboResetDelay after recovery");
            AssertSteps(new[] { "Ground 1" }, Play(runner, "A", grounded: true));
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void ComboContinuesInsideTheWindow(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "A", grounded: true);
            Wait(runner, runner.Current.Attack.TotalTime + runner.Tuning.comboResetDelay - 0.1f, true);
            Assert.IsFalse(runner.IsAttacking);
            AssertSteps(new[] { "Ground 2" }, Play(runner, "A", grounded: true));
        }

        // ------------------------------------------------------------------ cancels, interrupts, resets

        [Test]
        public void FinisherRecoveryCancelsOnlyInTheSecondHalf()
        {
            ComboRunner runner = NewRunner("Forge");
            Play(runner, Presses(runner.Definition.groundHits.Count), grounded: true);
            AttackDefinition finisher = runner.Current.Attack;
            float recoveryStart = finisher.startup + finisher.active;
            while (runner.AttackTime < recoveryStart + finisher.recovery * 0.25f)
                Step(runner, true);
            Assert.IsFalse(runner.CanCancelRecovery, "first half of a finisher's recovery");
            while (runner.AttackTime < recoveryStart + finisher.recovery * 0.6f)
                Step(runner, true);
            Assert.IsTrue(runner.CanCancelRecovery, "second half");

            runner = NewRunner("Forge");
            Play(runner, "A", grounded: true);
            while (runner.Phase != ComboPhase.Recovery)
                Step(runner, true);
            Assert.IsTrue(runner.CanCancelRecovery, "normal hits: any time in recovery");
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void AbilitiesMayInterruptInTheWindUpAndRecoveryOnly(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "A", grounded: true);
            Assert.IsTrue(runner.CanBeInterrupted, "wind-up");
            WaitForActive(runner, true);
            Assert.IsFalse(runner.CanBeInterrupted, "not during the swing");
            while (runner.Phase != ComboPhase.Recovery)
                Step(runner, true);
            Assert.IsTrue(runner.CanBeInterrupted, "recovery");

            runner = NewRunner(character);
            Play(runner, "U", grounded: true);
            WaitForActive(runner, true);
            runner.OnLauncherHit();
            Step(runner, false);
            Assert.IsFalse(runner.CanBeInterrupted, "not during a launcher's rise");
        }

        [Test]
        public void ResetClearsComboAndStoredPress()
        {
            ComboRunner runner = NewRunner("Forge");
            Play(runner, "A A", grounded: true);
            runner.Press(false);
            runner.Reset();
            Assert.IsFalse(runner.IsAttacking);
            Assert.IsNull(runner.StoredPress);
            Assert.AreEqual("", runner.ComboName);
        }

        // ------------------------------------------------------------------ charge

        [Test]
        public void BothFullCombosGiveTheSameCharge()
        {
            ComboDefinition forge = ComboSetup.BuildInMemory("Forge", out _);
            ComboDefinition spark = ComboSetup.BuildInMemory("Spark", out _);
            Assert.AreEqual(forge.FullGroundComboCharge, spark.FullGroundComboCharge, "a full ground combo fills both meters the same");
            Assert.AreEqual(24, forge.FullGroundComboCharge);
            Assert.AreEqual(forge.chargePerHit * forge.airHits.Count, spark.chargePerHit * spark.airHits.Count, "and a full air combo too");
        }

        // ------------------------------------------------------------------ mashing

        [TestCase("Forge", true, 1)]
        [TestCase("Forge", false, 2)]
        [TestCase("Spark", true, 3)]
        [TestCase("Spark", false, 4)]
        public void MashingNeverSkipsAnAttackOrGetsStuck(string character, bool grounded, int seed)
        {
            ComboRunner runner = NewRunner(character);
            var random = new Random(seed);
            ComboStep previous = null;
            float previousTime = 0f;
            int attacks = 0;
            bool mashing = true;

            runner.StepStarted += step =>
            {
                if (!mashing)
                    return; // settling afterwards: previous/previousTime aren't tracked there
                attacks++;
                if (previous != null)
                {
                    // The attack that was playing ran at least to its opening before this one.
                    float opening = previous.Attack.NextOpensAt(runner.Tuning);
                    Assert.GreaterOrEqual(previousTime + Dt, opening - 1e-4f, $"{previous} was cut short by {step} at {previousTime:0.000}s");
                }
            };

            float nextPress = 0f;
            for (float t = 0f; t < 12f; t += Dt)
            {
                if (t >= nextPress)
                {
                    runner.Press(random.Next(4) == 0);
                    nextPress = t + 0.01f + (float)random.NextDouble() * 0.06f;
                }
                if (!grounded)
                {
                    if (runner.Phase == ComboPhase.Active)
                        runner.OnAirHoldHit();
                    if (random.Next(120) == 0)
                        runner.OnLanded(); // touches down about once a second (the last air hit waits for it)
                }

                previous = runner.Current;
                previousTime = runner.AttackTime;
                runner.Tick(Dt, grounded);
                if (!runner.IsAttacking)
                {
                    previous = null;
                    runner.TryStartStored(grounded);
                }
            }

            mashing = false;
            Assert.Greater(attacks, 3, "mashing should produce attacks");

            // Stop pressing: everything settles, even after one more stored press.
            Wait(runner, 4f, grounded);
            runner.OnLanded();
            Wait(runner, 3f, true);
            Assert.IsFalse(runner.IsAttacking, "not stuck in an attack");
            Assert.IsFalse(runner.IsHolding, "not stuck in the air");
            Assert.AreEqual("", runner.ComboName, "the combo reset");
        }

        // ------------------------------------------------------------------ the clips and their timing

        [TestCase("Forge", "Attack_1 Attack_2 Attack_3 Launcher Air_1 Air_2 Air_3")]
        [TestCase("Spark", "Attack_1 Attack_2 Attack_3 Attack_4 Launcher Air_1 Air_2 Air_3 Air_4")]
        public void AttacksPlayThePlainClipNames(string character, string clips)
        {
            ComboDefinition combo = ComboSetup.BuildInMemory(character, out _);
            Assert.AreEqual(clips, string.Join(" ", combo.AllSteps.Select(s => s.Attack.animationClip)),
                "the animators pick the running, turning and late versions themselves");
        }

        [TestCase("Forge", "0.57 0.58 1.20 0.56 0.57")]
        [TestCase("Spark", "0.49 0.47 0.52 1.12 0.44 0.51 0.51")]
        public void NextPressOpensWhenTheTimingTableSays(string character, string times)
        {
            ComboDefinition combo = ComboSetup.BuildInMemory(character, out CombatTuning tuning);
            IEnumerable<string> openings = combo.AllSteps
                .Where(s => s.Kind == ComboStepKind.Ground || (s.Kind == ComboStepKind.Air && !s.IsLast))
                .Select(s => s.Attack.NextOpensAt(tuning).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            Assert.AreEqual(times, string.Join(" ", openings));
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void LastAirHitKnocksMostlySideways(string character)
        {
            ComboDefinition combo = ComboSetup.BuildInMemory(character, out _);
            AttackDefinition last = combo.airHits[^1];
            Assert.Greater(last.knockback, last.knockbackUp * 4f);
        }

        /// <summary>
        /// Online the host keeps a launched enemy up for the attacker's window plus hostHoldExtra. Pressing at the last moment of
        /// that window, the next hit still has its whole wind-up to go, so the extra must cover it.
        /// </summary>
        [TestCase("Forge")]
        [TestCase("Spark")]
        public void HostHoldCoversTheNextAirHitsWindUp(string character)
        {
            ComboDefinition combo = ComboSetup.BuildInMemory(character, out CombatTuning tuning);
            foreach (AttackDefinition hit in combo.airHits)
                if (hit.IsAirHold)
                    Assert.Greater(tuning.hostHoldExtra, hit.startup, hit.name);
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void LaunchedEnemyStaysUpForTheWholeAirCombo(string character)
        {
            ComboDefinition combo = ComboSetup.BuildInMemory(character, out CombatTuning tuning);
            // Unhurried: each air hit starts only when the one before is completely over.
            float time = tuning.launchRiseTime;
            foreach (AttackDefinition hit in combo.airHits)
                time += hit == combo.airHits[^1] ? hit.startup : hit.TotalTime;
            Assert.Less(time, tuning.enemyMaxAirTime);
            Assert.GreaterOrEqual(tuning.maxAirFloats, combo.airHits.Count - 1, "enough holds for every hit but the last");
        }

        // ------------------------------------------------------------------ the real assets

        [TestCase(ComboSetup.ForgeComboPath)]
        [TestCase(ComboSetup.SparkComboPath)]
        public void ProjectComboAssetsAreValid(string path)
        {
            var combo = AssetDatabase.LoadAssetAtPath<ComboDefinition>(path);
            if (combo == null)
                Assert.Ignore($"{path} not created yet (Tools > Metroidvania > Combat > Create Combo Assets).");
            combo.RefreshSteps();
            List<string> problems = combo.Validate();
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }
    }
}
