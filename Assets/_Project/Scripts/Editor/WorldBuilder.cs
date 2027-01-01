using System.Collections.Generic;
using System.IO;
using Metroidvania.Abilities;
using Metroidvania.Enemies;
using Metroidvania.Network;
using Metroidvania.Player;
using Metroidvania.UI;
using Metroidvania.World;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > World > Build Phase 6 World: makes the Persistent scene (players, camera, UI, network) and five
    /// connected grey-box rooms of Intake Yard. They form a ring:
    /// Breakout - Rest Stop (bench) - Loading Dock (Power Surge) - Lift Shaft - Sorting Hall (arena) - back to the Rest Stop.
    /// Persistent starts as a copy of NetworkTest, for its camera, HUD and network menu; no existing scene is changed.
    /// </summary>
    public static class WorldBuilder
    {
        const string SceneDir = "Assets/_Project/Scenes/";
        const string RoomDir = SceneDir + "Rooms/IntakeYard/";
        const string PersistentPath = SceneDir + "Persistent.unity";
        const string DataDir = "Assets/_Project/ScriptableObjects/World/";
        const string MapPath = DataDir + "SO_WorldMap.asset";
        const string BenchPath = "Assets/_Project/Prefabs/World/Bench.prefab";
        const string MapLayoutPath = "Assets/_Project/Art/UI/MapScreen/MapScreen.uxml";

        const int Ground = TestLevelBuilder.GroundLayer;
        const float WallWidth = 2f, CeilingHeight = 2f, FloorDepth = 3f; // all inside the room's own area
        const float DoorHeight = 3.5f;
        const float ArrivalDistance = 4f; // from the wall: far enough from the door to not walk back by accident

        static readonly Color DoorGreen = new(0.67f, 0.96f, 0.8f); // the same as the doors on the map. Orange would mean attack

        /// <summary>A door to another room, in the left or right wall. Y is the height of its floor.</summary>
        internal readonly struct Way
        {
            public readonly string Id, Target, TargetDoor;
            public readonly bool Right;
            public readonly float Y;

            public Way(string id, bool right, float y, string target, string targetDoor)
            {
                Id = id;
                Right = right;
                Y = y;
                Target = target;
                TargetDoor = targetDoor;
            }
        }

        [MenuItem("Tools/Metroidvania/World/Build Phase 6 World")]
        static void BuildFromMenu()
        {
            if (Application.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (File.Exists(PersistentPath) && !EditorUtility.DisplayDialog("Rebuild the Phase 6 world?",
                    "Persistent and the five Yard rooms are built again, including any hand edits in them.", "Rebuild", "Cancel"))
                return;
            Build();
        }

        internal static void Build()
        {
            MakeMap();
            BuildBreakout();
            BuildRestStop();
            BuildLoadingDock();
            BuildShaft();
            BuildSortingHall();
            SquadTestRoomBuilder.BuildRoom(); // behind the Rest Stop's upper-left door
            SaveIdTool.Run();
            BuildPersistent(); // last, so it is the one left open
            AssetDatabase.SaveAssets();
            Debug.Log("[WorldBuilder] Built Persistent and five rooms. Open Persistent and press Play.");
        }

        // ------------------------------------------------------------------ the rooms

        static void BuildBreakout()
        {
            Transform level = Shell("Yard_Breakout", 0f, 44f, 0f, 12f, new Vector2(5f, 0f), leash: 16f,
                new Way("right", true, 0f, "Yard_RestStop", "left"));
            Wall(level, "Step", 11f, 14f, 0f, 1.2f);
            Wall(level, "Ledge", 14f, 18f, 0f, 2.4f);
            OneWay(level, 21f, 25f, 2.2f);
            OneWay(level, 27f, 31f, 4.2f);
            Curb(level, 20f);
            Curb(level, 33f);
            EnemySetup.Place(Enemy("Walker"), new Vector3(27f, 0.05f, 0f));
            Save("Yard_Breakout");
        }

        internal static void BuildRestStop()
        {
            const float balcony = 5f;
            Transform level = Shell("Yard_RestStop", 60f, 88f, 0f, 12f, new Vector2(70f, 0f), leash: 16f,
                new Way("left", false, 0f, "Yard_Breakout", "right"),
                new Way("right", true, 0f, "Yard_LoadingDock", "left"),
                new Way("upper", true, balcony, "Yard_SortingHall", "left"),
                new Way("squad", false, SquadTestRoomBuilder.DoorY, "Yard_SquadTest", "right")); // testing: enemy squads
            EnemySetup.Place(BenchPrefab(), new Vector3(69f, 0f, 0f));

            // Up to the squad test door: a step, then a ledge (both one-way) along the left wall.
            OneWay(level, 62.5f, 65f, 2.2f);
            OneWay(level, 62f, 67.5f, SquadTestRoomBuilder.DoorY);

            // The way back from the arena. Seen early, opened later: the door wants Spark's Power Surge.
            OneWay(level, 71.5f, 74.5f, 1.8f);
            OneWay(level, 73.5f, 76f, 3.5f);
            Wall(level, "Balcony", 76f, 86f, balcony - 0.5f, balcony);
            Wall(level, "AboveAbilityDoor", 79f, 80f, balcony + 4f, 10f);
            GameObject door = EnemySetup.Place(GateSetup.Get(GateSetup.AbilityDoor), new Vector3(79.5f, balcony, 0f));
            SetAbility(door.GetComponent<AbilityDoor>(), "requiredAbility");
            Save("Yard_RestStop");
        }

        static void BuildLoadingDock()
        {
            Transform level = Shell("Yard_LoadingDock", 104f, 144f, 0f, 12f, new Vector2(110f, 0f), leash: 16f,
                new Way("left", false, 0f, "Yard_RestStop", "right"),
                new Way("right", true, 0f, "Yard_Shaft", "lower"));
            Curb(level, 113f);
            EnemySetup.Place(Enemy("Walker"), new Vector3(118f, 0.05f, 0f));
            Wall(level, "CrateLow", 122f, 124f, 0f, 1.2f);
            Wall(level, "CrateHigh", 124f, 129f, 0f, 2.4f);
            EnemySetup.Place(Enemy("Walker"), new Vector3(133f, 0.05f, 0f));
            Curb(level, 136.5f);
            EnemySetup.Place(DroneSetup.GetOrBuildPrefab(), new Vector3(120f, 4.5f, 0f));

            // Placeholder: in Phase 8 Spark gets it from the Foreman Unit, this zone's side boss.
            GameObject shrine = EnemySetup.Place(GateSetup.Get(GateSetup.AbilityShrine), new Vector3(126.5f, 2.4f, 0f));
            SetAbility(shrine.GetComponent<AbilityShrine>(), "ability");
            Save("Yard_LoadingDock");
        }

        static void BuildShaft()
        {
            const float upper = 20f;
            Transform level = Shell("Yard_Shaft", 160f, 182f, 0f, 32f, new Vector2(166f, 0f), leash: 16f,
                new Way("lower", false, 0f, "Yard_LoadingDock", "right"),
                new Way("upper", false, upper, "Yard_SortingHall", "right"));
            (float left, float right, float top)[] steps =
            {
                (171f, 175f, 2f), (165f, 169f, 4f), (171f, 175f, 6f), (165f, 169f, 8f), (171f, 175f, 10f),
                (165f, 169f, 12f), (171f, 175f, 14f), (176f, 180f, 16f), (171f, 175f, 18f), (170f, 173.5f, upper), (176f, 180f, upper),
            };
            foreach ((float left, float right, float top) in steps)
                OneWay(level, left, right, top);
            EnemySetup.Place(DroneSetup.GetOrBuildPrefab(), new Vector3(178f, 9f, 0f));

            // At the top: power the socket across the gap and the door stays open for good.
            Wall(level, "UpperFloor", 162f, 170f, upper - 0.6f, upper);
            Wall(level, "AbovePoweredDoor", 169f, 170f, upper + 4f, 30f);
            GameObject node = EnemySetup.Place(GateSetup.Get(GateSetup.PowerNode), new Vector3(178f, upper, 0f));
            EnemySetup.Edit(node.GetComponent<PowerNode>(), so => so.FindProperty("mode").enumValueIndex = (int)PowerNode.PowerMode.Latch);
            GameObject door = EnemySetup.Place(GateSetup.Get(GateSetup.PoweredDoor), new Vector3(169.5f, upper, 0f));
            door.transform.SetParent(level, true);
            door.GetComponentInChildren<Renderer>().sharedMaterial = Phase5SceneBuilder.DoorMaterial(); // the prefab's is orange
            EnemySetup.Edit(door.GetComponent<PoweredDoor>(), so =>
            {
                so.FindProperty("sources").arraySize = 1;
                so.FindProperty("sources").GetArrayElementAtIndex(0).objectReferenceValue = node.GetComponent<PowerNode>();
            });
            Save("Yard_Shaft");
        }

        static void BuildSortingHall()
        {
            const float floor = 20f, inner = 112f, outer = 136f; // the fight is between these two
            Transform level = Shell("Yard_SortingHall", 104f, 144f, floor, 32f, new Vector2(138f, floor), leash: 0f, // locked in together anyway
                new Way("right", true, floor, "Yard_Shaft", "upper"),
                new Way("left", false, floor, "Yard_RestStop", "upper"));
            SlidingDoor entrance = Phase5SceneBuilder.Door(level, "Entrance", outer + 0.5f, floor, 30f);
            SlidingDoor exit = Phase5SceneBuilder.Door(level, "Exit", inner - 0.5f, floor, 30f);
            OneWay(level, 117f, 120f, floor + 1.7f);
            OneWay(level, 128f, 131f, floor + 1.7f);

            var arena = new GameObject("SortingHallArena");
            Transform Point(string name, float x, float y)
            {
                Transform t = new GameObject(name).transform;
                t.SetParent(arena.transform, false);
                t.position = new Vector3(x, floor + y, 0f);
                return t;
            }
            Transform farLeft = Point("FarLeft", 113.5f, 0.05f), left = Point("Left", 116f, 0.05f), middle = Point("Middle", 124f, 0.05f);
            Transform airLeft = Point("AirLeft", 118f, 3.8f), airMiddle = Point("AirMiddle", 124f, 4.2f);
            GameObject walker = Enemy("Walker"), drone = DroneSetup.GetOrBuildPrefab();
            Phase5SceneBuilder.SetUpArena(arena, entrance, exit,
                startArea: new Bounds(new Vector3((inner + outer) * 0.5f, floor + 5f, 0f), new Vector3(outer - inner - 4f, 10f, 4f)),
                room: new Bounds(new Vector3((inner + outer) * 0.5f, floor + 5f, 0f), new Vector3(outer - inner, 10f, 4f)),
                new[] { (walker, left), (walker, middle), (drone, airLeft) },
                new[] { (Phase5EnemySetup.Enforcer(), left), (Phase5EnemySetup.FurnaceWorker(), farLeft), (walker, middle), (drone, airMiddle) });
            Save("Yard_SortingHall");
        }

        // ------------------------------------------------------------------ what every room has

        /// <summary>
        /// A new room scene: floor, ceiling, back wall, side walls with their doors, camera bounds and start point.
        /// All of it stays inside left..right and floor - 3 .. top.
        /// </summary>
        internal static Transform Shell(string sceneName, float left, float right, float floor, float top, Vector2 start, float leash, params Way[] ways)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var level = new GameObject("Level").transform;
            float bottom = floor - FloorDepth, ceiling = top - CeilingHeight;
            TestLevelBuilder.Box(level, "Floor", left, right, bottom, floor, EnemyTestSceneBuilder.Greybox("Floor"), Ground);
            Wall(level, "Ceiling", left, right, ceiling, top);
            TestLevelBuilder.Box(level, "BackWall", left, right, bottom, top, EnemyTestSceneBuilder.Greybox("Background"), 0,
                depth: 0.5f, zCenter: TestLevelBuilder.Depth * 0.5f + 0.25f, collider: false);
            SideWall(level, "LeftWall", left, left + WallWidth, floor, ceiling, System.Array.FindAll(ways, w => !w.Right));
            SideWall(level, "RightWall", right - WallWidth, right, floor, ceiling, System.Array.FindAll(ways, w => w.Right));
            foreach (Way way in ways)
                MakeDoor(level, way, way.Right ? right : left);

            var room = new GameObject("Room");
            var bounds = new GameObject(SideCameraSetup.BoundsName) { layer = 2 }; // Ignore Raycast: only the camera uses it
            bounds.transform.SetParent(room.transform, false);
            bounds.transform.position = new Vector3((left + right) * 0.5f, (bottom + top) * 0.5f, 0f);
            var box = bounds.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = new Vector2(right - left - 2f * SaveIdTool.BoundsInset, top - bottom - 2f * SaveIdTool.BoundsInset);
            var startPoint = new GameObject("StartPoint").transform;
            startPoint.SetParent(room.transform, false);
            startPoint.position = start;
            EnemySetup.Edit(room.AddComponent<Room>(), so =>
            {
                so.FindProperty("definition").objectReferenceValue = Definition(sceneName);
                so.FindProperty("cameraBounds").objectReferenceValue = box;
                so.FindProperty("startPoint").objectReferenceValue = startPoint;
                so.FindProperty("leashDistance").floatValue = leash;
            });
            return level;
        }

        static void SideWall(Transform level, string name, float left, float right, float floor, float ceiling, Way[] ways)
        {
            System.Array.Sort(ways, (a, b) => a.Y.CompareTo(b.Y));
            float from = floor;
            foreach (Way way in ways)
            {
                if (way.Y > from)
                    Wall(level, $"{name}_Below_{way.Id}", left, right, from, way.Y);
                from = way.Y + DoorHeight;
            }
            Wall(level, name, left, right, from, ceiling);
        }

        /// <summary>A dark doorway in the wall, with a light over it. Its far end is closed, so nobody can leave the room.</summary>
        static void MakeDoor(Transform level, Way way, float outerX)
        {
            float inward = way.Right ? -1f : 1f;
            void Strip(string name, float from, float to, float bottom, float top, Material material, int layer, float depth, float z, bool solid)
            {
                float a = outerX + inward * from, b = outerX + inward * to;
                TestLevelBuilder.Box(level, $"Door_{way.Id}_{name}", Mathf.Min(a, b), Mathf.Max(a, b), way.Y + bottom, way.Y + top, material, layer, depth, z, solid);
            }
            Strip("End", 0f, 0.3f, 0f, DoorHeight, EnemyTestSceneBuilder.Greybox("Wall"), Ground, TestLevelBuilder.Depth, 0f, true);
            Strip("Dark", 0.3f, 1.3f, 0f, DoorHeight, EnemySetup.UnlitMaterial("M_Doorway", new Color(0.02f, 0.03f, 0.04f)), 0, 5.8f, 0f, false);
            // On the side of the wall that faces the room: that side is what the camera sees.
            Strip("Light", WallWidth, WallWidth + 0.06f, DoorHeight, DoorHeight + 0.2f, EnemySetup.UnlitMaterial("M_DoorLight", DoorGreen), 0,
                TestLevelBuilder.Depth, 0f, false);

            var go = new GameObject($"Door_{way.Id}");
            go.transform.SetParent(level, false);
            go.transform.position = new Vector3(outerX + inward * 0.9f, way.Y + DoorHeight * 0.5f, 0f);
            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(1.2f, DoorHeight, TestLevelBuilder.Depth);
            var arrival = new GameObject("Arrival").transform;
            arrival.SetParent(go.transform, false);
            arrival.position = new Vector3(outerX + inward * (WallWidth + ArrivalDistance), way.Y, 0f);
            EnemySetup.Edit(go.AddComponent<RoomDoor>(), so =>
            {
                so.FindProperty("id").stringValue = way.Id;
                so.FindProperty("target").objectReferenceValue = Definition(way.Target);
                so.FindProperty("targetDoor").stringValue = way.TargetDoor;
                so.FindProperty("arrival").objectReferenceValue = arrival;
            });
        }

        internal static void Save(string sceneName)
        {
            Directory.CreateDirectory(RoomDir);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), $"{RoomDir}{sceneName}.unity");
        }

        internal static void Wall(Transform level, string name, float left, float right, float bottom, float top) =>
            TestLevelBuilder.Box(level, name, left, right, bottom, top, EnemyTestSceneBuilder.Greybox("Wall"), Ground);

        /// <summary>Low: walking enemies turn around here, players hop over it.</summary>
        internal static void Curb(Transform level, float x) => Wall(level, $"Curb_{x:0}", x, x + 0.5f, 0f, 0.7f);

        internal static void OneWay(Transform level, float left, float right, float top) =>
            TestLevelBuilder.Box(level, $"OneWay_{left:0}_{top:0}", left, right, top - 0.3f, top, EnemyTestSceneBuilder.Greybox("Wall"),
                TestLevelBuilder.OneWayPlatformLayer, depth: 2f);

        internal static GameObject Enemy(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{EnemySetup.EnemyDir}/{name}.prefab");

        static void SetAbility(Object gate, string field) => EnemySetup.Edit(gate, so => so.FindProperty(field).objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<AbilityDefinition>("Assets/_Project/ScriptableObjects/Abilities/SO_Ability_PowerSurge.asset"));

        /// <summary>The bench. An existing prefab is kept, so edits to it aren't lost.</summary>
        static GameObject BenchPrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(BenchPath);
            if (existing != null)
                return existing;
            var root = new GameObject("Bench");
            try
            {
                Material steel = TestPlayerSetup.GetOrCreateMaterial("M_Bench", new Color(0.34f, 0.42f, 0.48f));
                EnemySetup.Primitive(PrimitiveType.Cube, "Seat", root.transform, new Vector3(0f, 0.5f, 0.6f), new Vector3(2.2f, 0.15f, 0.7f), steel);
                EnemySetup.Primitive(PrimitiveType.Cube, "Back", root.transform, new Vector3(0f, 1f, 0.95f), new Vector3(2.2f, 0.6f, 0.1f), steel);
                EnemySetup.Primitive(PrimitiveType.Cube, "LegLeft", root.transform, new Vector3(-0.9f, 0.22f, 0.6f), new Vector3(0.12f, 0.44f, 0.6f), steel);
                EnemySetup.Primitive(PrimitiveType.Cube, "LegRight", root.transform, new Vector3(0.9f, 0.22f, 0.6f), new Vector3(0.12f, 0.44f, 0.6f), steel);
                EnemySetup.Primitive(PrimitiveType.Cube, "LampPost", root.transform, new Vector3(1.4f, 1.3f, 0.8f), new Vector3(0.1f, 2.6f, 0.1f), steel);
                Renderer lamp = EnemySetup.Primitive(PrimitiveType.Sphere, "Lamp", root.transform, new Vector3(1.4f, 2.75f, 0.8f), Vector3.one * 0.45f,
                    EnemySetup.UnlitMaterial("M_BenchLamp", Color.white));
                var area = root.AddComponent<BoxCollider>();
                area.isTrigger = true;
                area.center = new Vector3(0f, 1f, 0f);
                area.size = new Vector3(2.6f, 2f, 4f);
                EnemySetup.Edit(root.AddComponent<Bench>(), so =>
                {
                    so.FindProperty("lamp").objectReferenceValue = lamp;
                    so.FindProperty("restClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>($"{EnemySetup.SfxDir}/sfx_unlock.wav");
                });
                Directory.CreateDirectory(Path.GetDirectoryName(BenchPath));
                return PrefabUtility.SaveAsPrefabAsset(root, BenchPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------------ the map

        static RoomDefinition Definition(string sceneName) => AssetDatabase.LoadAssetAtPath<RoomDefinition>($"{DataDir}SO_Room_{sceneName}.asset");

        internal static void MakeMap()
        {
            (string scene, string shown)[] yard =
            {
                ("Yard_Breakout", "Breakout"), ("Yard_RestStop", "Rest Stop"), ("Yard_LoadingDock", "Loading Dock"),
                ("Yard_Shaft", "Lift Shaft"), ("Yard_SortingHall", "Sorting Hall"), ("Yard_SquadTest", "Squad Test"),
            };
            Directory.CreateDirectory(DataDir);
            foreach ((string scene, string shown) in yard)
            {
                if (Definition(scene) != null)
                    continue;
                var room = ScriptableObject.CreateInstance<RoomDefinition>();
                EnemySetup.Edit(room, so =>
                {
                    so.FindProperty("sceneName").stringValue = scene;
                    so.FindProperty("displayName").stringValue = shown;
                    so.FindProperty("zone").stringValue = "Intake Yard";
                });
                AssetDatabase.CreateAsset(room, $"{DataDir}SO_Room_{scene}.asset");
            }

            var map = AssetDatabase.LoadAssetAtPath<WorldMap>(MapPath);
            if (map == null)
            {
                map = ScriptableObject.CreateInstance<WorldMap>();
                AssetDatabase.CreateAsset(map, MapPath);
            }
            EnemySetup.Edit(map, so =>
            {
                so.FindProperty("startRoom").objectReferenceValue = Definition(yard[0].scene);
                SerializedProperty rooms = so.FindProperty("rooms");
                foreach ((string scene, _) in yard)
                    if (map.IndexOf(Definition(scene)) < 0) // rooms added by hand stay
                    {
                        rooms.arraySize++;
                        rooms.GetArrayElementAtIndex(rooms.arraySize - 1).objectReferenceValue = Definition(scene);
                    }
            });
        }

        // ------------------------------------------------------------------ the Persistent scene

        static void BuildPersistent()
        {
            var source = EditorSceneManager.OpenScene(SceneDir + "Test/NetworkTest.unity", OpenSceneMode.Single);
            EditorSceneManager.SaveScene(source, PersistentPath, saveAsCopy: true); // NetworkTest itself stays as it is
            var scene = EditorSceneManager.OpenScene(PersistentPath, OpenSceneMode.Single);
            EnemyTestSceneBuilder.ClearLevel();
            foreach (string name in new[] { "PlayerSpawn", SideCameraSetup.BoundsName })
                Object.DestroyImmediate(GameObject.Find(name)); // every room has its own

            CinemachineCamera camera = SideCameraSetup.Apply(); // the current lens and distance; NetworkTest still has the old, far one
            camera.GetComponent<CinemachineConfiner2D>().BoundingShape2D = null;
            camera.gameObject.AddComponent<RoomCamera>();
            Camera.main.clearFlags = CameraClearFlags.SolidColor;
            Camera.main.backgroundColor = new Color(0.05f, 0.06f, 0.08f); // behind the title

            var world = new GameObject("World");
            EnemySetup.Edit(world.AddComponent<RoomManager>(), so =>
            {
                so.FindProperty("map").objectReferenceValue = AssetDatabase.LoadAssetAtPath<WorldMap>(MapPath);
                so.FindProperty("followCamera").objectReferenceValue = camera;
                SerializedProperty characters = so.FindProperty("soloCharacters");
                characters.arraySize = 2;
                characters.GetArrayElementAtIndex(0).objectReferenceValue = Character("Forge");
                characters.GetArrayElementAtIndex(1).objectReferenceValue = Character("Spark");
            });
            world.AddComponent<PlayerLeash>();

            NetworkSetup.AddWorldState();
            Object.FindFirstObjectByType<NetworkAbilityUnlocks>().gameObject.AddComponent<NetworkRooms>();

            var mapScreen = new GameObject("MapScreen");
            var document = mapScreen.AddComponent<UIDocument>();
            document.panelSettings = NetworkSetup.GetOrCreatePanelSettings();
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(MapLayoutPath);
            document.sortingOrder = -0.5f; // over the HUD (-1), under the menus (0)
            mapScreen.AddComponent<MapScreen>();

            var sessions = Object.FindFirstObjectByType<SessionService>();
            EnemySetup.Edit(Object.FindFirstObjectByType<NetworkMenu>().gameObject.AddComponent<WorldMenu>(),
                so => so.FindProperty("sessions").objectReferenceValue = sessions);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            PutFirstInBuildSettings(PersistentPath);

            // Once more, now that it is in the Build Settings: that is when its network objects get their ids.
            scene = EditorSceneManager.OpenScene(PersistentPath, OpenSceneMode.Single);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        static PlayerController Character(string name) =>
            AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Player/{name}.prefab").GetComponent<PlayerController>();

        /// <summary>A built game starts with the first scene in the list.</summary>
        static void PutFirstInBuildSettings(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == path);
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
