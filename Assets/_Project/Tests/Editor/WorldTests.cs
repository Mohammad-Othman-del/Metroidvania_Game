using System.Collections.Generic;
using System.IO;
using System.Linq;
using Metroidvania.Abilities;
using Metroidvania.EditorTools;
using Metroidvania.UI;
using Metroidvania.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.Tests
{
    /// <summary>
    /// Window > General > Test Runner > EditMode > Run All.
    /// The rules of Phase 6 on their own, without Play mode: the save file, what the world remembers, the leash, the shared
    /// camera and the map. The save tests use a file in the temp folder, never the real save.
    /// </summary>
    public class WorldTests
    {
        const string MapPath = "Assets/_Project/ScriptableObjects/World/SO_WorldMap.asset";

        string realPath, folder;
        bool hadUnlocks;

        [SetUp]
        public void SetUp()
        {
            realPath = SaveFile.FilePath;
            folder = Path.Combine(Path.GetTempPath(), "MetroidvaniaTests_" + System.Guid.NewGuid().ToString("N"));
            SaveFile.FilePath = Path.Combine(folder, "save.json");
            hadUnlocks = Object.FindFirstObjectByType<AbilityUnlocks>() != null;
            WorldProgress.Load(null);
        }

        [TearDown]
        public void TearDown()
        {
            SaveFile.FilePath = realPath;
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
            WorldProgress.Load(null);
            if (!hadUnlocks)
                Object.DestroyImmediate(AbilityUnlocks.Instance.gameObject);
        }

        // ------------------------------------------------------------------ the save file

        [Test]
        public void NoFileMeansNoSave()
        {
            Assert.IsFalse(SaveFile.Exists);
            Assert.IsNull(SaveFile.Read());
        }

        [Test]
        public void EverythingInTheSaveComesBack()
        {
            var save = new SaveData
            {
                zone = "Intake Yard", room = "Yard_RestStop", bench = "Yard_RestStop/Bench", scrap = 42,
                forgeAbilities = { "overdrive_slam" }, sparkAbilities = { "power_surge", "magnet_pull" },
                done = { "Yard_Shaft/PowerNode" }, rooms = { "Yard_Breakout", "Yard_RestStop" },
            };
            Assert.IsTrue(SaveFile.Write(save));
            SaveData read = SaveFile.Read();
            Assert.AreEqual(JsonUtility.ToJson(save), JsonUtility.ToJson(read));
            Assert.AreEqual(42, read.scrap);
            CollectionAssert.AreEqual(new[] { "power_surge", "magnet_pull" }, read.sparkAbilities);
        }

        [Test]
        public void SavingAgainReplacesTheOldSave()
        {
            SaveFile.Write(new SaveData { room = "A", scrap = 1 });
            SaveFile.Write(new SaveData { room = "B", scrap = 2 });
            Assert.AreEqual("B", SaveFile.Read().room);
            Assert.AreEqual(1, Directory.GetFiles(folder).Length, "no half-written file is left behind");
        }

        [TestCase("this is not JSON")]
        [TestCase("{}")]
        [TestCase("")]
        public void ABrokenSaveIsKeptAsideAndTheGameStartsNew(string text)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(SaveFile.FilePath, text);
            Assert.IsNull(SaveFile.Read());
            Assert.IsFalse(SaveFile.Exists);
            Assert.AreEqual(text, File.ReadAllText(SaveFile.FilePath + ".broken"));
        }

        [Test]
        public void DeletingTheSaveStartsOver()
        {
            SaveFile.Write(new SaveData { room = "A" });
            Assert.IsTrue(SaveFile.Delete());
            Assert.IsFalse(SaveFile.Exists);
        }

        // ------------------------------------------------------------------ what the world remembers

        [Test]
        public void TheWorldGoesIntoTheSaveAndComesBackOut()
        {
            AbilityUnlocks.Instance.Restore(new[] { (CharacterSlot.Spark, "power_surge"), (CharacterSlot.Forge, "overdrive_slam") });
            WorldProgress.MarkFound("Yard_Breakout");
            WorldProgress.MarkFound("Yard_RestStop");
            WorldProgress.MarkDone("Yard_Shaft/PowerNode");
            WorldProgress.SetBench("Yard_RestStop", "Yard_RestStop/Bench");
            SaveData save = WorldProgress.ToSave("Intake Yard");

            WorldProgress.Load(null);
            Assert.IsFalse(WorldProgress.IsDone("Yard_Shaft/PowerNode"));
            Assert.AreEqual(0, WorldProgress.Found.Count);

            WorldProgress.Load(save);
            Assert.IsTrue(WorldProgress.IsDone("Yard_Shaft/PowerNode"));
            CollectionAssert.AreEqual(new[] { "Yard_Breakout", "Yard_RestStop" }, WorldProgress.Found);
            Assert.AreEqual("Yard_RestStop", WorldProgress.BenchRoom);
            Assert.AreEqual("Yard_RestStop/Bench", WorldProgress.Bench);
            CollectionAssert.AreEquivalent(new[] { (CharacterSlot.Forge, "overdrive_slam"), (CharacterSlot.Spark, "power_surge") },
                WorldProgress.AbilitiesOf(save));
        }

        [Test]
        public void ARoomIsFoundOnlyOnce()
        {
            int told = 0;
            void Count() => told++;
            WorldProgress.FoundChanged += Count;
            try
            {
                WorldProgress.MarkFound("A");
                WorldProgress.MarkFound("A");
            }
            finally
            {
                WorldProgress.FoundChanged -= Count;
            }
            Assert.AreEqual(1, WorldProgress.Found.Count);
            Assert.AreEqual(1, told);
        }

        [Test]
        public void TwoObjectsNeverGetTheSameId()
        {
            var used = new HashSet<string>();
            for (int i = 0; i < 3; i++)
                Assert.IsTrue(used.Add(SaveIdTool.UniqueId("Yard_Shaft", "Power Node", used)));
            CollectionAssert.AreEquivalent(new[] { "Yard_Shaft/Power_Node", "Yard_Shaft/Power_Node_2", "Yard_Shaft/Power_Node_3" }, used);
        }

        // ------------------------------------------------------------------ the leash and the camera

        [Test]
        public void TheLeashCountsHeightDouble()
        {
            Assert.AreEqual(1f, PlayerLeash.Stretch(Vector2.zero, new Vector2(16f, 0f), 16f), 0.001f);
            Assert.AreEqual(1f, PlayerLeash.Stretch(Vector2.zero, new Vector2(0f, 8f), 16f), 0.001f);
            Assert.Less(PlayerLeash.Stretch(Vector2.zero, new Vector2(15f, 5f), 16f), 1f);
        }

        [Test]
        public void TheOneWhoStayedIsPulled()
        {
            Vector2 together = new(10f, 0f);
            Assert.IsTrue(PlayerLeash.IsFirstBehind(new Vector2(11f, 0f), new Vector2(28f, 0f), together));
            Assert.IsFalse(PlayerLeash.IsFirstBehind(new Vector2(-8f, 0f), new Vector2(9f, 0f), together), "walking left counts as ahead too");
        }

        [Test]
        public void TheSharedCameraShowsBothPlayers()
        {
            const float wide = 16f / 9f;
            Assert.AreEqual(9f, RoomCamera.ViewFor(new Vector2(11f, 0f), 2.5f, wide), 0.001f, "11 m apart + 2 x 2.5 m margin = 16 m wide");
            Assert.AreEqual(10f, RoomCamera.ViewFor(new Vector2(0f, -5f), 2.5f, wide), 0.001f, "5 m above each other + margins");
        }

        // ------------------------------------------------------------------ the map

        [Test]
        public void TheTitleSaysWhatIsSaved()
        {
            StringAssert.Contains("No saved game", WorldMenu.Describe(null, null));
            var save = new SaveData { room = "Yard_RestStop", scrap = 7, rooms = { "Yard_RestStop" } };
            Assert.AreEqual("Saved game: Rest Stop, 1 room found, 7 scrap", WorldMenu.Describe(save, Map()));
        }

        [Test]
        public void EveryRoomIsInTheBuildAndRoomsDontOverlap()
        {
            WorldMap map = Map();
            string[] built = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => Path.GetFileNameWithoutExtension(s.path)).ToArray();
            Assert.GreaterOrEqual(map.Rooms.Length, 5);
            CollectionAssert.Contains(map.Rooms, map.StartRoom);
            CollectionAssert.Contains(built, "Persistent");
            for (int i = 0; i < map.Rooms.Length; i++)
            {
                CollectionAssert.Contains(built, map.Rooms[i].SceneName);
                for (int k = i + 1; k < map.Rooms.Length; k++)
                    Assert.IsFalse(map.Rooms[i].Area.Overlaps(map.Rooms[k].Area), $"{map.Rooms[i].name} and {map.Rooms[k].name}");
            }
            Rect all = MapScreen.Around(map.Rooms);
            Assert.IsTrue(map.Rooms.All(r => all.Contains(r.Area.center)));
        }

        static WorldMap Map()
        {
            var map = AssetDatabase.LoadAssetAtPath<WorldMap>(MapPath);
            Assert.IsNotNull(map, "Run Tools > Metroidvania > World > Build Phase 6 World first.");
            return map;
        }
    }
}
