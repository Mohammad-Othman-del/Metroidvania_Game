using Metroidvania.Combat;
using Metroidvania.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace Metroidvania.Tests
{
    /// <summary>
    /// The host's check on a client's combo (online): which announced steps it accepts, and which claimed hits.
    /// Uses the default Forge combo from Create Combo Assets. Times are in seconds on the host's clock.
    /// </summary>
    public class ComboValidatorTests
    {
        ComboDefinition combo;
        CombatTuning tuning;
        ComboValidator validator;
        byte serial;

        [SetUp]
        public void SetUp()
        {
            combo = ComboSetup.BuildInMemory("Forge", out tuning);
            validator = new ComboValidator(combo, tuning);
            serial = 0;
        }

        ComboStep Ground(int number) => combo.At(number - 1);
        ComboStep Launcher => combo.Launcher;
        ComboStep Air(int number) => combo.At(combo.FirstAir.Index + number - 1);
        ComboStep LastGround => Ground(combo.groundHits.Count);

        /// <summary>When the next step may start after this one.</summary>
        float Opening(ComboStep step) => step.Attack.NextOpensAt(tuning);

        bool Step(ComboStep step, double time) => validator.OnStepStarted(step.Index, ++serial, time);

        [Test]
        public void AcceptsARealComboAtRealSpeed()
        {
            double t = 0;
            Assert.IsTrue(Step(Ground(1), t));
            Assert.IsTrue(Step(Ground(2), t += Opening(Ground(1))));
            Assert.IsTrue(Step(Ground(3), t += Opening(Ground(2))));
        }

        [Test]
        public void AcceptsANewComboHalfwayThroughTheLastHitsRecovery()
        {
            double t = 0;
            Assert.IsTrue(Step(Ground(1), t));
            Assert.IsTrue(Step(Ground(2), t += Opening(Ground(1))));
            Assert.IsTrue(Step(LastGround, t += Opening(Ground(2))));
            Assert.IsTrue(Step(Ground(1), t += Opening(LastGround)), "a new combo from halfway through the finisher's recovery");
        }

        [Test]
        public void AcceptsLagJitterWithinTheSlack()
        {
            Assert.IsTrue(Step(Ground(1), 0));
            Assert.IsTrue(Step(Ground(2), Opening(Ground(1)) - tuning.hostTimingSlack * 0.8f), "a step arriving early by less than the slack");
        }

        [Test]
        public void RejectsStepsFasterThanPossible()
        {
            Assert.IsTrue(Step(Ground(1), 0));
            Assert.IsFalse(Step(Ground(2), 0.05), "the next hit can't start 0.05 s after the first");
        }

        [Test]
        public void RejectsAMidComboStepOutOfNowhere()
        {
            Assert.IsFalse(Step(LastGround, 0), "the finisher can't open a combo");
            serial = 0;
            validator = new ComboValidator(combo, tuning);
            Assert.IsTrue(Step(Air(1), 0));
            Assert.IsFalse(Step(Ground(2), 2), "Ground 2 doesn't follow an air hit");
        }

        [Test]
        public void AcceptsTheLauncherMidComboAndTheAirHitsAfterIt()
        {
            double t = 0;
            Assert.IsTrue(Step(Ground(1), t));
            Assert.IsTrue(Step(Launcher, t += Opening(Ground(1))), "the launcher in place of Ground 2");
            Assert.IsTrue(Step(Air(1), t += Launcher.Attack.startup), "a launcher hit: the air hits follow its rise");
            Assert.IsTrue(Step(Air(2), t += Opening(Air(1))));
        }

        [Test]
        public void AcceptsANewComboAfterADashCutTheLastHitShort()
        {
            // A dash may cut these attacks short at any moment, so the host can't tell "launcher during the finisher"
            // (which the player's own combo rules never start) from "dash, then launcher": it accepts a new combo.
            double t = 0;
            Assert.IsTrue(Step(Ground(1), t));
            Assert.IsTrue(Step(Ground(2), t += Opening(Ground(1))));
            Assert.IsTrue(Step(LastGround, t += Opening(Ground(2))));
            Assert.IsTrue(LastGround.Attack.dodgeCancelsAnytime);
            Assert.IsTrue(Step(Launcher, t + 0.25));
        }

        [Test]
        public void AcceptsHitsInsideTheStepsTimingAndReach()
        {
            Assert.IsTrue(Step(Ground(1), 0));
            AttackDefinition first = Ground(1).Attack;
            double hitTime = first.startup + 0.02f;
            Assert.IsTrue(validator.CheckHit(Ground(1).Index, serial, hitTime, new Vector2(1.3f, 0.2f), out AttackDefinition attack));
            Assert.AreSame(first, attack, "damage comes from the host's own attack");
        }

        [Test]
        public void AcceptsAHitDelayedByTheAttackersHitStop()
        {
            // A swing that already hit one enemy pauses its attacker briefly (about 0.09 s at most) before the next target.
            Assert.IsTrue(Step(Ground(1), 0));
            AttackDefinition first = Ground(1).Attack;
            double late = first.startup + first.active + 0.09;
            Assert.IsTrue(validator.CheckHit(Ground(1).Index, serial, late, new Vector2(1.3f, 0f), out _));
        }

        [Test]
        public void RejectsHitsThatDontFit()
        {
            Assert.IsTrue(Step(Ground(1), 0));
            AttackDefinition first = Ground(1).Attack;
            double hit = first.startup + 0.02f;
            int index = Ground(1).Index;
            Assert.IsFalse(validator.CheckHit(index, (byte)(serial + 1), hit, Vector2.right, out _), "never announced");
            Assert.IsFalse(validator.CheckHit(Ground(2).Index, serial, hit, Vector2.right, out _), "claims another step");
            Assert.IsFalse(validator.CheckHit(index, serial, hit, new Vector2(8f, 0f), out _), "out of reach");
            Assert.IsFalse(validator.CheckHit(index, serial, first.TotalTime + 1.0, Vector2.right, out _), "long after the swing");
        }

        [Test]
        public void RejectsHitsBeforeALongWindUpCouldEnd()
        {
            // Only wind-ups longer than the lag slack (0.25 s) can be judged "too early": messages can arrive bunched.
            Assert.IsTrue(Step(Ground(1), 0));
            Assert.IsTrue(Step(Ground(2), Opening(Ground(1))));
            double finisherStart = Opening(Ground(1)) + Opening(Ground(2));
            Assert.IsTrue(Step(LastGround, finisherStart));
            Assert.IsFalse(validator.CheckHit(LastGround.Index, serial, finisherStart, Vector2.right, out _),
                "the finisher can't hit the moment it starts");
        }

        [Test]
        public void RejectsHitsFromARejectedStep()
        {
            Assert.IsFalse(Step(LastGround, 0));
            Assert.IsFalse(validator.CheckHit(LastGround.Index, serial, 0.4, Vector2.right, out _));
        }

        [Test]
        public void KnowsTheCurrentKindForEnemyRequests()
        {
            Assert.IsTrue(Step(Launcher, 0));
            Assert.IsTrue(validator.CurrentStepIs(AttackKind.Launcher, 0.3));
            Assert.IsFalse(validator.CurrentStepIs(AttackKind.AirHold, 0.3));
            Assert.IsFalse(validator.CurrentStepIs(AttackKind.Launcher, 10.0), "long over");
        }
    }
}
