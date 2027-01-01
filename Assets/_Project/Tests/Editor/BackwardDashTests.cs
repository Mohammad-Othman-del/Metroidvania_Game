using System.Reflection;
using Metroidvania.Combat;
using Metroidvania.EditorTools;
using Metroidvania.Input;
using Metroidvania.Player;
using Metroidvania.Player.States;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.Tests
{
    /// <summary>
    /// When a dash is the backward dash, and which way an attack goes after one. Runs the real PlayerController, motor and
    /// combo on a floor far away from the open scene, step by step, with each character's movement asset (copied) and the
    /// values of Set Up Backward Dash.
    /// </summary>
    public class BackwardDashTests
    {
        const string Forge = "Forge", Spark = "Spark";
        const float Dt = 1f / 60f;
        static readonly Vector3 Far = new(5000f, 3000f, 0f);

        GameObject floor, character;
        PlayerController player;
        MovementSettings settings;
        MethodInfo tick;

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(character);
            Object.DestroyImmediate(floor);
            Object.DestroyImmediate(settings);
        }

        // ------------------------------------------------------------------ helpers

        void Build(string who)
        {
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = Far + Vector3.down * 0.5f;
            floor.transform.localScale = new Vector3(400f, 1f, 10f);

            settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<MovementSettings>(who == Forge ? MovementSetup.ForgePath : MovementSetup.SparkPath));
            MovementSetup.ApplyBackwardDash(settings, who);

            character = new GameObject("BackwardDashTest") { layer = 2 };
            character.transform.position = Far + Vector3.up * 0.1f;
            var capsule = character.AddComponent<CapsuleCollider>();
            capsule.height = 2f;
            capsule.radius = 0.4f;
            capsule.center = Vector3.up;
            character.AddComponent<Rigidbody>().isKinematic = true;
            var motor = character.AddComponent<CharacterMotor>();
            Set(motor, "solidLayers", p => p.intValue = 1);
            character.AddComponent<HumanInputProvider>();
            player = character.AddComponent<PlayerController>();
            Set(player, "settings", p => p.objectReferenceValue = settings);

            var hitbox = new GameObject("Hitbox").AddComponent<Hitbox>();
            hitbox.transform.SetParent(character.transform, false);
            var combat = character.AddComponent<PlayerCombat>();
            ComboDefinition combo = ComboSetup.BuildInMemory(who, out CombatTuning tuning);
            Set(combat, "combo", p => p.objectReferenceValue = combo);
            Set(combat, "tuning", p => p.objectReferenceValue = tuning);
            Set(combat, "hitbox", p => p.objectReferenceValue = hitbox);

            foreach (Component c in new Component[] { motor, hitbox, combat, player })
                c.GetType().GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, null);
            tick = typeof(PlayerController).GetMethod("Tick", BindingFlags.Instance | BindingFlags.NonPublic);
            Physics.SyncTransforms();
            Wait(0.5f, 0f);
            Assert.IsTrue(player.IsGrounded, "standing on the test floor");
            Assert.AreEqual(PlayerStateId.Idle, player.State);
        }

        static void Set(Object target, string field, System.Action<SerializedProperty> set)
        {
            var so = new SerializedObject(target);
            set(so.FindProperty(field));
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        void Step(float stick, bool dash = false, bool attack = false, bool jump = false)
        {
            var frame = new PlayerInputFrame
            {
                Move = new Vector2(stick, 0f), DodgePressed = dash, AttackPressed = attack, JumpPressed = jump, JumpHeld = jump,
            };
            tick.Invoke(player, new object[] { frame, Dt });
            Physics.SyncTransforms();
        }

        void Wait(float seconds, float stick)
        {
            for (int i = Mathf.RoundToInt(seconds / Dt); i > 0; i--)
                Step(stick);
        }

        /// <summary>At full speed to the right.</summary>
        void RunRight()
        {
            Wait(0.5f, 1f);
            Assert.AreEqual(settings.maxRunSpeed, player.Velocity.x, 0.01f);
            Assert.AreEqual(1, player.Facing);
        }

        void AssertDash(bool backwards, int direction)
        {
            Assert.AreEqual(PlayerStateId.Dodge, player.State);
            Assert.AreEqual(backwards, player.IsDodgingBack, "backward dash");
            Assert.AreEqual(backwards ? -direction : direction, player.Facing, "facing");
            Assert.AreEqual(direction * settings.dodgeSpeed, player.Velocity.x, 0.01f, "the way it goes");
        }

        /// <summary>A backward dash to the left out of a run to the right, until it is over (the stick stays left).</summary>
        void DashBackLeft()
        {
            RunRight();
            Step(-1f, dash: true);
            AssertDash(true, -1);
            for (int guard = 0; player.State == PlayerStateId.Dodge; guard++)
            {
                Assert.Less(guard, 100, "the dash never ended");
                Step(-1f);
            }
        }

        void AssertAttacking(int facing)
        {
            for (int guard = 0; player.State != PlayerStateId.Attack; guard++)
            {
                Assert.Less(guard, 5, "the attack never started");
                Step(player.LastInput.Move.x);
            }
            Assert.AreEqual(facing, player.Facing, "the attack's direction");
        }

        // ------------------------------------------------------------------ when it is a backward dash

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void AgainstTheRun_IsBackwards(string who)
        {
            Build(who);
            RunRight();
            float from = character.transform.position.x;
            Step(-1f, dash: true); // the other direction and the dash in the same frame
            AssertDash(true, -1);
            Wait(settings.dodgeDuration - 2f * Dt, -1f);
            Assert.AreEqual(1, player.Facing, "he keeps facing the way he ran");
            Assert.Less(character.transform.position.x, from - 1f, "and moves the other way");
        }

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void WithTheRun_IsTheNormalDash(string who)
        {
            Build(who);
            RunRight();
            Step(1f, dash: true);
            AssertDash(false, 1);
        }

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void JustAfterTurning_IsBackwards(string who)
        {
            Build(who);
            RunRight();
            Wait(settings.turnTime - 2f * Dt, -1f);
            Assert.AreEqual(-1, player.Facing, "for the game he has turned");
            Step(-1f, dash: true);
            AssertDash(true, -1);
        }

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void LaterAfterTurning_IsTheNormalDash(string who)
        {
            Build(who);
            RunRight();
            Wait(settings.turnTime + 3f * Dt, -1f);
            Step(-1f, dash: true);
            AssertDash(false, -1);
        }

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void TurnedAndStraightBack_IsTheNormalDash(string who)
        {
            Build(who);
            RunRight();
            Wait(2f * Dt, -1f);
            Step(1f);
            Step(1f, dash: true); // his body never came round, so this goes forwards
            AssertDash(false, 1);
        }

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void StandingStill_IsTheNormalDash(string who)
        {
            Build(who);
            Step(-1f, dash: true);
            AssertDash(false, -1);
        }

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void InTheAir_IsTheNormalDash(string who)
        {
            Build(who);
            RunRight();
            Step(1f, jump: true);
            Wait(0.1f, 1f);
            Assert.IsFalse(player.IsGrounded);
            Step(-1f, dash: true);
            AssertDash(false, -1);
        }

        [Test]
        public void SwitchedOff_IsTheNormalDash()
        {
            Build(Forge);
            settings.backDash = false;
            RunRight();
            Step(-1f, dash: true);
            AssertDash(false, -1);
        }

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void AfterIt_TheSameDirectionIsTheNormalDash(string who)
        {
            Build(who);
            DashBackLeft();
            Assert.IsFalse(player.IsDodgingBack);
            Wait(settings.dodgeCooldown + 2f * Dt, -1f);
            Assert.AreEqual(-1, player.Facing, "still holding left: he has turned round into the run");
            Step(-1f, dash: true);
            AssertDash(false, -1);
        }

        // ------------------------------------------------------------------ attacking after it

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void AttackRightAfterIt_GoesTheWayHeFaced(string who)
        {
            Build(who);
            DashBackLeft();
            Step(-1f, attack: true); // the direction of the dash is still held
            AssertAttacking(1);
        }

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void TheWholeComboStaysThatWayWhileTheStickIsHeld(string who)
        {
            Build(who);
            DashBackLeft();
            Step(-1f, attack: true);
            AssertAttacking(1);
            string first = player.ComboRunner.ComboName;
            for (int guard = 0; player.ComboRunner.Current.Number == 1; guard++)
            {
                Assert.Less(guard, 200, $"no second hit after {first}");
                Step(-1f, attack: true);
            }
            Assert.AreEqual(1, player.Facing);
        }

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void LettingGoAndPressingAgain_TurnsTheNextHit(string who)
        {
            Build(who);
            DashBackLeft();
            Step(-1f, attack: true);
            AssertAttacking(1);
            Step(0f);
            for (int guard = 0; player.ComboRunner.Current.Number == 1; guard++)
            {
                Assert.Less(guard, 200, "no second hit");
                Step(-1f, attack: true);
            }
            Assert.AreEqual(-1, player.Facing);
        }

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void AttackLaterAfterIt_GoesWhereTheStickPoints(string who)
        {
            Build(who);
            DashBackLeft();
            Wait(0.25f, -1f);
            Step(-1f, attack: true);
            AssertAttacking(-1);
        }

        [TestCase(Forge)]
        [TestCase(Spark)]
        public void AttackAfterANormalDash_GoesWhereTheStickPoints(string who)
        {
            Build(who);
            RunRight();
            Step(1f, dash: true);
            AssertDash(false, 1);
            Wait(settings.dodgeDuration + Dt, 1f);
            Step(-1f, attack: true);
            AssertAttacking(-1);
        }
    }
}
