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

        int Index(string id) => combo.IndexOf(combo.Find(id));

        AttackDefinition Attack(string id) => combo.Find(id).attack;

        /// <summary>When a press that continues the combo may start the next step.</summary>
        float Opening(string id)
        {
            AttackDefinition a = Attack(id);
            return a.startup + a.active + a.recovery * tuning.nextAttackOpensAt;
        }

        bool Step(string id, double time) => validator.OnStepStarted(Index(id), ++serial, time);

        [Test]
        public void AcceptsARealComboAtRealSpeed()
        {
            double t = 0;
            Assert.IsTrue(Step("L", t));
            Assert.IsTrue(Step("LL", t += Opening("L")));
            Assert.IsTrue(Step("LLL", t += Opening("LL")));
            Assert.IsTrue(Step("LLLL", t += Opening("LLL")));
        }

        [Test]
        public void AcceptsLagJitterWithinTheSlack()
        {
            Assert.IsTrue(Step("L", 0));
            Assert.IsTrue(Step("LL", Opening("L") - tuning.hostTimingSlack * 0.8f), "a step arriving early by less than the slack");
        }

        [Test]
        public void RejectsStepsFasterThanPossible()
        {
            Assert.IsTrue(Step("L", 0));
            Assert.IsFalse(Step("LL", 0.05), "the next step can't start 0.05 s after the first");
        }

        [Test]
        public void RejectsAMidComboStepOutOfNowhere()
        {
            Assert.IsFalse(Step("LLLH", 0), "a heavy finisher can't open a combo");
            Assert.IsTrue(Step("H", 2));
            Assert.IsFalse(Step("LLHL", 2 + Opening("H")), "LLHL doesn't follow H");
        }

        [Test]
        public void AcceptsTheLauncherMidComboAndTheAirTreeAfterIt()
        {
            double t = 0;
            Assert.IsTrue(Step("L", t));
            Assert.IsTrue(Step("W+H", t += Opening("L")));
            // A launcher hit: the first air step comes at the top of the rise, before the launcher's own recovery.
            Assert.IsTrue(Step("Air L", t += Attack("W+H").startup + tuning.launchRiseTime));
            Assert.IsTrue(Step("Air LL", t += Opening("Air L")));
        }

        [Test]
        public void AcceptsHitsInsideTheStepsTimingAndReach()
        {
            Assert.IsTrue(Step("H", 0));
            AttackDefinition heavy = Attack("H");
            double hitTime = heavy.startup + 0.02f;
            Assert.IsTrue(validator.CheckHit(Index("H"), serial, hitTime, new Vector2(1.3f, 0.2f), out AttackDefinition attack));
            Assert.AreSame(heavy, attack, "damage comes from the host's own attack");
        }

        [Test]
        public void RejectsHitsThatDontFit()
        {
            Assert.IsTrue(Step("L", 0));
            AttackDefinition light = Attack("L");
            double hit = light.startup + 0.02f;
            Assert.IsFalse(validator.CheckHit(Index("L"), (byte)(serial + 1), hit, Vector2.right, out _), "never announced");
            Assert.IsFalse(validator.CheckHit(Index("LL"), serial, hit, Vector2.right, out _), "claims another step");
            Assert.IsFalse(validator.CheckHit(Index("L"), serial, hit, new Vector2(8f, 0f), out _), "out of reach");
            Assert.IsFalse(validator.CheckHit(Index("L"), serial, light.TotalTime + 1.0, Vector2.right, out _), "long after the swing");
        }

        [Test]
        public void RejectsHitsBeforeALongWindUpCouldEnd()
        {
            // Only wind-ups longer than the lag slack (0.25 s) can be judged "too early": messages can arrive bunched.
            Assert.IsTrue(Step("H", 0));
            Assert.IsFalse(validator.CheckHit(Index("H"), serial, 0.0, Vector2.right, out _), "a heavy can't hit the moment it starts");
        }

        [Test]
        public void RejectsHitsFromARejectedStep()
        {
            Assert.IsFalse(Step("LLLL", 0));
            Assert.IsFalse(validator.CheckHit(Index("LLLL"), serial, 0.3, Vector2.right, out _));
        }

        [Test]
        public void KnowsTheCurrentKindForEnemyRequests()
        {
            Assert.IsTrue(Step("W+H", 0));
            Assert.IsTrue(validator.CurrentStepIs(AttackKind.Launcher, 0.3));
            Assert.IsFalse(validator.CurrentStepIs(AttackKind.AirHold, 0.3));
            Assert.IsFalse(validator.CurrentStepIs(AttackKind.Launcher, 10.0), "long over");
        }
    }
}
