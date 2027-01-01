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
            Assert.IsTrue(turns.Request(20, AttackKind.Ranged, forge, 0f, 0.8f + forge.Gap + 0.02f, 2f, out _));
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

        [Test]
        public void SquadKilledDown_SurvivorsMayNotAttackForAMoment()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 1f), Member(11, SquadRole.Front, 2f), Member(12, SquadRole.Front, 3f) };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            SquadMemberView dead = members[2];
            dead.Alive = false;
            members[2] = dead;
            Think(brain, 1f, members, PlayerAt(Forge, 0f));
            Assert.AreEqual(-1, brain.Orders[0].Squad);
            Assert.IsTrue(brain.Orders[0].Hesitate);
            Assert.IsFalse(brain.RequestTurn(10, 1.1f, out _));
            Think(brain, 1f + tuning.breakHesitation + 0.05f, members, PlayerAt(Forge, 0f));
            Assert.IsFalse(brain.Orders[0].Hesitate);
            Assert.IsTrue(brain.RequestTurn(10, 1.7f, out _), "After the pause it fights on its own again, as before.");
        }

        // ------------------------------------------------------------------ positions and spacing

        static int IndexOf(List<SquadMemberView> members, int id) => members.FindIndex(m => m.Id == id);

        [Test]
        public void Fronts_OneGoesIn_TheOthersWaitOnTheirOwnSide_FarEnoughApart()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView>
            {
                Member(10, SquadRole.Front, 2f), Member(11, SquadRole.Front, 3f), Member(12, SquadRole.Front, 4f), Member(13, SquadRole.Front, -2.5f),
            };
            for (float t = 0f; t < 6f; t += 0.125f)
            {
                Think(brain, t, members, PlayerAt(Forge, 0f));
                int goers = 0;
                var spots = new List<float>();
                for (int i = 0; i < members.Count; i++)
                {
                    SquadOrder order = brain.Orders[i];
                    if (order.MayAttack)
                    {
                        goers++;
                        Assert.IsFalse(order.HasGoal, "The one going in walks at the player with its own code.");
                        continue;
                    }
                    Assert.IsTrue(order.HasGoal);
                    Assert.AreEqual(Mathf.Sign(members[i].Position.x), Mathf.Sign(order.GoalX), "Waits on its own side: never walks through the player.");
                    Assert.That(Mathf.Abs(order.GoalX), Is.GreaterThanOrEqualTo(tuning.frontWaitDistance - tuning.swayDistance - 1e-3f));
                    spots.Add(order.GoalX);
                }
                Assert.AreEqual(1, goers, "Exactly one front goes in.");
                for (int a = 0; a < spots.Count; a++)
                    for (int b = a + 1; b < spots.Count; b++)
                        Assert.That(Mathf.Abs(spots[a] - spots[b]), Is.GreaterThanOrEqualTo(tuning.frontSpacing - 1e-3f), $"at {t:0.00}s");
            }
        }

        [Test]
        public void Fronts_WaitingOnesKeepSwaying()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 2f), Member(11, SquadRole.Front, 5f), Member(12, SquadRole.Front, 6f) };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            int waiting = brain.Orders[1].MayAttack ? 2 : 1;
            float first = brain.Orders[waiting].GoalX;
            Think(brain, 1.2f, members, PlayerAt(Forge, 0f));
            Assert.AreNotEqual(first, brain.Orders[waiting].GoalX, "Waiting enemies move a little, they don't stand frozen.");
        }

        [Test]
        public void Fronts_AfterAttackingItGoesToTheBackOfTheLine()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 1.5f), Member(11, SquadRole.Front, 2.5f), Member(12, SquadRole.Front, -3f) };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            int first = brain.Orders.Count > 0 && brain.Orders[0].MayAttack ? 10 : -1;
            Assert.AreEqual(10, first, "The nearest goes first.");
            Assert.IsTrue(brain.RequestTurn(10, 0f, out _));
            brain.ReleaseTurn(10, 1.5f); // attacked and recovered
            Think(brain, 1.6f, members, PlayerAt(Forge, 0f));
            Assert.IsFalse(brain.Orders[0].MayAttack, "The one that just attacked waits its turn.");
        }

        [Test]
        public void Fronts_BelowHalfHealth_DontGoIn_AndStepBackBehindAnother()
        {
            var brain = new SquadBrain(tuning);
            SquadMemberView hurt = Member(10, SquadRole.Front, 1.5f);
            hurt.HealthShare = 0.25f;
            var members = new List<SquadMemberView> { hurt, Member(11, SquadRole.Front, 3f), Member(12, SquadRole.Front, 4f) };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            Assert.IsFalse(brain.Orders[0].MayAttack, "The hurt one gives up its turn.");
            int waitingHealthy = brain.Orders[1].MayAttack ? 2 : 1;
            Assert.That(brain.Orders[0].GoalX, Is.GreaterThan(brain.Orders[waitingHealthy].GoalX), "It steps back behind another front.");
        }

        [TestCase(true, 6f, 9f)]
        [TestCase(false, 4f, 6f)]
        public void Ranged_KeepsItsDistance_WithAndWithoutAFront(bool withFront, float near, float far)
        {
            var brain = new SquadBrain(tuning);
            SquadRole other = withFront ? SquadRole.Front : SquadRole.Turret;
            var members = new List<SquadMemberView>
            {
                Member(10, other, 1.5f, y: withFront ? 0f : 5f), Member(11, other, -2f, y: withFront ? 0f : 5f), Member(20, SquadRole.Ranged, 2f),
            };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            SquadOrder gunner = brain.Orders[2];
            Assert.IsTrue(gunner.HasGoal);
            Assert.That(gunner.GoalX, Is.InRange(near - tuning.swayDistance, far + tuning.swayDistance), "Too close: it backs away, on its own side.");
            members[2] = Member(20, SquadRole.Ranged, 14f);
            Think(brain, 0.125f, members, PlayerAt(Forge, 0f));
            Assert.That(brain.Orders[2].GoalX, Is.InRange(near - tuning.swayDistance, far + tuning.swayDistance), "Too far: it comes closer.");
        }

        [Test]
        public void Flyer_HoversAwayFromTheFront_AndDivesOnlyAtAnOpening()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView>
            {
                Member(10, SquadRole.Front, 1.5f), Member(11, SquadRole.Front, 4f), Member(30, SquadRole.Flyer, 1f, y: 2.4f),
            };
            SquadPlayerView forge = PlayerAt(Forge, 0f);
            Think(brain, 0f, members, forge);
            Assert.AreEqual(-1, brain.Orders[2].HoverSide, "The front goes in from the right: the flyer hovers on the left.");
            Assert.IsFalse(brain.Orders[2].MayAttack);

            forge.SinceDash = 0.1f; // dashed a moment ago: too soon for anybody to react
            Think(brain, 0.125f, members, forge);
            Assert.IsFalse(brain.Orders[2].MayAttack);
            forge.SinceDash = 0.4f;
            Think(brain, 0.25f, members, forge);
            Assert.IsTrue(brain.Orders[2].MayAttack, "Just dashed: that's the opening.");

            forge.SinceDash = 100f;
            forge.Attacking = true;
            forge.AttackTime = 0.3f;
            forge.Facing = 1; // swinging at the front on the right
            Think(brain, 0.375f, members, forge);
            Assert.IsTrue(brain.Orders[2].MayAttack, "Attacking someone else: that's an opening too.");
        }

        [Test]
        public void Trapper_WaitsBehindThePlayer_WhereTheFrontPushesThem()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView>
            {
                Member(10, SquadRole.Front, 1.5f), Member(11, SquadRole.Front, 4f), Member(40, SquadRole.Trapper, 0f, y: 5f),
            };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            Assert.IsTrue(brain.Orders[2].HasGoal);
            Assert.That(brain.Orders[2].GoalX, Is.InRange(-tuning.trapperFar, -tuning.trapperNear), "The front comes from the right, so the claw waits on the left.");
        }

        [Test]
        public void Charger_OnlyChargesWhenNoFriendIsInItsLane()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 3f), Member(11, SquadRole.Front, -3f), Member(50, SquadRole.Charger, 8f) };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            Assert.IsFalse(brain.Orders[2].MayAttack, "A front stands between it and the player.");
            members[0] = Member(10, SquadRole.Front, -5f);
            Think(brain, 0.125f, members, PlayerAt(Forge, 0f));
            Assert.IsTrue(brain.Orders[2].MayAttack);
        }

        // ------------------------------------------------------------------ dash memory and prediction

        /// <summary>A wall at <see cref="WallX"/> and (for dashes on the ground) the floor ending at <see cref="LedgeX"/>.</summary>
        sealed class FakeLevel : ILandingProbe
        {
            public float WallX = float.MaxValue, LedgeX = float.MaxValue;

            public float Clear(Vector2 feet, int direction, float max, bool onGround)
            {
                float clear = max;
                if (direction > 0 && WallX < float.MaxValue)
                    clear = Mathf.Min(clear, Mathf.Max(0f, WallX - 0.4f - feet.x));
                if (onGround && direction > 0 && LedgeX < float.MaxValue)
                    clear = Mathf.Min(clear, Mathf.Max(0f, LedgeX - feet.x));
                return clear;
            }

            public bool FloorBelow(Vector2 point, float maxDrop, out float floorY)
            {
                floorY = 0f;
                return point.y >= 0f;
            }
        }

        [Test]
        public void DashMemory_ClassifiesDashes()
        {
            // Attacker on the right (+1).
            Assert.AreEqual(DashClass.Away, DashMemory.Classify(-1, 1, 0));
            Assert.AreEqual(DashClass.Towards, DashMemory.Classify(1, 1, 0));
            Assert.AreEqual(DashClass.Against, DashMemory.Classify(1, 0, -1), "Running left, dashes right, nobody near.");
            Assert.AreEqual(DashClass.Away, DashMemory.Classify(-1, 1, 1), "Away from the attacker counts first.");
            Assert.AreEqual(-1, DashMemory.DirectionOf(DashClass.Away, 1, 0, 1));
            Assert.AreEqual(1, DashMemory.DirectionOf(DashClass.Towards, 1, 0, -1));
            Assert.AreEqual(-1, DashMemory.DirectionOf(DashClass.Against, 0, 1, 1));
        }

        [Test]
        public void DashMemory_AssumesAwayUntilItHasSeenEnough_ThenUsesTheMostCommon()
        {
            var memory = new DashMemory(tuning.dashMemory);
            memory.Remember(Forge, DashClass.Towards);
            memory.Remember(Forge, DashClass.Towards);
            Assert.AreEqual(DashClass.Away, memory.Likely(Forge, tuning.dashesToTrust), "Two dashes are not enough to go on.");
            memory.Remember(Forge, DashClass.Towards);
            Assert.AreEqual(DashClass.Towards, memory.Likely(Forge, tuning.dashesToTrust));
            Assert.AreEqual(DashClass.Away, memory.Likely(Spark, tuning.dashesToTrust), "Each player has their own memory.");
        }

        [Test]
        public void DashMemory_RemembersOnlyTheLastSix()
        {
            var memory = new DashMemory(tuning.dashMemory);
            for (int i = 0; i < 6; i++)
                memory.Remember(Forge, DashClass.Against);
            for (int i = 0; i < 4; i++)
                memory.Remember(Forge, DashClass.Towards);
            Assert.AreEqual(6, memory.Count(Forge));
            Assert.AreEqual(4, memory.CountOf(Forge, DashClass.Towards));
            Assert.AreEqual(DashClass.Towards, memory.Likely(Forge, tuning.dashesToTrust), "Old habits are forgotten.");
        }

        [TestCase(2.64f)] // Forge: 12 m/s for 0.22 s
        [TestCase(4f)]    // Spark: 20 m/s for 0.2 s
        [TestCase(7.2f)]  // Spark's Air Dash: 30 m/s for 0.24 s
        public void Landing_OnOpenFloor_IsTheRealDashDistance(float distance)
        {
            Vector2 end = LandingPredictor.DashLanding(new Vector2(10f, 0f), -1, distance, true, new OpenFloor());
            Assert.AreEqual(10f - distance, end.x, 1e-4f);
            Assert.AreEqual(0f, end.y, 1e-4f);
        }

        [Test]
        public void Landing_IsStoppedByWalls()
        {
            var level = new FakeLevel { WallX = 12.4f };
            Vector2 end = LandingPredictor.DashLanding(new Vector2(10f, 0f), 1, 4f, true, level);
            Assert.AreEqual(12f, end.x, 1e-4f, "Stops with its body against the wall.");
            end = LandingPredictor.DashLanding(new Vector2(10f, 3f), 1, 7.2f, false, level);
            Assert.AreEqual(12f, end.x, 1e-4f, "An air dash stops at the wall too.");
        }

        [Test]
        public void Landing_OnTheGround_IsStoppedByLedges_InTheAirItIsNot()
        {
            var level = new FakeLevel { LedgeX = 11.5f };
            Assert.AreEqual(11.5f, LandingPredictor.DashLanding(new Vector2(10f, 0f), 1, 4f, true, level).x, 1e-4f);
            Assert.AreEqual(14f, LandingPredictor.DashLanding(new Vector2(10f, 0f), 1, 4f, false, level).x, 1e-4f);
        }

        [Test]
        public void Touchdown_FindsWhereAFallingPlayerLands()
        {
            Assert.IsTrue(LandingPredictor.Touchdown(new Vector2(0f, 5f), new Vector2(2f, 0f), 40f, new OpenFloor(), out Vector2 point, out float time));
            Assert.AreEqual(0.5f, time, 1e-3f); // 5 = 40 t^2 / 2
            Assert.AreEqual(1f, point.x, 1e-3f);
            Assert.AreEqual(0f, point.y, 1e-3f);
        }

        [Test]
        public void Prediction_NeverTwiceInARowOnTheSamePlayer()
        {
            var chooser = new PredictionChooser();
            bool last = false;
            for (int i = 0; i < 20; i++)
            {
                bool now = chooser.Decide(Forge, 1f, 0f); // it would like to predict every time
                Assert.IsFalse(last && now, $"shot {i}");
                last = now;
            }
            Assert.IsTrue(chooser.Decide(Spark, 1f, 0f), "Another player has their own count.");
            Assert.IsFalse(chooser.Decide(Spark, 0.65f, 0.1f), "Spark's last shot was a prediction, so this one isn't.");
            Assert.IsFalse(chooser.Decide(Spark, 0.65f, 0.9f), "Roll above the chance: it leads instead.");
        }

        [Test]
        public void Prediction_TurretShotsNeverPredictTwiceInARow_AndLeadOtherwise()
        {
            var brain = new SquadBrain(tuning, seed: 7);
            var members = new List<SquadMemberView>
            {
                Member(10, SquadRole.Front, 1.2f), Member(11, SquadRole.Front, -3.5f), Member(60, SquadRole.Turret, 4f, y: 5f),
            };
            for (int i = 0; i < 6; i++)
                brain.Memory.Remember(Forge, DashClass.Towards); // this player always dashes at the attacker
            SquadPlayerView forge = PlayerAt(Forge, 0f);
            forge.Velocity = new Vector2(3f, 0f);
            bool lastPredicted = false;
            int predictions = 0;
            for (int shot = 0; shot < 40; shot++)
            {
                float t = shot * 10f;
                members[0] = Member(10, SquadRole.Front, 1.2f);
                SquadMemberView warning = members[0];
                warning.Warning = true; // the front is about to hit: a dash is coming
                members[0] = warning;
                Think(brain, t, members, forge);
                Assert.IsTrue(brain.Orders[2].HasAim, "Turrets in a squad always get an aim point.");
                Assert.IsTrue(brain.RequestTurn(60, t + 1f, out _), $"shot {shot}");
                SquadOrder turret = brain.Orders[2];
                if (turret.AimIsPrediction)
                {
                    predictions++;
                    Assert.IsFalse(lastPredicted, $"shot {shot}: two predictions in a row");
                    Assert.AreEqual(2.64f, turret.Aim.x, 1e-3f, "Dashes towards the front on the right: lands 2.64 m right.");
                    Assert.AreEqual(1f, turret.Aim.y, 1e-3f, "Aims at the middle of the body there.");
                }
                else
                    Assert.Greater(turret.Aim.x, 0.5f, "Otherwise it aims ahead of the player's movement.");
                lastPredicted = turret.AimIsPrediction;
                brain.ReleaseTurn(60, t + 3f);
            }
            Assert.That(predictions, Is.InRange(8, 20), "Roughly 0.65 / 1.65 of the shots once 'never twice in a row' is applied.");
        }

        [Test]
        public void DashesAreOnlyRemembered_IfAnEnemyWasThereToSeeThem()
        {
            var brain = new SquadBrain(tuning);
            Think(brain, 0f, new List<SquadMemberView>(), PlayerAt(Forge, 0f));
            brain.NoteDash(Forge, 1, 0);
            Assert.AreEqual(0, brain.Memory.Count(Forge));
            Think(brain, 1f, new List<SquadMemberView> { Member(10, SquadRole.Front, 3f) }, PlayerAt(Forge, 0f));
            brain.NoteDash(Forge, -1, 0);
            Assert.AreEqual(1, brain.Memory.Count(Forge));
            Assert.AreEqual(1, brain.Memory.CountOf(Forge, DashClass.Away));
        }

        // ------------------------------------------------------------------ team moves

        static SquadMemberView With(SquadMemberView m, bool warning = false, bool disabled = false, int holding = -1)
        {
            m.Warning = warning;
            m.Disabled = disabled;
            m.Busy = disabled || holding >= 0;
            m.Holding = holding;
            return m;
        }

        [Test]
        public void TeamMoves_OnlyOneAtATime_AndAGapBetweenThem()
        {
            var brain = new SquadBrain(tuning, seed: 3);
            var members = new List<SquadMemberView>
            {
                Member(10, SquadRole.Front, 1.5f), Member(11, SquadRole.Front, -3.5f), Member(20, SquadRole.Ranged, 7f),
                Member(30, SquadRole.Flyer, -1.5f, y: 2.4f), Member(60, SquadRole.Turret, 5f, y: 5f),
            };
            var heldSince = new Dictionary<int, float>();
            TeamMove running = null;
            float lastStop = -100f;
            int starts = 0;
            for (float t = 0f; t < 90f; t += 0.125f)
            {
                Think(brain, t, members, PlayerAt(Forge, 0f));
                Assert.That(brain.Moves.RunningCount, Is.LessThanOrEqualTo(1));
                var names = new HashSet<string>();
                foreach (SquadOrder order in brain.Orders)
                    if (order.Move != null)
                        names.Add(order.Move);
                Assert.That(names.Count, Is.LessThanOrEqualTo(1), $"at {t:0.0}s: {string.Join(", ", names)}");

                TeamMove now = brain.Moves.CurrentOf(brain.Orders[0].Squad);
                if (now != null && running == null)
                {
                    starts++;
                    Assert.That(t, Is.GreaterThanOrEqualTo(lastStop + tuning.teamMoveGap - 0.001f), $"{now.Name} started too soon");
                }
                if (now == null && running != null)
                    lastStop = t;
                running = now;

                // Everybody allowed to attack asks for a turn; an attack takes 1.2 s from the turn to recovering.
                for (int i = 0; i < members.Count; i++)
                {
                    int id = members[i].Id;
                    if (heldSince.TryGetValue(id, out float since))
                    {
                        if (t - since > 1.2f)
                        {
                            brain.ReleaseTurn(id, t);
                            heldSince.Remove(id);
                        }
                    }
                    else if (brain.Orders[i].MayAttack && brain.RequestTurn(id, t, out _))
                        heldSince[id] = t;
                }
            }
            Assert.That(starts, Is.GreaterThanOrEqualTo(3), "Team moves do happen.");
        }

        [Test]
        public void TeamMove_IsSignalledFirst_AndChangesNothingUntilTheSignalIsOver()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 1.5f), Member(11, SquadRole.Front, -3.5f), Member(20, SquadRole.Ranged, 7f) };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            TeamMove move = brain.Moves.CurrentOf(brain.Orders[0].Squad);
            Assert.IsNotNull(move);
            Assert.AreEqual("Cover fire", move.Name);
            CollectionAssert.Contains(brain.Moves.Signals, 20, "The gunner blinks and beeps.");
            Assert.IsTrue(brain.Orders[0].MayAttack, "During the signal nothing changes yet.");
            Think(brain, 0.125f, members, PlayerAt(Forge, 0f));
            Assert.AreEqual(0, brain.Moves.Signals.Count, "One signal per move.");
        }

        [Test]
        public void DebugView_KnowsWhenTheMoveStarted_AndWhetherItIsPastItsSignal()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 1.5f), Member(11, SquadRole.Front, -3.5f), Member(20, SquadRole.Ranged, 7f) };
            Assert.AreEqual(-1f, brain.Moves.StartedAtOf(1), "No squad, no move.");
            Think(brain, 2f, members, PlayerAt(Forge, 0f));
            int squad = brain.Orders[0].Squad;
            Assert.AreEqual(2f, brain.Moves.StartedAtOf(squad), 1e-4f);
            Assert.IsFalse(brain.Moves.IsActive(squad, 2f), "Still signalling.");
            Assert.IsTrue(brain.Moves.IsActive(squad, 2f + tuning.signalLead));
        }

        [Test]
        public void CoverFire_TheFrontWaitsForTheShot_ThenGoesIn()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 1.5f), Member(11, SquadRole.Front, -3.5f), Member(20, SquadRole.Ranged, 7f) };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            Think(brain, tuning.signalLead + 0.01f, members, PlayerAt(Forge, 0f));
            Assert.IsFalse(brain.Orders[0].MayAttack, "The front waits for the cover.");
            Assert.IsTrue(brain.Orders[0].HasGoal);
            Assert.IsTrue(brain.Orders[2].MayAttack);
            Assert.AreEqual("Cover fire", brain.Orders[2].Move);

            members[2] = With(members[2], warning: true); // the gunner aims
            Think(brain, tuning.signalLead + 0.2f, members, PlayerAt(Forge, 0f));
            Assert.IsTrue(brain.Orders[0].MayAttack, "The shot is coming: the front goes in behind it.");
            Assert.IsFalse(brain.Orders[0].HasGoal);
        }

        [Test]
        public void DashTrap_TurretWaitsForTheFront_ThenAimsAtTheLanding()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 1.5f), Member(11, SquadRole.Front, -3.5f), Member(60, SquadRole.Turret, 5f, y: 5f) };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            Assert.AreEqual("Dash trap", brain.Moves.CurrentOf(brain.Orders[0].Squad)?.Name);
            Think(brain, tuning.signalLead + 0.01f, members, PlayerAt(Forge, 0f));
            Assert.IsFalse(brain.Orders[2].MayAttack, "The turret holds its fire until the front's blow is coming.");
            Assert.IsFalse(brain.RequestTurn(60, tuning.signalLead + 0.02f, out _));

            Assert.IsTrue(brain.RequestTurn(10, 0.6f, out _)); // the front starts its warning: hurts 1.1 - 1.4
            members[0] = With(members[0], warning: true);
            Think(brain, 0.7f, members, PlayerAt(Forge, 0f));
            Assert.IsTrue(brain.Orders[2].MayAttack);
            Assert.IsFalse(brain.RequestTurn(60, 0.7f, out AttackTurns.Refusal why), "Too soon: the gap rule beats the team move.");
            Assert.AreEqual(AttackTurns.Refusal.TooSoon, why);
            // The front hurts until 1.4; Forge's dash is back 0.77 s later, so the shot may land from 2.17: warning from 1.7.
            Assert.IsFalse(brain.RequestTurn(60, 1.6f, out _));
            Assert.IsTrue(brain.RequestTurn(60, 1.7f, out _), "Once its shot would land after the player's dash is back.");
            Assert.IsTrue(brain.Orders[2].AimIsPrediction, "It aims at where the usual dash lands.");
            Assert.AreEqual(-2.64f, brain.Orders[2].Aim.x, 1e-3f, "Front on the right, no dashes seen yet: away, to the left.");
        }

        [Test]
        public void StopTheRescue_EveryoneGoesForThePartner_OneAtATime()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView>
            {
                With(Member(40, SquadRole.Trapper, 0f, y: 4f), holding: Forge), Member(10, SquadRole.Front, 2f, Spark),
                Member(11, SquadRole.Front, 5f, Spark), Member(20, SquadRole.Ranged, 9f, Spark),
            };
            SquadPlayerView forge = PlayerAt(Forge, 0f);
            forge.Held = true;
            Think(brain, 0f, members, forge, PlayerAt(Spark, 6f, SparkDash + SparkCooldown));
            Assert.AreEqual("Stop the rescue", brain.Moves.CurrentOf(brain.Orders[1].Squad)?.Name);
            Think(brain, tuning.signalLead + 0.01f, members, forge, PlayerAt(Spark, 6f, SparkDash + SparkCooldown));
            int attackers = 0;
            for (int i = 1; i < members.Count; i++)
            {
                Assert.AreEqual(Spark, brain.Orders[i].Target, "Nobody goes for the held player.");
                if (brain.Orders[i].MayAttack)
                    attackers++;
            }
            Assert.AreEqual(1, attackers, "One attacker at a time on the partner.");
            Assert.IsFalse(brain.RequestTurn(10, 1f, out _) && brain.RequestTurn(11, 1f, out _) && brain.RequestTurn(20, 1f, out _));

            members[0] = With(members[0]); // the partner freed them
            forge.Held = false;
            Think(brain, 1.5f, members, forge, PlayerAt(Spark, 6f, SparkDash + SparkCooldown));
            Assert.IsNull(brain.Moves.CurrentOf(brain.Orders[1].Squad));
        }

        [Test]
        public void HealShot_OnlyAfterThePlayerHasStoodStillHealingForAMoment()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 3.5f), Member(11, SquadRole.Front, -3.5f), Member(20, SquadRole.Ranged, 7f) };
            SquadPlayerView forge = PlayerAt(Forge, 0f);
            forge.HealTime = tuning.healStillTime - 0.1f;
            Think(brain, 0f, members, forge);
            Assert.AreNotEqual("Heal shot", brain.Moves.CurrentOf(brain.Orders[0].Squad)?.Name);

            var brain2 = new SquadBrain(tuning);
            forge.HealTime = tuning.healStillTime + 0.05f;
            Think(brain2, 0f, members, forge);
            Assert.AreEqual("Heal shot", brain2.Moves.CurrentOf(brain2.Orders[0].Squad)?.Name);
            Think(brain2, tuning.signalLead + 0.01f, members, forge);
            Assert.IsTrue(brain2.Orders[2].HasAim);
            Assert.AreEqual(1f, brain2.Orders[2].Aim.y, 1e-3f, "Right at them: they are standing still.");
        }

        [Test]
        public void CatchTheLanding_AfterALongTimeInTheAir_AtMostOnceEvery8s()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 3.5f), Member(11, SquadRole.Front, -3.5f), Member(60, SquadRole.Turret, 5f, y: 6f) };
            SquadPlayerView forge = PlayerAt(Forge, 0f);
            forge.Grounded = false;
            forge.Position = new Vector2(0f, 5f);
            forge.Velocity = new Vector2(2f, 0f);
            forge.AirTime = tuning.catchAirTime + 0.05f;
            Think(brain, 0f, members, forge);
            Assert.AreEqual("Catch the landing", brain.Moves.CurrentOf(brain.Orders[0].Squad)?.Name);
            Think(brain, tuning.signalLead + 0.01f, members, forge);
            Assert.IsTrue(brain.Orders[2].HasAim);
            Assert.AreEqual(0f + 2f * 0.5f, brain.Orders[2].Aim.x, 0.05f, "Aims where they touch down (gravity 40, 5 m up: 0.5 s).");

            // Landed and done; another long jump 7 s after the first start: too soon for a second catch.
            forge.Grounded = true;
            forge.AirTime = 0f;
            forge.Position = new Vector2(1f, 0f);
            Think(brain, 2f, members, forge);
            Think(brain, 3.2f, members, forge);
            forge.Grounded = false;
            forge.Position = new Vector2(1f, 5f);
            forge.AirTime = 1f;
            Think(brain, 7f, members, forge);
            Assert.AreNotEqual("Catch the landing", brain.Moves.CurrentOf(brain.Orders[0].Squad)?.Name);
        }

        [Test]
        public void TeamMove_StopsWhenAMemberTakingPartIsStunned()
        {
            var brain = new SquadBrain(tuning);
            var members = new List<SquadMemberView> { Member(10, SquadRole.Front, 1.5f), Member(11, SquadRole.Front, -3.5f), Member(20, SquadRole.Ranged, 7f) };
            Think(brain, 0f, members, PlayerAt(Forge, 0f));
            Assert.IsNotNull(brain.Moves.CurrentOf(brain.Orders[0].Squad));
            members[2] = With(members[2], disabled: true); // Spark shocked the gunner
            Think(brain, 0.6f, members, PlayerAt(Forge, 0f));
            Assert.IsNull(brain.Moves.CurrentOf(brain.Orders[0].Squad));
            Assert.AreEqual(SquadLogEntry.Type.MoveStopped, brain.LogAt(0).Kind);
            StringAssert.Contains("stunned", brain.LogAt(0).Text);
        }
    }
}
