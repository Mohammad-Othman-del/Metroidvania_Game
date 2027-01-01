using System.Collections.Generic;
using System.IO;
using Metroidvania.Network;
using Metroidvania.World;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Combat > Build Phase 5 Scenes: makes four new test scenes, each as one-player and two-player
    /// version. EnemyHall: the later Phase 5 enemies one after the other, each on its own piece of floor. CombatArena: a room
    /// that locks and sends four waves of mixed enemies, the last one with ten. They start as copies of MovementTest and
    /// NetworkTest (like the enemy test scenes); no existing scene is changed. Missing enemy prefabs are built first.
    /// </summary>
    public static class Phase5SceneBuilder
    {
        const string SceneDir = "Assets/_Project/Scenes/Test/";
        const int Ground = TestLevelBuilder.GroundLayer;
        const float Top = 20f; // tall enough for the camera's view to fit inside its bounds

        [MenuItem("Tools/Metroidvania/Combat/Build Phase 5 Scenes")]
        static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (File.Exists(SceneDir + "CombatArena.unity") && !EditorUtility.DisplayDialog("Rebuild the Phase 5 scenes?",
                    "EnemyHall, CombatArena and their network versions are built again, including any hand edits in them.", "Rebuild", "Cancel"))
                return;
            Build();
        }

        internal static void Build()
        {
            EnemySetup.AddWalkerWarning();
            Phase5EnemySetup.AddWalkerChipLight();
            Phase5EnemySetup.SetupScrap();

            // The network versions first; the arena for one player last, so it is the one left open.
            bool ok = BuildNetworked("NetworkEnemyHall", BuildHall) & BuildNetworked("NetworkCombatArena", BuildArena)
                & EnemyTestSceneBuilder.BuildFrom("MovementTest", "EnemyHall", network: false, BuildHall)
                & EnemyTestSceneBuilder.BuildFrom("MovementTest", "CombatArena", network: false, BuildArena);
            AssetDatabase.SaveAssets();
            if (ok)
                Debug.Log("[Phase5SceneBuilder] Built EnemyHall, CombatArena, NetworkEnemyHall and NetworkCombatArena.");
        }

        static bool BuildNetworked(string target, System.Action level)
        {
            if (!EnemyTestSceneBuilder.BuildFrom("NetworkTest", target, network: true, level))
                return false;
            NetworkSetup.AddToBuildSettings($"{SceneDir}{target}.unity");
            EnemyTestSceneBuilder.GiveNetworkIds(target);
            return true;
        }

        // ------------------------------------------------------------------ one enemy after the other

        static void BuildHall()
        {
            const float end = 112f;
            Transform level = Shell(end);
            // Low curbs keep the walking enemies in their own part; players hop them.
            Curb(level, 10f, 0.7f);
            Curb(level, 23f, 0.7f);
            Curb(level, 29f, 1.4f); // higher: what the Hauler runs into
            Curb(level, 48f, 1.4f);
            Curb(level, 54f, 0.7f);
            Curb(level, 68f, 0.7f);
            Rail(level, 74f, 90f, 6.5f);
            Wall(level, "TurretCeiling", 97f, 107f, 4.2f, 5.2f); // low enough to hit the turret with a jump attack
            EnemyTestSceneBuilder.PlacePlayers(new Vector3(3f, 0f, 0f));

            EnemySetup.Place(Phase5EnemySetup.FurnaceWorker(), new Vector3(17f, 0.05f, 0f));
            EnemySetup.Place(Phase5EnemySetup.Hauler(), new Vector3(42f, 0.05f, 0f));
            EnemySetup.Place(Phase5EnemySetup.Enforcer(), new Vector3(63f, 0.05f, 0f));
            EnemySetup.Edit(EnemySetup.Place(Phase5EnemySetup.CargoClaw(), new Vector3(82f, 6f, 0f)).GetComponent<Enemies.CargoClaw>(),
                so => so.FindProperty("railLength").floatValue = 14f);
            EnemySetup.Place(Phase5EnemySetup.FlameTurret(), new Vector3(102f, 4.2f, 0f));
        }

        // ------------------------------------------------------------------ the arena

        const float RoomLeft = 12f, RoomRight = 44f; // between the doors

        static void BuildArena()
        {
            const float end = 54f, middle = (RoomLeft + RoomRight) * 0.5f;
            Transform level = Shell(end);
            SlidingDoor entrance = Door(level, "Entrance", RoomLeft - 0.5f), exit = Door(level, "Exit", RoomRight + 0.5f);
            Wall(level, "LeftBeam", 15f, 19f, 4.2f, 5f); // the turrets hang here, low enough for a jump attack
            Wall(level, "RightBeam", 37f, 41f, 4.2f, 5f);
            Material wall = EnemyTestSceneBuilder.Greybox("Wall");
            TestLevelBuilder.Box(level, "LeftPlatform", 21f, 24f, 1.4f, 1.7f, wall, TestLevelBuilder.OneWayPlatformLayer, depth: 2f);
            TestLevelBuilder.Box(level, "RightPlatform", 32f, 35f, 1.4f, 1.7f, wall, TestLevelBuilder.OneWayPlatformLayer, depth: 2f);
            Rail(level, 20.5f, 35.5f, 7f);
            EnemyTestSceneBuilder.PlacePlayers(new Vector3(3f, 0f, 0f));

            var root = new GameObject("CombatArena");
            var points = new Dictionary<string, Transform>();
            Transform Point(string name, float x, float y)
            {
                if (points.TryGetValue(name, out Transform known))
                    return known;
                Transform t = new GameObject(name).transform;
                t.SetParent(root.transform, false);
                t.position = new Vector3(x, y, 0f);
                return points[name] = t;
            }
            Transform farRight = Point("FarRight", 41.5f, 0.05f), right = Point("Right", 38f, 0.05f), farLeft = Point("FarLeft", 14.5f, 0.05f);
            Transform nearRight = Point("NearRight", 34.5f, 0.05f), nearLeft = Point("NearLeft", 17.5f, 0.05f);
            Transform airLeft = Point("AirLeft", 22f, 3.8f), airRight = Point("AirRight", 34f, 3.8f);
            Transform beamLeft = Point("BeamLeft", 17f, 4.2f), beamRight = Point("BeamRight", 39f, 4.2f), rail = Point("Rail", middle, 6.5f);

            GameObject walker = AssetDatabase.LoadAssetAtPath<GameObject>(EnemySetup.EnemyDir + "/Walker.prefab");
            GameObject drone = DroneSetup.GetOrBuildPrefab(), sentry = TurretSetup.GetOrBuildPrefab();
            GameObject hauler = Phase5EnemySetup.Hauler(), enforcer = Phase5EnemySetup.Enforcer(), claw = Phase5EnemySetup.CargoClaw();
            GameObject furnace = Phase5EnemySetup.FurnaceWorker(), flame = Phase5EnemySetup.FlameTurret();
            var waves = new (GameObject enemy, Transform point)[][]
            {
                new[] { (walker, right), (walker, farRight), (drone, airRight) },
                new[] { (enforcer, right), (walker, farLeft), (walker, farRight), (sentry, beamRight) },
                new[] { (hauler, farRight), (furnace, farLeft), (furnace, nearRight), (drone, airLeft) },
                new[]
                {
                    (hauler, farRight), (enforcer, farLeft), (claw, rail), (flame, beamLeft), (sentry, beamRight),
                    (walker, right), (walker, nearLeft), (furnace, nearRight), (drone, airLeft), (drone, airRight),
                },
            };

            SetUpArena(root, entrance, exit, new Bounds(new Vector3(middle, 5f, 0f), new Vector3(RoomRight - RoomLeft - 10f, 14f, 4f)),
                new Bounds(new Vector3(middle, 9f, 0f), new Vector3(RoomRight - RoomLeft, 18f, 4f)), waves);
            if (Object.FindFirstObjectByType<NetworkManager>() != null)
            {
                root.AddComponent<NetworkObject>();
                root.AddComponent<NetworkGate>(); // the host runs the arena; this sends its state
            }
        }

        /// <summary>Adds the arena's script to an object. Each wave is a list of enemies and where they appear.</summary>
        internal static void SetUpArena(GameObject root, SlidingDoor entrance, SlidingDoor exit, Bounds startArea, Bounds room,
            params (GameObject enemy, Transform point)[][] waves)
        {
            EnemySetup.Edit(root.AddComponent<CombatArena>(), so =>
            {
                so.FindProperty("entrance").objectReferenceValue = entrance;
                so.FindProperty("exit").objectReferenceValue = exit;
                so.FindProperty("startArea").boundsValue = startArea;
                so.FindProperty("room").boundsValue = room;
                SerializedProperty list = so.FindProperty("waves");
                list.arraySize = waves.Length;
                for (int w = 0; w < waves.Length; w++)
                {
                    SerializedProperty enemies = list.GetArrayElementAtIndex(w).FindPropertyRelative("enemies");
                    enemies.arraySize = waves[w].Length;
                    for (int i = 0; i < waves[w].Length; i++)
                    {
                        enemies.GetArrayElementAtIndex(i).FindPropertyRelative("enemy").objectReferenceValue = waves[w][i].enemy;
                        enemies.GetArrayElementAtIndex(i).FindPropertyRelative("point").objectReferenceValue = waves[w][i].point;
                    }
                }
            });
        }

        // ------------------------------------------------------------------ pieces

        static Transform Shell(float end)
        {
            var level = new GameObject("Level").transform;
            TestLevelBuilder.Box(level, "Floor", -2f, end, -3f, 0f, EnemyTestSceneBuilder.Greybox("Floor"), Ground);
            Wall(level, "LeftWall", -2f, 0f, 0f, Top);
            Wall(level, "RightWall", end - 2f, end, 0f, Top);
            TestLevelBuilder.Box(level, "BackWall", -2f, end, -3f, Top, EnemyTestSceneBuilder.Greybox("Background"), 0,
                depth: 0.5f, zCenter: TestLevelBuilder.Depth * 0.5f + 0.25f, collider: false);
            return level;
        }

        static void Wall(Transform level, string name, float left, float right, float bottom, float top) =>
            TestLevelBuilder.Box(level, name, left, right, bottom, top, EnemyTestSceneBuilder.Greybox("Wall"), Ground);

        static void Curb(Transform level, float x, float height) => Wall(level, $"Curb_{x:0}", x, x + 0.5f, 0f, height);

        /// <summary>The beam a Cargo Claw rides under. Place the claw half a metre below it.</summary>
        static void Rail(Transform level, float left, float right, float bottom) =>
            TestLevelBuilder.Box(level, "ClawRail", left, right, bottom, bottom + 0.3f, EnemyTestSceneBuilder.Greybox("Wall"), Ground, depth: 0.6f);

        /// <summary>A 4 m door that slides up behind the wall above it.</summary>
        internal static SlidingDoor Door(Transform level, string name, float x, float floor = 0f, float top = Top)
        {
            Wall(level, name + "Wall", x - 0.5f, x + 0.5f, floor + 4f, top);
            Renderer door = EnemySetup.Primitive(PrimitiveType.Cube, name, level, new Vector3(x, floor + 2f, 0f), new Vector3(0.7f, 4f, 5.8f), DoorMaterial());
            door.gameObject.layer = Ground;
            door.gameObject.AddComponent<BoxCollider>();
            return door.gameObject.AddComponent<SlidingDoor>();
        }

        internal static Material DoorMaterial() => TestPlayerSetup.GetOrCreateMaterial("M_ArenaDoor", new Color(0.35f, 0.42f, 0.5f));
    }
}
