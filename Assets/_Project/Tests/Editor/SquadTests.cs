using System.Collections.Generic;
using Metroidvania.Enemies.Squads;
using NUnit.Framework;
using UnityEngine;

namespace Metroidvania.Tests
{
    /// <summary>
    /// Window > General > Test Runner > EditMode > Run All.
    /// The squad rules on their own (no scene, no Play mode): forming and breaking, attack turns and the gap between hits.
    /// </summary>
    public class SquadTests
    {
        const int Forge = 1, Spark = 2;
        // Dash time + dash cooldown, from SO_Movement_Forge / SO_Movement_Spark.
        const float ForgeDash = 0.22f, ForgeCooldown = 0.5f, SparkDash = 0.2f, SparkCooldown = 0.3f;

        SquadTuning tuning;

        [SetUp]
        public void SetUp() => tuning = ScriptableObject.CreateInstance<SquadTuning>();

        // ------------------------------------------------------------------ helpers

        static SquadCandidate Enemy(int id, float x, bool alerted = true, int zone = 0, bool alive = true, bool canJoin = true) =>
            new() { Id = id, Position = new Vector2(x, 0f), Zone = zone, Alerted = alerted, Alive = alive, CanJoin = canJoin };

        SquadForming Form(float now, params SquadCandidate[] enemies)
        {
            var forming = new SquadForming(tuning);
            forming.Update(enemies, now);
            return forming;
        }

        TurnTarget Player(int id, float dash, float cooldown, bool reviving = false, bool held = false, bool down = false) =>
            new() { Id = id, Gap = AttackTurns.GapFor(dash, cooldown, tuning.gapMargin), Reviving = reviving, Held = held, Down = down };

        TurnTarget ForgePlayer(bool reviving = false, bool held = false) => Player(Forge, ForgeDash, ForgeCooldown, reviving, held);
        TurnTarget SparkPlayer() => Player(Spark, SparkDash, SparkCooldown);

        /// <summary>Asks for a turn with a warning of 0.5 s and an attack that hurts for 0.3 s.</summary>
        static bool Ask(AttackTurns turns, int enemy, AttackKind kind, in TurnTarget player, float now, out AttackTurns.Refusal refusal) =>
            turns.Request(enemy, kind, player, now, now + 0.5f, now + 0.8f, out refusal);

        static bool Ask(AttackTurns turns, int enemy, AttackKind kind, in TurnTarget player, float now) =>
            Ask(turns, enemy, kind, player, now, out _);

        // ------------------------------------------------------------------ forming

        [Test]
        public void ThreeAlertedEnemiesCloseTogether_FormOneSquad()
        {
            SquadForming forming = Form(0f, Enemy(1, 0f), Enemy(2, 5f), Enemy(3, 10f));
            Assert.AreEqual(1, forming.Squads.Count);
            Assert.That(forming.SquadOf(0), Is.GreaterThan(0));
            Assert.AreEqual(forming.SquadOf(0), forming.SquadOf(1));
            Assert.AreEqual(forming.SquadOf(0), forming.SquadOf(2));
            Assert.AreEqual(SquadEvent.Type.Formed, forming.Events[0].Kind);
        }

        [Test]
        public void BelowThree_NobodyIsInASquad()
        {
            SquadForming forming = Form(0f, Enemy(1, 0f), Enemy(2, 3f), Enemy(3, 6f, alerted: false));
            Assert.AreEqual(0, forming.Squads.Count, "Two alerted enemies and one that hasn't noticed anybody: no squad.");
            for (int i = 0; i < 3; i++)
                Assert.AreEqual(-1, forming.SquadOf(i), "Enemies outside a squad fight on their own, as before.");
        }

        [Test]
        public void TooFarApart_OrInAnotherZone_NoSquad()
        {
            Assert.AreEqual(0, Form(0f, Enemy(1, 0f), Enemy(2, 5f), Enemy(3, 5f + tuning.formRadius + 0.5f)).Squads.Count);
            Assert.AreEqual(0, Form(0f, Enemy(1, 0f), Enemy(2, 2f), Enemy(3, 4f, zone: 7)).Squads.Count);
        }

        [Test]
        public void EnemiesWithoutARole_NeverJoin()
        {
            Assert.AreEqual(0, Form(0f, Enemy(1, 0f), Enemy(2, 2f), Enemy(3, 4f, canJoin: false)).Squads.Count);
        }

        [Test]
        public void AnEnemyThatHasntNoticedYet_IsInTheGroupThatPassesOnAlerts()
        {
            SquadForming forming = Form(0f, Enemy(1, 0f), Enemy(2, 3f), Enemy(3, 6f, alerted: false));
            Assert.AreEqual(forming.GroupOf(0), forming.GroupOf(2), "The one that hasn't noticed is told by the others.");
            Assert.AreEqual(-1, Form(0f, Enemy(1, 0f, alive: false)).GroupOf(0));
        }

        [Test]
        public void KilledDownToTwo_SquadBreaks_AndTheSurvivorsHesitate()
        {
            var forming = new SquadForming(tuning);
            forming.Update(new[] { Enemy(1, 0f), Enemy(2, 3f), Enemy(3, 6f) }, 0f);
            int squad = forming.SquadOf(0);

            forming.Update(new[] { Enemy(1, 0f), Enemy(2, 3f), Enemy(3, 6f, alive: false) }, 1f);
            Assert.AreEqual(0, forming.Squads.Count);
            Assert.AreEqual(-1, forming.SquadOf(0));
            Assert.AreEqual(1, forming.Events.Count);
            Assert.AreEqual(SquadEvent.Type.Broken, forming.Events[0].Kind);
            Assert.AreEqual(squad, forming.Events[0].Squad);
            Assert.IsTrue(forming.Events[0].Killed);
            Assert.AreEqual(2, forming.Events[0].Size);

            Assert.IsTrue(forming.IsHesitating(1, 1f + tuning.breakHesitation - 0.01f));
            Assert.IsTrue(forming.IsHesitating(2, 1.1f));
            Assert.IsFalse(forming.IsHesitating(1, 1f + tuning.breakHesitation + 0.01f));
            Assert.IsFalse(forming.IsHesitating(3, 1.1f), "The dead one doesn't hesitate.");
        }

        [Test]
        public void ThreeEnemiesRemovedTogether_NoHesitationForAnyone()
        {
            var forming = new SquadForming(tuning);
            forming.Update(new[] { Enemy(1, 0f), Enemy(2, 3f), Enemy(3, 6f) }, 0f);
            forming.Update(new SquadCandidate[0], 1f); // the room was unloaded
            Assert.AreEqual(1, forming.Events.Count);
            Assert.AreEqual(0, forming.Events[0].Size);
        }

        [Test]
        public void OneWalksAway_SquadBreaks_WithoutHesitation()
        {
            var forming = new SquadForming(tuning);
            forming.Update(new[] { Enemy(1, 0f), Enemy(2, 3f), Enemy(3, 6f) }, 0f);
            forming.Update(new[] { Enemy(1, 0f), Enemy(2, 3f), Enemy(3, 40f) }, 1f);
            Assert.AreEqual(0, forming.Squads.Count);
            Assert.IsFalse(forming.Events[0].Killed);
            Assert.IsFalse(forming.IsHesitating(1, 1.1f));
        }

        [Test]
        public void FourKilledDownToThree_SameSquadCarriesOn()
        {
            var forming = new SquadForming(tuning);
            forming.Update(new[] { Enemy(1, 0f), Enemy(2, 3f), Enemy(3, 6f), Enemy(4, 9f) }, 0f);
            int squad = forming.SquadOf(0);
            forming.Update(new[] { Enemy(1, 0f), Enemy(2, 3f), Enemy(3, 6f), Enemy(4, 9f, alive: false) }, 1f);
            Assert.AreEqual(squad, forming.SquadOf(0));
            Assert.AreEqual(0, forming.Events.Count);
            Assert.IsFalse(forming.IsHesitating(1, 1.1f));
        }

        // ------------------------------------------------------------------ turns, one player

        [Test]
        public void OnePlayer_OnlyOneCloseAttackAtATime()
        {
            var turns = new AttackTurns(tuning);
            Assert.IsTrue(Ask(turns, 10, AttackKind.Close, ForgePlayer(), 0f));
            Assert.IsFalse(Ask(turns, 11, AttackKind.Close, ForgePlayer(), 0.1f, out AttackTurns.Refusal why));
            Assert.AreEqual(AttackTurns.Refusal.CloseTaken, why);
            Assert.IsTrue(Ask(turns, 10, AttackKind.Close, ForgePlayer(), 0.2f), "Asking again while holding the turn: still yes.");
            Assert.AreEqual(1, turns.Active.Count);
        }

        [Test]
        public void OnePlayer_OneCloseAndOneRanged_IfTheyArriveFarEnoughApart()
        {
            var turns = new AttackTurns(tuning);
            TurnTarget forge = ForgePlayer();
            Assert.IsTrue(turns.Request(10, AttackKind.Close, forge, 0f, 0.5f, 0.8f, out _));
            // A shot arriving right after the blow: refused.
            Assert.IsFalse(turns.Request(20, AttackKind.Ranged, forge, 0f, 0.9f, 1.0f, out AttackTurns.Refusal why));
            Assert.AreEqual(AttackTurns.Refusal.TooSoon, why);
            // Arriving after the dash is back: fine.
            Assert.IsTrue(turns.Request(20, AttackKind.Ranged, forge, 0f, 0.8f + forge.Gap, 2f, out _));
            Assert.IsFalse(turns.Request(21, AttackKind.Ranged, forge, 0f, 5f, 5.1f, out why));
            Assert.AreEqual(AttackTurns.Refusal.RangedTaken, why);
        }

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void GapBetweenHits_IsDashTimePlusDashCooldown(int who)
        {
            var turns = new AttackTurns(tuning);
            TurnTarget player = who == Forge ? ForgePlayer() : SparkPlayer();
            float expected = who == Forge ? ForgeDash + ForgeCooldown : SparkDash + SparkCooldown;
            Assert.AreEqual(expected + tuning.gapMargin, player.Gap, 1e-5f);

            Assert.IsTrue(turns.Request(10, AttackKind.Close, player, 0f, 0.5f, 0.8f, out _));
            // Second attack (ranged, so the close slot doesn't matter) starting just before / after the gap.
            Assert.IsFalse(turns.Request(20, AttackKind.Ranged, player, 0f, 0.8f + player.Gap - 0.02f, 3f, out _));
            Assert.IsTrue(turns.Request(20, AttackKind.Ranged, player, 0f, 0.8f + player.Gap + 0.02f, 3f, out _));
        }

        [Test]
        public void GapBetweenHits_ForgeNeedsMoreTimeThanSpark()
        {
            // Both get a blow that hurts until 0.8 s; the next one starts at 1.42: enough for Spark (0.5 + margin), not Forge (0.72).
            var turns = new AttackTurns(tuning);
            Assert.IsTrue(turns.Request(10, AttackKind.Close, ForgePlayer(), 0f, 0.5f, 0.8f, out _));
            Assert.IsTrue(turns.Request(11, AttackKind.Close, SparkPlayer(), 0f, 0.5f, 0.8f, out _));
            Assert.IsFalse(turns.Request(20, AttackKind.Ranged, ForgePlayer(), 0f, 1.42f, 1.5f, out _));
            Assert.IsTrue(turns.Request(21, AttackKind.Ranged, SparkPlayer(), 0f, 1.42f, 1.5f, out _));
        }

        [Test]
        public void GapBetweenHits_StillCountsAfterTheFirstAttackGaveItsTurnBack()
        {
            var turns = new AttackTurns(tuning);
            Assert.IsTrue(Ask(turns, 10, AttackKind.Close, ForgePlayer(), 0f));   // hurts 0.5 - 0.8
            Assert.IsTrue(turns.Release(10, 1.0f));                                // recovered
            Assert.IsFalse(turns.Request(11, AttackKind.Close, ForgePlayer(), 1.0f, 1.2f, 1.5f, out AttackTurns.Refusal why));
            Assert.AreEqual(AttackTurns.Refusal.TooSoon, why);
            Assert.IsTrue(turns.Request(11, AttackKind.Close, ForgePlayer(), 1.0f, 1.6f, 1.9f, out _));
        }

        [Test]
        public void CancelledDuringItsWarning_DoesntCountForTheGap()
        {
            var turns = new AttackTurns(tuning);
            Assert.IsTrue(Ask(turns, 10, AttackKind.Close, ForgePlayer(), 0f)); // would hurt from 0.5
            Assert.IsTrue(turns.Release(10, 0.3f));                             // stunned during the warning
            Assert.IsTrue(turns.Request(11, AttackKind.Close, ForgePlayer(), 0.3f, 0.8f, 1.1f, out _));
        }

        [Test]
        public void ReleasedTurn_CanBeGivenToTheNextEnemy()
        {
            var turns = new AttackTurns(tuning);
            Assert.IsTrue(Ask(turns, 10, AttackKind.Close, ForgePlayer(), 0f));
            Assert.IsFalse(turns.Release(99, 0.1f), "Only a turn it holds can be given back.");
            Assert.IsTrue(turns.Release(10, 0.2f));
            Assert.IsFalse(turns.Holds(10));
            Assert.IsTrue(Ask(turns, 11, AttackKind.Close, ForgePlayer(), 0.2f), "Cancelled before it hurt: the next may go at once.");
        }

        [Test]
        public void TurnNobodyGivesBack_IsTakenAwayAfterTheTimeout()
        {
            var turns = new AttackTurns(tuning);
            Assert.IsTrue(Ask(turns, 10, AttackKind.Close, ForgePlayer(), 0f));
            Assert.IsFalse(Ask(turns, 11, AttackKind.Close, ForgePlayer(), tuning.turnTimeout - 0.1f));
            Assert.IsTrue(Ask(turns, 11, AttackKind.Close, ForgePlayer(), tuning.turnTimeout + 0.01f));
            Assert.IsFalse(turns.Holds(10));
        }

        // ------------------------------------------------------------------ turns, two players

        [Test]
        public void TwoPlayers_EachGetsOneClose_AndNeverMoreThanThreeInAll()
        {
            var turns = new AttackTurns(tuning);
            Assert.IsTrue(Ask(turns, 10, AttackKind.Close, ForgePlayer(), 0f));
            Assert.IsTrue(Ask(turns, 11, AttackKind.Close, SparkPlayer(), 0f));
            Assert.IsTrue(turns.Request(20, AttackKind.Ranged, ForgePlayer(), 0f, 3f, 3.1f, out _));
            Assert.IsFalse(turns.Request(21, AttackKind.Ranged, SparkPlayer(), 0f, 3f, 3.1f, out AttackTurns.Refusal why));
            Assert.AreEqual(AttackTurns.Refusal.TooMany, why);
            Assert.AreEqual(2, turns.CountOn(Forge));
            Assert.AreEqual(1, turns.CountOn(Spark));
        }

        [Test]
        public void PlayerReviving_GetsOnlyOneAttacker()
        {
            var turns = new AttackTurns(tuning);
            Assert.IsTrue(Ask(turns, 10, AttackKind.Close, ForgePlayer(reviving: true), 0f));
            Assert.IsFalse(turns.Request(20, AttackKind.Ranged, ForgePlayer(reviving: true), 0f, 3f, 3.1f, out AttackTurns.Refusal why));
            Assert.AreEqual(AttackTurns.Refusal.Reviving, why);
        }

        [Test]
        public void PlayerHeldByAClaw_OrDown_GetsNoAttackers()
        {
            var turns = new AttackTurns(tuning);
            Assert.IsFalse(Ask(turns, 10, AttackKind.Close, ForgePlayer(held: true), 0f, out AttackTurns.Refusal why));
            Assert.AreEqual(AttackTurns.Refusal.Held, why);
            Assert.IsFalse(Ask(turns, 10, AttackKind.Close, Player(Forge, ForgeDash, ForgeCooldown, down: true), 0f, out why));
            Assert.AreEqual(AttackTurns.Refusal.Down, why);
        }

        [Test]
        public void PlayerGone_TheirTurnsAreForgotten()
        {
            var turns = new AttackTurns(tuning);
            Assert.IsTrue(Ask(turns, 10, AttackKind.Close, ForgePlayer(), 0f));
            Assert.IsTrue(Ask(turns, 11, AttackKind.Close, SparkPlayer(), 0f));
            turns.ForgetPlayer(Forge);
            Assert.IsFalse(turns.Holds(10));
            Assert.IsTrue(turns.Holds(11));
        }

        // ------------------------------------------------------------------ the real movement numbers (Unity only)

        [TestCase("Forge", 0.72f)]
        [TestCase("Spark", 0.5f)]
        public void MovementAssets_GiveTheExpectedGap(string character, float expected)
        {
            var settings = UnityEditor.AssetDatabase.LoadAssetAtPath<Player.MovementSettings>(
                $"Assets/_Project/ScriptableObjects/Movement/SO_Movement_{character}.asset");
            if (settings == null)
                Assert.Ignore("Movement settings not found (needs the Unity editor).");
            Assert.AreEqual(expected, AttackTurns.GapFor(settings.dodgeDuration, settings.dodgeCooldown), 1e-4f);
        }

        // ------------------------------------------------------------------ the brain: squads connected to enemies and players

        static SquadMemberView Member(int id, SquadRole role, float x, int sensed = Forge, bool alerted = true, float y = 0f) => new()
        {
            Id = id, Role = role, Position = new Vector2(x, y), Alive = true, Alerted = alerted, HealthShare = 1f, Facing = 1,
            Sensed = alerted ? sensed : -1, WarningTime = 0.5f, HurtTime = -1f, Holding = -1,
        };

        static SquadPlayerView PlayerAt(int id, float x, float gap = ForgeDash + ForgeCooldown) => new()
        {
            Id = id, Position = new Vector2(x, 0f), Grounded = true, Facing = 1, Gap = gap, SinceDash = 100f,
            DashDistance = 2.64f, AirDashDistance = 2.64f, Gravity = 40f,
        };

        SquadBrain Think(SquadBrain brain, float now, List<SquadMemberView> members, params SquadPlayerView[] players)
        {
            brain.Think(now, members, players);
            return brain;
        }

        [Test]
        public void BelowThree_OrdersLeaveEnemiesAlone_AndEveryTurnIsGiven()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 2f), Member(11, SquadRole.Front, -2f) };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            foreach (SquadOrder order in brain.Orders)
            {
                Assert.AreEqual(-1, order.Squad);
                Assert.AreEqual(-1, order.Target, "Alone it picks its own target, as before.");
                Assert.IsTrue(order.MayAttack);
                Assert.IsFalse(order.HasGoal, "Alone it walks where its own code says.");
                Assert.IsFalse(order.HasAim);
            }
            Assert.IsTrue(brain.RequestTurn(10, 0f, out _));
            Assert.IsTrue(brain.RequestTurn(11, 0f, out _), "Two close attacks at once: allowed outside a squad, exactly as before.");
            Assert.AreEqual(0, brain.Turns.Active.Count);
        }

        [Test]
        public void InASquad_OnlyOneCloseAttackerAtATime()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 1.2f), Member(11, SquadRole.Front, -1.2f), Member(12, SquadRole.Front, 3f) };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            Assert.That(brain.Orders[0].Squad, Is.GreaterThan(0));
            int first = -1;
            for (int i = 0; i < 3; i++)
                if (brain.Orders[i].MayAttack && brain.RequestTurn(members[i].Id, 0f, out _))
                {
                    first = i;
                    break;
                }
            Assert.That(first, Is.GreaterThanOrEqualTo(0), "Somebody gets to go in.");
            for (int i = 0; i < 3; i++)
                if (i != first)
                    Assert.IsFalse(brain.RequestTurn(members[i].Id, 0.1f, out _));
        }

        [Test]
        public void TwoPlayers_SquadSplitsItsAttention()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView>
            {
                Member(10, SquadRole.Front, 0f, Forge), Member(11, SquadRole.Front, 0.5f, Forge),
                Member(12, SquadRole.Front, 1f, Spark), Member(13, SquadRole.Front, 1.5f, Spark),
            };
            Think(brain, 0f, members, PlayerAt(Forge, -3f), PlayerAt(Spark, 4f, SparkDash + SparkCooldown));
            int onForge = 0, onSpark = 0;
            foreach (SquadOrder order in brain.Orders)
            {
                if (order.Target == Forge) onForge++;
                if (order.Target == Spark) onSpark++;
            }
            Assert.AreEqual(2, onForge);
            Assert.AreEqual(2, onSpark);
        }

        [Test]
        public void TwoPlayers_OneFarAway_TheNearOneGetsEveryone()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 0f), Member(11, SquadRole.Front, 1f), Member(12, SquadRole.Front, 2f, Spark) };
            Think(brain, 0f, members, PlayerAt(Forge, 3f), PlayerAt(Spark, 40f));
            foreach (SquadOrder order in brain.Orders)
                Assert.AreEqual(Forge, order.Target);
        }

        [Test]
        public void TheSquadOnlyKnowsPlayersItsMembersSee()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 0f), Member(11, SquadRole.Front, 1f), Member(12, SquadRole.Front, 2f) };
            Think(brain, 0f, members, PlayerAt(Forge, 3f), PlayerAt(Spark, 6f));
            int squad = brain.Orders[0].Squad;
            Assert.IsTrue(brain.Knows(squad, Forge));
            Assert.IsFalse(brain.Knows(squad, Spark), "Nobody in the squad has seen Spark.");
            foreach (SquadOrder order in brain.Orders)
                Assert.AreEqual(Forge, order.Target);
        }

        [Test]
        public void HeldPlayer_IsLeftAlone_WhileTheirPartnerIsFree()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView>
            {
                Member(10, SquadRole.Front, 0f, Forge), Member(11, SquadRole.Front, 1f, Forge), Member(12, SquadRole.Front, 2f, Spark),
            };
            SquadPlayerView forge = PlayerAt(Forge, 0.5f);
            forge.Held = true;
            Think(brain, 0f, members, forge, PlayerAt(Spark, 10f));
            foreach (SquadOrder order in brain.Orders)
                Assert.AreEqual(Spark, order.Target, "Nobody hits the held player; they go for the partner.");
        }

        [Test]
        public void OneNotices_TheOthersAreToldAMomentLater()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView>
            {
                Member(10, SquadRole.Front, 0f), Member(11, SquadRole.Front, 4f, alerted: false), Member(12, SquadRole.Turret, 8f, alerted: false, y: 5f),
            };
            var forge = PlayerAt(Forge, -3f);
            bool toldTooEarly = false;
            float toldAt = -1f;
            for (float t = 0f; t <= 1.5f && toldAt < 0f; t += 0.125f)
            {
                Think(brain, t, members, forge);
                for (int i = 1; i < 3; i++)
                    if (brain.Orders[i].AlertTo == Forge)
                    {
                        if (t < tuning.alertDelayMin - 0.001f)
                            toldTooEarly = true;
                        toldAt = t;
                    }
            }
            Assert.IsFalse(toldTooEarly);
            Assert.That(toldAt, Is.InRange(tuning.alertDelayMin, tuning.alertDelayMax + 0.13f));
        }

        [Test]
        public void OneNotices_WithOnlyTwoAround_NobodyIsTold()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 0f), Member(11, SquadRole.Front, 4f, alerted: false) };
            for (float t = 0f; t <= 2f; t += 0.125f)
            {
                Think(brain, t, members, PlayerAt(Forge, -3f));
                Assert.AreEqual(-1, brain.Orders[1].AlertTo, "Below 3 nothing changes: the other one has to see the player itself.");
            }
        }

        [Test]
        public void DeadOrRemovedEnemy_LosesItsTurnAtOnce()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 1f), Member(11, SquadRole.Front, 2f), Member(12, SquadRole.Front, 3f) };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            int holder = -1;
            for (int i = 0; i < 3 && holder < 0; i++)
                if (brain.RequestTurn(members[i].Id, 0f, out _))
                    holder = members[i].Id;
            Assert.IsTrue(brain.Turns.Holds(holder));

            members.RemoveAll(m => m.Id == holder); // its wave ended / its room was unloaded
            Think(brain, 0.125f, members, PlayerAt(Forge, 0f));
            Assert.IsFalse(brain.Turns.Holds(holder));
        }
    }
}
