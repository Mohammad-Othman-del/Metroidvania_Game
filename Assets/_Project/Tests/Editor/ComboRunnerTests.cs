using System;
using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.EditorTools;
using NUnit.Framework;
using UnityEditor;

namespace Metroidvania.Tests
{
    /// <summary>
    /// Window > General > Test Runner > EditMode > Run All.
    /// Runs the combo rules on their own (no scene, no Play mode) with the default trees and values from
    /// Tools > Metroidvania > Combat > Create Combo Assets, for both characters. Each press is made as early as
    /// the rules accept it, the way a fast player would.
    /// </summary>
    public class ComboRunnerTests
    {
        const float Dt = 1f / 120f;
        static readonly string[] Characters = { "Forge", "Spark" };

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

        static ComboButton ButtonOf(string token) => token == "L" ? ComboButton.Light : ComboButton.Heavy;

        /// <summary>
        /// Presses "L", "H" or "W+H" tokens in order, each as soon as it is accepted, and returns the ids of
        /// the steps they started. <paramref name="onStart"/> runs right after each step starts (e.g. to report a hit).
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
                    int guard = 0;
                    while (!runner.Press(ButtonOf(token), token == "W+H"))
                    {
                        Step(runner, grounded);
                        Assert.Less(++guard, 2000, $"'{token}' was never accepted");
                    }
                    int before = count;
                    while (count == before)
                    {
                        Step(runner, grounded);
                        Assert.Less(++guard, 4000, $"'{token}' never started an attack (so far: {string.Join(" ", started)})");
                    }
                    started.Add(runner.Current.id);
                    onStart?.Invoke(runner.Current);
                }
            }
            finally
            {
                runner.StepStarted -= Count;
            }
            return started;
        }

        static void AssertSteps(IEnumerable<string> expected, List<string> actual) =>
            Assert.AreEqual(string.Join(" | ", expected), string.Join(" | ", actual));

        // ------------------------------------------------------------------ the 9 ground combos

        static IEnumerable<TestCaseData> GroundCombos()
        {
            var combos = new (string presses, string[] steps)[]
            {
                ("L L L L", new[] { "L", "LL", "LLL", "LLLL" }),
                ("L L L H", new[] { "L", "LL", "LLL", "LLLH" }),
                ("L L H L", new[] { "L", "LL", "LLH", "LLHL" }),
                ("L H L", new[] { "L", "LH", "LHL" }),
                ("L H L L", new[] { "L", "LH", "LHL", "LHLL" }),
                ("L H H", new[] { "L", "LH", "LHH" }),
                ("H H H", new[] { "H", "HH", "HHH" }),
                ("H H L L L", new[] { "H", "HH", "HHL", "HHLL", "HHLLL" }),
                ("H H L L H", new[] { "H", "HH", "HHL", "HHLL", "HHLLH" }),
            };
            foreach (string character in Characters)
                foreach (var c in combos)
                    yield return new TestCaseData(character, c.presses, c.steps).SetName($"Ground {character}: {c.presses}");
        }

        [TestCaseSource(nameof(GroundCombos))]
        public void GroundCombo(string character, string presses, string[] steps)
        {
            ComboRunner runner = NewRunner(character);
            AssertSteps(steps, Play(runner, presses, grounded: true));
            string last = steps[^1];
            ComboStep lastStep = runner.Definition.Find(last);
            Assert.IsTrue(lastStep.endsCombo || lastStep.completesCombo, $"{presses} should be a complete combo");
            Assert.AreEqual(last, runner.LastCompleted, "the combo should count as completed");
        }

        // ------------------------------------------------------------------ the 5 air combos

        static IEnumerable<TestCaseData> AirCombos()
        {
            var combos = new (string presses, string[] steps)[]
            {
                ("L L L L", new[] { "Air L", "Air LL", "Air LLL", "Air LLLL" }),
                ("L L L H", new[] { "Air L", "Air LL", "Air LLL", "Air LLLH" }),
                ("L L H", new[] { "Air L", "Air LL", "Air LLH" }),
                ("L H", new[] { "Air L", "Air LH" }),
                ("H", new[] { "Air H" }),
            };
            foreach (string character in Characters)
                foreach (var c in combos)
                    yield return new TestCaseData(character, c.presses, c.steps).SetName($"Air {character}: {c.presses}");
        }

        [TestCaseSource(nameof(AirCombos))]
        public void AirCombo(string character, string presses, string[] steps)
        {
            ComboRunner runner = NewRunner(character);
            AssertSteps(steps, Play(runner, presses, grounded: false));
            Assert.AreEqual(steps[^1], runner.LastCompleted);
        }

        // ------------------------------------------------------------------ presses that aren't part of a combo

        [TestCase("Forge", "H L", new[] { "H", "L" })]
        [TestCase("Forge", "L L H H", new[] { "L", "LL", "LLH", "H" })]
        [TestCase("Forge", "H H L H", new[] { "H", "HH", "HHL", "H" })]
        [TestCase("Spark", "H L", new[] { "H", "L" })]
        [TestCase("Spark", "L L H H", new[] { "L", "LL", "LLH", "H" })]
        [TestCase("Spark", "H H L H", new[] { "H", "HH", "HHL", "H" })]
        public void NoneStartsANewComboAfterFullRecovery(string character, string presses, string[] steps)
        {
            ComboRunner runner = NewRunner(character);
            AssertSteps(steps, Play(runner, presses, grounded: true));
            Assert.AreEqual(steps[^1], runner.ComboString, "the last press starts a new combo");
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void NoneWaitsForTheWholeRecovery(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "H", grounded: true);
            AttackDefinition heavy = runner.Current.attack;
            WaitForActive(runner, true);
            Assert.IsTrue(runner.Press(ComboButton.Light, false), "a press after startup is stored");

            float time = runner.AttackTime;
            while (runner.Current.id == "H")
            {
                time = runner.AttackTime;
                Step(runner, true);
            }
            Assert.AreEqual("L", runner.Current.id);
            Assert.GreaterOrEqual(time + Dt, heavy.TotalTime - 1e-4f, "H L: the L waits for H's full recovery");
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void NextAttackStartsAt40PercentOfRecovery(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "L", grounded: true);
            AttackDefinition light = runner.Current.attack;
            WaitForActive(runner, true);
            runner.Press(ComboButton.Light, false);
            float time = runner.AttackTime;
            while (runner.Current.id == "L")
            {
                time = runner.AttackTime;
                Step(runner, true);
            }
            float opensAt = light.NextOpensAt(runner.Tuning);
            Assert.AreEqual("LL", runner.Current.id);
            Assert.That(time + Dt, Is.EqualTo(opensAt).Within(Dt + 1e-4f));
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void FinisherPlaysItsFullRecoveryThenANewCombo(string character)
        {
            ComboRunner runner = NewRunner(character);
            AssertSteps(new[] { "L", "LL", "LLL", "LLLL", "L" }, Play(runner, "L L L L L", grounded: true));
            Assert.AreEqual("L", runner.ComboString);
        }

        // ------------------------------------------------------------------ launcher

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void LauncherMidComboThenAirCombo(string character)
        {
            ComboRunner runner = NewRunner(character);
            AssertSteps(new[] { "L", "LL", "W+H" }, Play(runner, "L L W+H", grounded: true));

            WaitForActive(runner, true);
            runner.OnLauncherHit();
            Assert.IsTrue(runner.IsLauncherRising);

            // Rising: now airborne. The air tree continues from the top of the rise.
            AssertSteps(new[] { "Air L", "Air LL", "Air LLL", "Air LLLL" }, Play(runner, "L L L L", grounded: false));
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void LauncherHitHangsAtTheTopWithoutUsingAFloat(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "W+H", grounded: true);
            WaitForActive(runner, true);
            runner.OnLauncherHit();
            Assert.IsTrue(runner.IsHolding, "attacker hangs at the top so the first air hit connects");
            Assert.AreEqual(runner.Tuning.maxAirFloats, runner.FloatsLeft, "the launcher doesn't use a float");

            Wait(runner, runner.Tuning.launchRiseTime + runner.Tuning.comboResetDelay + 0.05f, false);
            Assert.IsFalse(runner.IsHolding, "nothing pressed: when the window ends, both fall");
            Assert.AreEqual("", runner.ComboString);
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void LauncherFromIdleAndAfterAMiss(string character)
        {
            ComboRunner runner = NewRunner(character);
            AssertSteps(new[] { "W+H", "L", "LL" }, Play(runner, "W+H L L", grounded: true));
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void LauncherNotDuringAFinisher(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "L L L L", grounded: true);
            AttackDefinition finisher = runner.Current.attack;
            WaitForActive(runner, true);
            runner.Press(ComboButton.Heavy, true);
            float time = runner.AttackTime;
            while (runner.Current.id == "LLLL")
            {
                time = runner.AttackTime;
                Step(runner, true);
            }
            Assert.AreEqual("W+H", runner.Current.id);
            Assert.GreaterOrEqual(time + Dt, finisher.TotalTime - 1e-4f, "the launcher waits for the finisher's full recovery");
        }

        [Test]
        public void UpPlusHeavyInTheAirIsTheSlam()
        {
            ComboRunner runner = NewRunner("Forge");
            AssertSteps(new[] { "Air H" }, Play(runner, "W+H", grounded: false));
        }

        // ------------------------------------------------------------------ timing out

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void ComboTimesOut(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "L", grounded: true);
            Wait(runner, runner.Current.attack.TotalTime + runner.Tuning.comboResetDelay + 0.05f, true);
            Assert.AreEqual("", runner.ComboString, "the combo resets comboResetDelay after recovery");
            AssertSteps(new[] { "L" }, Play(runner, "L", grounded: true));
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void ComboContinuesInsideTheWindow(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "L", grounded: true);
            Wait(runner, runner.Current.attack.TotalTime + runner.Tuning.comboResetDelay - 0.1f, true);
            Assert.IsFalse(runner.IsAttacking);
            AssertSteps(new[] { "LL" }, Play(runner, "L", grounded: true));
        }

        // ------------------------------------------------------------------ air rules

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void FloatLimitUntilLanding(string character)
        {
            ComboRunner runner = NewRunner(character);
            int max = runner.Tuning.maxAirFloats;
            var holds = new List<bool>();
            void HitAndRecord(ComboStep _)
            {
                WaitForActive(runner, false);
                holds.Add(runner.OnAirHoldHit());
            }

            // Three air lights hit, then the window runs out; a new air combo uses up the rest.
            Play(runner, "L L L", grounded: false, HitAndRecord);
            Wait(runner, 1.5f, false);
            Assert.IsFalse(runner.IsHolding, "when the window runs out, both fall");
            Play(runner, "L L L", grounded: false, HitAndRecord);

            Assert.AreEqual(max, holds.FindAll(h => h).Count, $"at most {max} holds before landing");
            Assert.IsFalse(holds[^1], "no holds left");
            Assert.AreEqual(0, runner.FloatsLeft);

            runner.OnLanded();
            Assert.AreEqual(max, runner.FloatsLeft, "landing refills the holds");
        }

        [Test]
        public void MissedAirLightKeepsFalling()
        {
            ComboRunner runner = NewRunner("Forge");
            Play(runner, "L", grounded: false, _ =>
            {
                WaitForActive(runner, false);
                Assert.IsTrue(runner.OnAirHoldHit());
            });
            Assert.IsTrue(runner.IsHolding);
            Play(runner, "L", grounded: false); // this one misses
            while (runner.Phase != ComboPhase.Recovery)
                Step(runner, false);
            Assert.IsFalse(runner.IsHolding, "a miss ends the hold");
        }

        [TestCase("Forge", "L")]
        [TestCase("Forge", "H")]
        [TestCase("Spark", "L")]
        [TestCase("Spark", "H")]
        public void TheHoldLastsThroughTheWindUpOfTheAirEnder(string character, string ender)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "L L L", grounded: false, _ =>
            {
                WaitForActive(runner, false);
                Assert.IsTrue(runner.OnAirHoldHit());
            });
            Play(runner, ender, grounded: false);
            Assert.AreEqual(ComboPhase.Startup, runner.Phase);
            Assert.IsTrue(runner.IsHolding, "still held up while winding up");
            WaitForActive(runner, false);
            Assert.IsFalse(runner.IsHolding, "both fall once it strikes");
        }

        [TestCase("Forge")]
        [TestCase("Spark")]
        public void AirFinisherBlocksAttacksUntilLanding(string character)
        {
            ComboRunner runner = NewRunner(character);
            Play(runner, "L L L L", grounded: false);
            Assert.IsTrue(runner.AirAttacksLocked);
            Wait(runner, 2f, false); // the whole finisher (Forge's takes 1.65 s)
            runner.Press(ComboButton.Light, false);
            Wait(runner, 0.5f, false);
            Assert.IsFalse(runner.IsAttacking, "no attacks after the air finisher until landing");

            runner.OnLanded();
            AssertSteps(new[] { "L" }, Play(runner, "L", grounded: true));
        }

        [Test]
        public void LandingDuringAnAirLightResetsTheCombo()
        {
            ComboRunner runner = NewRunner("Spark");
            Play(runner, "L L", grounded: false);
            runner.OnLanded();
            Assert.IsFalse(runner.IsAttacking);
            Assert.AreEqual("", runner.ComboString);
        }

        [Test]
        public void SlamLastsUntilLandingThenRecovers()
        {
            ComboRunner runner = NewRunner("Forge");
            Play(runner, "H", grounded: false);
            AttackDefinition slam = runner.Current.attack;
            Wait(runner, 0.6f, false);
            Assert.AreEqual(ComboPhase.Active, runner.Phase, "still diving");
            Assert.IsFalse(runner.CanCancelRecovery);

            int landings = 0;
            runner.SlamLanded += _ => landings++;
            runner.OnLanded();
            runner.OnLanded(); // touching down twice still lands once
            Assert.AreEqual(1, landings, "the landing impact plays once");
            Assert.AreEqual(ComboPhase.Recovery, runner.Phase);
            Wait(runner, slam.recovery + 0.05f, true);
            Assert.IsFalse(runner.IsAttacking);
        }

        // ------------------------------------------------------------------ cancels, resets, presses

        [Test]
        public void PressesDuringStartupDontCount()
        {
            ComboRunner runner = NewRunner("Forge");
            Play(runner, "L", grounded: true);
            Assert.AreEqual(ComboPhase.Startup, runner.Phase);
            Assert.IsFalse(runner.Press(ComboButton.Heavy, false));
        }

        [Test]
        public void LatestPressWins()
        {
            ComboRunner runner = NewRunner("Forge");
            Play(runner, "L", grounded: true);
            WaitForActive(runner, true);
            runner.Press(ComboButton.Light, false);
            runner.Press(ComboButton.Heavy, false);
            while (runner.Current.id == "L")
                Step(runner, true);
            Assert.AreEqual("LH", runner.Current.id);
        }

        [Test]
        public void FinisherRecoveryCancelsOnlyInTheSecondHalf()
        {
            ComboRunner runner = NewRunner("Forge");
            Play(runner, "L L L L", grounded: true);
            AttackDefinition finisher = runner.Current.attack;
            float recoveryStart = finisher.startup + finisher.active;
            while (runner.AttackTime < recoveryStart + finisher.recovery * 0.25f)
                Step(runner, true);
            Assert.IsFalse(runner.CanCancelRecovery, "first half of a finisher's recovery");
            while (runner.AttackTime < recoveryStart + finisher.recovery * 0.6f)
                Step(runner, true);
            Assert.IsTrue(runner.CanCancelRecovery, "second half");

            runner = NewRunner("Forge");
            Play(runner, "L", grounded: true);
            while (runner.Phase != ComboPhase.Recovery)
                Step(runner, true);
            Assert.IsTrue(runner.CanCancelRecovery, "normal attacks: any time in recovery");
        }

        [Test]
        public void ResetClearsComboAndStoredPress()
        {
            ComboRunner runner = NewRunner("Forge");
            Play(runner, "L L", grounded: true);
            WaitForActive(runner, true);
            runner.Press(ComboButton.Light, false);
            runner.Reset();
            Assert.IsFalse(runner.IsAttacking);
            Assert.IsNull(runner.StoredPress);
            Assert.AreEqual("", runner.ComboString);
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
                if (previous != null && previous.attack.kind != AttackKind.AirSlam) // a slam ends whenever it lands
                {
                    // The attack that was playing ran at least to its opening before this one.
                    AttackDefinition a = previous.attack;
                    float opening = a.NextOpensAt(runner.Tuning);
                    Assert.GreaterOrEqual(previousTime + Dt, opening - 1e-4f,
                        $"{previous.id} was cut short by {step.id} at {previousTime:0.000}s");
                }
            };

            float nextPress = 0f;
            for (float t = 0f; t < 12f; t += Dt)
            {
                if (t >= nextPress)
                {
                    int r = random.Next(6);
                    runner.Press(r < 3 ? ComboButton.Light : ComboButton.Heavy, r == 5);
                    nextPress = t + 0.01f + (float)random.NextDouble() * 0.06f;
                }
                if (!grounded)
                {
                    if (runner.Phase == ComboPhase.Active)
                        runner.OnAirHoldHit();
                    if (random.Next(120) == 0)
                        runner.OnLanded(); // touches down about once a second (the air finisher waits for it)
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

            // Stop pressing: everything settles. A press stored at the end can still start one more attack once the
            // current one reaches its opening (Spark's longest: a 1.75 s finisher, then a slam of up to 2.8 s if it
            // never lands), so wait out the longest chain plus the combo window.
            Wait(runner, 6f, grounded);
            runner.OnLanded();
            Wait(runner, 3f, true);
            Assert.IsFalse(runner.IsAttacking, "not stuck in an attack");
            Assert.IsFalse(runner.IsHolding, "not stuck in the air");
            Assert.AreEqual("", runner.ComboString, "the combo reset");
        }

        // ------------------------------------------------------------------ the real assets

        [TestCase(ComboSetup.ForgeComboPath)]
        [TestCase(ComboSetup.SparkComboPath)]
        public void ProjectComboAssetsAreValid(string path)
        {
            var combo = AssetDatabase.LoadAssetAtPath<ComboDefinition>(path);
            if (combo == null)
                Assert.Ignore($"{path} not created yet (Tools > Metroidvania > Combat > Create Combo Assets).");
            List<string> problems = combo.Validate();
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }
    }
}
