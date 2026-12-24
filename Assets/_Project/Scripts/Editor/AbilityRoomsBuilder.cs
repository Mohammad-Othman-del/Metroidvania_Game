using System.IO;
using Metroidvania.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Abilities > Build Ability Test Rooms: builds Scenes/Test/AbilityRooms, one
    /// grey-box room per ability (GDD Phase 4: "give each its own test room"), following the ability
    /// teaching recipe: Teach (the ability is the only way forward) → Test → Twist.
    /// Rooms are added here as each ability is built. Rebuilding replaces the scene.
    ///
    /// Room 1, Shield Brace: a low corridor full of steam blasting from the far end. Too low to jump,
    /// too long to dodge through: Forge braces and walks through. Past it, a walker to block (twist:
    /// its attacks only bounce off the front of the shield).
    ///
    /// Room 2, Wall Cling: a 10 m ledge reachable only through a shaft of marked (teal) walls. A tunnel runs
    /// under both walls so Forge can continue (online he can't Tab past).
    /// Spark climbs it by clinging and wall-jumping; Forge can't, which sets up later co-op puzzles.
    ///
    /// Room 3, Power Surge: a power node at the entrance and a powered door 14 m further on that stays
    /// open for 4 s. Spark shoots the node, then runs for the door; Forge alone can never open it.
    ///
    /// Room 4, Ground Slam: a raised walkway blocked by a floor-to-ceiling wall. The only way past is down:
    /// slam through the cracked slab into a tunnel that runs under the wall. A training dummy on the
    /// walkway is there to test the shockwave. Spark can't break the slab.
    ///
    /// Room 5, gate gallery (built from the Prefabs/Gates prefabs): a Forge door (needs Shield Brace),
    /// a slam plate that opens the next door, a Spark door (needs Power Surge), then a steam vent under a
    /// low ceiling. Doors latch open, so Tab to the other character to continue.
    ///
    /// Room 6, Air Dash: a 13 m gap between two raised platforms. A full jump plus the short air dodge
    /// falls short; a jump plus the Air Dash makes it. Falling in only costs a short climb back, which Forge
    /// uses to cross.
    ///
    /// Room 7, Heavy Throw: a 3.4 m wall Forge can't jump (2.8 m), with a crate in front of it: lift it (E),
    /// set it down by the wall (Down + E), stand on it and jump. Past the wall, a 6.5 m ledge that only a
    /// launched partner reaches (online: Forge presses E next to Spark).
    ///
    /// Room 8, Spike Throw: a 5 m ledge with a soft metal panel on its face. Spark throws the spike into the panel
    /// and uses it as a step; stuck low enough, it is a step Forge can climb too.
    ///
    /// Room 9, Cut Through: violet bars block the path (hold F: the slash wave cuts them). Past them, a chain holds a load over a
    /// plank and a dummy: cut it, the load breaks the plank, hits the dummy and lands as a step for Forge.
    ///
    /// Room 10, Furnace Charge: weak walls (dark brick) in walls up to the ceiling; R smashes through, the second one
    /// with a dummy right behind it. Room 11, Heat Shield: a 10 m heat zone under a low ceiling; F lets Forge walk
    /// through. Room 12, Charged Fists: a shielded dummy; only a shock punch (or a hit from behind) gets through.
    /// </summary>
    public static class AbilityRoomsBuilder
    {
        const string ScenePath = "Assets/_Project/Scenes/Test/AbilityRooms.unity";
        const string WalkerPrefabPath = "Assets/_Project/Prefabs/Enemies/Walker.prefab";
        const string DummyPrefabPath = "Assets/_Project/Prefabs/Enemies/TrainingDummy.prefab";
        const string BreakClipPath = "Assets/_Project/Audio/SFX/Placeholder/sfx_hit_heavy.wav";
        const int Ground = TestLevelBuilder.GroundLayer;
        const float RoomTop = 20f; // tall enough that the camera's 14 m view fits inside its bounds
        const float RoomsEnd = 540f; // right edge of the last room

        [MenuItem("Tools/Metroidvania/Abilities/Build Ability Test Rooms")]
        static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Rebuild ability rooms?",
                    $"{ScenePath} already exists. Rebuilding replaces it, including hand edits.", "Rebuild", "Cancel"))
                return;

            TestLevelBuilder.Mats mats = TestLevelBuilder.CreateMaterials();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var level = new GameObject("Level").transform;

            // Shell: floor and end walls.
            TestLevelBuilder.Box(level, "Floor", -2f, RoomsEnd + 2f, -3f, 0f, mats.Floor, Ground);
            TestLevelBuilder.Box(level, "LeftWall", -2f, 0f, 0f, RoomTop, mats.Wall, Ground);
            TestLevelBuilder.Box(level, "RightWall", RoomsEnd, RoomsEnd + 2f, 0f, RoomTop, mats.Wall, Ground);
            TestLevelBuilder.Box(level, "BackWall", -2f, RoomsEnd + 2f, -3f, RoomTop, mats.Background, 0,
                depth: 0.5f, zCenter: TestLevelBuilder.Depth * 0.5f + 0.25f, collider: false);

            var spawn = new GameObject("PlayerSpawn");
            spawn.transform.position = new Vector3(3f, 0f, 0f);

            BuildShieldBraceRoom(level, mats);
            BuildWallClingRoom(level, mats);
            BuildPowerSurgeRoom(level, mats);
            BuildGroundSlamRoom(level, mats);
            BuildGateGallery(level, mats);
            BuildAirDashRoom(level, mats);
            BuildHeavyThrowRoom(level, mats);
            BuildSpikeThrowRoom(level, mats);
            BuildCutThroughRoom(level, mats);
            BuildFurnaceChargeRoom(level, mats);
            BuildHeatShieldRoom(level, mats);
            BuildChargedFistsRoom(level, mats);

            // Shrines for the unlockable abilities, just before the rooms that teach them.
            PlaceShrine(level, "SO_Ability_PowerSurge", 98f);
            PlaceShrine(level, "SO_Ability_GroundSlam", 139f);
            PlaceShrine(level, "SO_Ability_AirDash", 247.5f);
            PlaceShrine(level, "SO_Ability_HeavyThrow", 297f);
            PlaceShrine(level, "SO_Ability_SpikeThrow", 343f);
            PlaceShrine(level, "SO_Ability_CutThrough", 383f);
            PlaceShrine(level, "SO_Ability_FurnaceCharge", 423f);
            PlaceShrine(level, "SO_Ability_HeatShield", 463f);
            PlaceShrine(level, "SO_Ability_ChargedFists", 503f);

            // Same setup as the other test scenes: camera, both characters, hit feedback, HUD and rules.
            EditorApplication.ExecuteMenuItem("Tools/Metroidvania/Setup Side Camera");
            EditorApplication.ExecuteMenuItem("Tools/Metroidvania/Place Forge and Spark");
            EditorApplication.ExecuteMenuItem("Tools/Metroidvania/Combat/Setup Hit Feedback");
            EditorApplication.ExecuteMenuItem("Tools/Metroidvania/Combat/Setup Player Life and HUD");

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[AbilityRoomsBuilder] Built {ScenePath}. Room 1: Shield Brace (x 20-56). Room 2: Wall Cling (x 64-96). Room 3: Power Surge (x 100-140). Room 4: Ground Slam (x 140-184). Room 5: gates (x 184-246). Room 6: Air Dash (x 246-300). Room 7: Heavy Throw (x 300-340). Room 8: Spike Throw (x 340-380). Room 9: Cut Through (x 380-420). Room 10: Furnace Charge (x 420-460). Room 11: Heat Shield (x 460-500). Room 12: Charged Fists (x 500-540).");
        }

        // ------------------------------------------------------------------ room 7: Heavy Throw

        static void BuildHeavyThrowRoom(Transform level, TestLevelBuilder.Mats mats)
        {
            var room = new GameObject("Room7_HeavyThrow").transform;
            room.SetParent(level, false);

            // Teach: Forge jumps 2.8 m, the wall is 3.4 m. On the 1.1 m crate he clears it with room to spare.
            Place(room, GateSetup.ThrowableCrate, new Vector3(306f, 0f, 0f));
            TestLevelBuilder.Box(room, "CrateWall", 314f, 320f, 0f, 3.4f, mats.Wall, Ground);
            TestLevelBuilder.Box(room, "StepBack", 320f, 321.5f, 0f, 1.2f, mats.Wall, Ground); // a way back over, from this side only

            // Co-op: Spark jumps 3.8 m and has no wall to cling to here; a 7 m launch clears the 6.5 m ledge.
            // The ledge starts 3 m up: a tunnel under it leads on to room 8.
            TestLevelBuilder.Box(room, "LaunchLedge", 330f, 340f, 3f, 6.5f, mats.Floor, Ground);
            TestLevelBuilder.Box(room, "Goal", 336f, 337f, 6.5f, 8.5f, mats.OneWay, Ground);
        }

        // ------------------------------------------------------------------ rooms 10 to 12: Forge's extra abilities

        static void BuildFurnaceChargeRoom(Transform level, TestLevelBuilder.Mats mats)
        {
            var room = new GameObject("Room10_FurnaceCharge").transform;
            room.SetParent(level, false);

            // Teach: a weak wall (dark brick) in a wall up to the ceiling. Only Furnace Charge (R) breaks it.
            TestLevelBuilder.Box(room, "WallAboveWeakWall", 431.5f, 432.5f, 4f, RoomTop, mats.Wall, Ground);
            Place(room, GateSetup.WeakWall, new Vector3(432f, 0f, 0f));
            // Test: a second weak wall with a dummy right behind it: one charge breaks the wall and hits the dummy.
            TestLevelBuilder.Box(room, "WallAboveWeakWall2", 443.5f, 444.5f, 4f, RoomTop, mats.Wall, Ground);
            Place(room, GateSetup.WeakWall, new Vector3(444f, 0f, 0f));
            PlaceDummy(447f);
            TestLevelBuilder.Box(room, "Goal", 456f, 457f, 0f, 2f, mats.OneWay, Ground);
        }

        static void BuildHeatShieldRoom(Transform level, TestLevelBuilder.Mats mats)
        {
            var room = new GameObject("Room11_HeatShield").transform;
            room.SetParent(level, false);

            // A 10 m heat zone under a low ceiling (no jumping over it). Unprotected, you're burned and put back where you
            // came in. With Heat Shield (F, 4 s) Forge walks through in about 1.5 s.
            Place(room, GateSetup.HeatZone, new Vector3(480f, 0f, 0f));
            TestLevelBuilder.Box(room, "HeatCeiling", 473f, 487f, 5f, RoomTop, mats.Wall, Ground);
            TestLevelBuilder.Box(room, "Goal", 495f, 496f, 0f, 2f, mats.OneWay, Ground);
        }

        static void BuildChargedFistsRoom(Transform level, TestLevelBuilder.Mats mats)
        {
            var room = new GameObject("Room12_ChargedFists").transform;
            room.SetParent(level, false);

            // A shielded dummy, shield facing the way players arrive: normal hits clang off the front. Charge Forge's
            // gauntlets (online: Spark's Power Surge hits Forge; offline: the F1 panel's test button) and the shock
            // punch breaks through. Hits from behind always land.
            GameObject dummy = PlaceDummy(516f);
            if (dummy != null)
            {
                var shieldVisual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shieldVisual.name = "Shield";
                Object.DestroyImmediate(shieldVisual.GetComponent<Collider>());
                shieldVisual.transform.SetParent(dummy.transform, false);
                shieldVisual.transform.localPosition = new Vector3(-0.75f, 1.1f, 0f);
                shieldVisual.transform.localScale = new Vector3(0.15f, 1.8f, 1.4f);
                shieldVisual.GetComponent<MeshRenderer>().sharedMaterial = TestPlayerSetup.GetOrCreateMaterial("M_EnemyShield", new Color(0.55f, 0.6f, 0.7f));
                var shield = dummy.AddComponent<EnemyShield>();
                SetRef(shield, "shieldVisual", shieldVisual.transform);
            }
            TestLevelBuilder.Box(room, "Goal", 535f, 536f, 0f, 2f, mats.OneWay, Ground);
        }

        static GameObject PlaceDummy(float x)
        {
            var dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefabPath);
            if (dummyPrefab == null)
                return null;
            var dummy = (GameObject)PrefabUtility.InstantiatePrefab(dummyPrefab);
            dummy.transform.position = new Vector3(x, 0f, 0f);
            return dummy;
        }

        // ------------------------------------------------------------------ room 9: Cut Through

        static void BuildCutThroughRoom(Transform level, TestLevelBuilder.Mats mats)
        {
            var room = new GameObject("Room9_CutThrough").transform;
            room.SetParent(level, false);

            // Teach: violet bars in a wall up to the ceiling. Only a cut gets anyone through.
            TestLevelBuilder.Box(room, "WallAboveBars", 387.5f, 388.5f, 4f, RoomTop, mats.Wall, Ground);
            Place(room, GateSetup.CuttableBars, new Vector3(388f, 0f, 0f));

            // Test and twist: a chain anchor holds a load above a plank only loads break, with a dummy underneath.
            // Cut the chain: the load smashes the plank, hits the dummy, and lands as a 1.2 m block.
            GameObject load = Place(room, GateSetup.HangingLoad, new Vector3(398f, 6f, 0f));
            GameObject chain = Place(room, GateSetup.CuttableChain, new Vector3(393.5f, 0f, 0f));
            SetRef(chain.GetComponent<Metroidvania.World.CuttableObject>(), "load", load.GetComponent<Metroidvania.World.HangingLoad>());
            Place(room, GateSetup.LoadBreakableFloor, new Vector3(398f, 3f, 0f));
            var dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefabPath);
            if (dummyPrefab != null)
            {
                var dummy = (GameObject)PrefabUtility.InstantiatePrefab(dummyPrefab);
                dummy.transform.position = new Vector3(398f, 0f, 0f);
            }

            // Co-op: a 3.6 m ledge. Spark jumps 3.8 m; Forge (2.8 m) needs the fallen load as a step.
            TestLevelBuilder.Box(room, "LoadLedge", 401.5f, 420f, 0f, 3.6f, mats.Floor, Ground); // drop off its end into room 10
            TestLevelBuilder.Box(room, "Goal", 416f, 417f, 3.6f, 5.6f, mats.OneWay, Ground);
        }

        // ------------------------------------------------------------------ room 8: Spike Throw

        static void BuildSpikeThrowRoom(Transform level, TestLevelBuilder.Mats mats)
        {
            var room = new GameObject("Room8_SpikeThrow").transform;
            room.SetParent(level, false);

            // A 5 m ledge: Spark jumps 3.8 m, Forge 2.8 m. A soft metal panel (copper) covers its face from 1.2 to 4.8 m.
            // Spark: jump, throw the spike into the panel, stand on it, jump up.
            // Co-op: a spike stuck between 2.2 and 2.8 m is a step Forge can reach and climb from.
            const float ledgeX = 360f, ledgeTop = 5f;
            TestLevelBuilder.Box(room, "SpikeLedge", ledgeX, 380f, 0f, ledgeTop, mats.Floor, Ground); // drop off its end into room 9
            Place(room, GateSetup.SoftMetalPanel, new Vector3(ledgeX - 0.15f, 1.2f, 0f));
            TestLevelBuilder.Box(room, "Goal", 376f, 377f, ledgeTop, ledgeTop + 2f, mats.OneWay, Ground);
        }

        // ------------------------------------------------------------------ room 6: Air Dash

        static void BuildAirDashRoom(Transform level, TestLevelBuilder.Mats mats)
        {
            var room = new GameObject("Room6_AirDash").transform;
            room.SetParent(level, false);

            // Spark's full jump carries about 7.6 m and the air dodge about 4 m more: not enough for 13 m.
            // The Air Dash adds about 7.2 m, which is. The platforms are low enough (2.4 m) for Forge (2.8 m
            // jump) to climb, so he can walk through the gap and on to the next room.
            const float platformTop = 2.4f, gapStart = 254f, gapEnd = 267f;
            TestLevelBuilder.Box(room, "TakeOffPlatform", 250f, gapStart, 0f, platformTop, mats.Floor, Ground);
            TestLevelBuilder.Box(room, "LandingPlatform", gapEnd, 294f, 0f, platformTop, mats.Floor, Ground);
            TestLevelBuilder.Box(room, "Goal", 290f, 291f, platformTop, platformTop + 2f, mats.OneWay, Ground);
        }

        // ------------------------------------------------------------------ room 5: gate gallery

        const string AbilityDir = "Assets/_Project/ScriptableObjects/Abilities";

        static void BuildGateGallery(Transform level, TestLevelBuilder.Mats mats)
        {
            var room = new GameObject("Room5_Gates").transform;
            room.SetParent(level, false);

            // Forge door: opens only for a character with Shield Brace.
            DoorInWall(room, mats, 192f, GateSetup.AbilityDoor, out GameObject forgeDoor);
            SetRef(forgeDoor.GetComponent<Metroidvania.World.AbilityDoor>(), "requiredAbility",
                AssetDatabase.LoadAssetAtPath<Metroidvania.Abilities.AbilityDefinition>($"{AbilityDir}/SO_Ability_ShieldBrace.asset"));

            // Slam plate → powered door.
            GameObject plate = Place(room, GateSetup.SlamPlate, new Vector3(200f, 0f, 0f));
            DoorInWall(room, mats, 208f, GateSetup.PoweredDoor, out GameObject plateDoor);
            var plateDoorSo = new SerializedObject(plateDoor.GetComponent<Metroidvania.World.PoweredDoor>());
            SerializedProperty doorSources = plateDoorSo.FindProperty("sources");
            doorSources.arraySize = 1;
            doorSources.GetArrayElementAtIndex(0).objectReferenceValue = plate.GetComponent<Metroidvania.World.SlamPlate>();
            plateDoorSo.ApplyModifiedPropertiesWithoutUndo();

            // Spark door: opens only for a character with Power Surge.
            DoorInWall(room, mats, 216f, GateSetup.AbilityDoor, out GameObject sparkDoor);
            SetRef(sparkDoor.GetComponent<Metroidvania.World.AbilityDoor>(), "requiredAbility",
                AssetDatabase.LoadAssetAtPath<Metroidvania.Abilities.AbilityDefinition>($"{AbilityDir}/SO_Ability_PowerSurge.asset"));

            // Steam vent under a low ceiling (no jumping over it): brace through, as in room 1.
            TestLevelBuilder.Box(room, "VentCeiling", 222f, 234f, 2.6f, 4.1f, mats.Wall, Ground);
            TestLevelBuilder.Box(room, "VentCap", 221.5f, 234.5f, 4.1f, RoomTop, mats.Wall, Ground);
            GameObject vent = Place(room, GateSetup.SteamVent, new Vector3(233.5f, 0f, 0f));
            var ventSo = new SerializedObject(vent.GetComponent<Metroidvania.World.SteamVent>());
            ventSo.FindProperty("length").floatValue = 11f;
            ventSo.FindProperty("height").floatValue = 2.5f;
            ventSo.ApplyModifiedPropertiesWithoutUndo();

            TestLevelBuilder.Box(room, "Goal", 240f, 241f, 0f, 2f, mats.OneWay, Ground);
        }

        /// <summary>Places a door prefab in a wall that reaches the ceiling, so the door is the only way through.</summary>
        static void DoorInWall(Transform room, TestLevelBuilder.Mats mats, float x, string doorPrefab, out GameObject door)
        {
            TestLevelBuilder.Box(room, $"WallAbove_{doorPrefab}_{x:0}", x - 0.5f, x + 0.5f, 4f, RoomTop, mats.Wall, Ground);
            door = Place(room, doorPrefab, new Vector3(x, 0f, 0f));
        }

        static void PlaceShrine(Transform parent, string abilityAsset, float x)
        {
            GameObject shrine = Place(parent, GateSetup.AbilityShrine, new Vector3(x, 0f, 0f));
            SetRef(shrine.GetComponent<Metroidvania.World.AbilityShrine>(), "ability",
                AssetDatabase.LoadAssetAtPath<Metroidvania.Abilities.AbilityDefinition>($"{AbilityDir}/{abilityAsset}.asset"));
        }

        static GameObject Place(Transform parent, string gatePrefab, Vector3 position)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(GateSetup.Get(gatePrefab), parent);
            instance.transform.position = position;
            return instance;
        }

        static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------ room 4: Ground Slam

        static void BuildGroundSlamRoom(Transform level, TestLevelBuilder.Mats mats)
        {
            var room = new GameObject("Room4_GroundSlam").transform;
            room.SetParent(level, false);
            Material cracked = TestLevelBuilder.GetOrCreateMaterial("M_Greybox_Cracked",
                new Color(0.62f, 0.5f, 0.36f), TestLevelBuilder.GetOrCreateGridTexture());

            // Two steps up to a raised walkway (2 m each, so Forge can climb them too).
            TestLevelBuilder.Box(room, "Step", 142f, 146f, 0f, 2f, mats.Wall, Ground);
            TestLevelBuilder.Box(room, "WalkwayLeft", 146f, 156f, 0f, 4f, mats.Floor, Ground);

            // The cracked slab; under it a tunnel (3 m clearance) runs right, under the wall, out to the goal.
            GameObject slab = TestLevelBuilder.Box(room, "CrackedSlab", 156f, 160f, 3f, 4f, cracked, Ground);
            var crackedFloor = slab.AddComponent<Metroidvania.World.CrackedFloor>();
            var crackedSo = new SerializedObject(crackedFloor);
            crackedSo.FindProperty("rebuildAfter").floatValue = 6f; // test room only: rebuild for another try
            crackedSo.FindProperty("breakClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(BreakClipPath);
            crackedSo.ApplyModifiedPropertiesWithoutUndo();
            TestLevelBuilder.Box(room, "TunnelRoof", 160f, 178f, 3f, 4f, mats.Floor, Ground);
            TestLevelBuilder.Box(room, "BlockingWall", 166f, 167f, 4f, RoomTop, mats.Wall, Ground);

            // Something to hit with the shockwave.
            var dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefabPath);
            if (dummyPrefab != null)
            {
                var dummy = (GameObject)PrefabUtility.InstantiatePrefab(dummyPrefab);
                dummy.transform.position = new Vector3(151f, 4f, 0f);
            }

            TestLevelBuilder.Box(room, "Goal", 180f, 181f, 0f, 2f, mats.OneWay, Ground);
        }

        // ------------------------------------------------------------------ room 3: Power Surge

        static void BuildPowerSurgeRoom(Transform level, TestLevelBuilder.Mats mats)
        {
            var room = new GameObject("Room3_PowerSurge").transform;
            room.SetParent(level, false);

            // The power node: a socket at chest height, on a trigger so it never blocks anyone.
            GameObject node = GameObject.CreatePrimitive(PrimitiveType.Cube);
            node.name = "PowerNode";
            node.transform.SetParent(room, false);
            node.transform.position = new Vector3(106.3f, 1.1f, 0f);
            node.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
            node.GetComponent<BoxCollider>().isTrigger = true;
            var nodeRenderer = node.GetComponent<MeshRenderer>();
            nodeRenderer.sharedMaterial = TestPlayerSetup.GetOrCreateMaterial("M_PowerNode", Color.white);
            var power = node.AddComponent<Metroidvania.World.PowerNode>();
            var powerSo = new SerializedObject(power);
            powerSo.FindProperty("poweredTime").floatValue = 4f;
            powerSo.FindProperty("indicator").objectReferenceValue = nodeRenderer;
            powerSo.ApplyModifiedPropertiesWithoutUndo();
            TestLevelBuilder.Box(room, "NodeStand", 106f, 106.6f, 0f, 0.65f, mats.Wall, Ground);

            // The powered door, 14 m on, in a wall that reaches the ceiling (no way over it).
            // Slightly thinner than the wall, so it disappears inside it when it slides up.
            const float doorX = 120f, doorHeight = 4f;
            TestLevelBuilder.Box(room, "DoorWall", doorX, doorX + 1f, doorHeight, RoomTop, mats.Wall, Ground);
            GameObject door = TestLevelBuilder.Box(room, "PoweredDoor", doorX + 0.1f, doorX + 0.9f, 0f, doorHeight, mats.OneWay, Ground,
                depth: TestLevelBuilder.Depth - 0.4f);
            var slider = door.AddComponent<Metroidvania.World.SlidingDoor>();
            var sliderSo = new SerializedObject(slider);
            sliderSo.FindProperty("openHeight").floatValue = doorHeight;
            sliderSo.ApplyModifiedPropertiesWithoutUndo();
            var doorLogic = door.AddComponent<Metroidvania.World.PoweredDoor>();
            var doorSo = new SerializedObject(doorLogic);
            SerializedProperty doorSources = doorSo.FindProperty("sources");
            doorSources.arraySize = 1;
            doorSources.GetArrayElementAtIndex(0).objectReferenceValue = power;
            doorSo.ApplyModifiedPropertiesWithoutUndo();

            TestLevelBuilder.Box(room, "Goal", 136f, 137f, 0f, 2f, mats.OneWay, Ground);
        }

        // ------------------------------------------------------------------ room 2: Wall Cling

        static void BuildWallClingRoom(Transform level, TestLevelBuilder.Mats mats)
        {
            var room = new GameObject("Room2_WallCling").transform;
            room.SetParent(level, false);
            Material climbable = TestLevelBuilder.GetOrCreateMaterial("M_Greybox_Climbable",
                new Color(0.35f, 0.85f, 0.8f), TestLevelBuilder.GetOrCreateGridTexture());

            // Teach: a 10 m ledge (Spark jumps 3.8 m, Forge 2.8 m) with a 3 m shaft of marked walls before it.
            // The ledge's left face is one side of the shaft; a taller marked wall is the other.
            // Both start 3 m up, leaving a tunnel along the floor so Forge can walk on underneath (online
            // there is no Tab to skip him past). Spark can still jump up into the shaft or onto either wall.
            const float tunnel = 3f;
            GameObject shaftWall = TestLevelBuilder.Box(room, "ShaftWall_Climbable", 70f, 71f, tunnel, 12f, climbable, Ground);
            GameObject ledge = TestLevelBuilder.Box(room, "Ledge_Climbable", 74f, 96f, tunnel, 10f, climbable, Ground);
            shaftWall.AddComponent<Metroidvania.World.ClimbableSurface>();
            ledge.AddComponent<Metroidvania.World.ClimbableSurface>();

            // Goal on top of the ledge.
            TestLevelBuilder.Box(room, "Goal", 92f, 93f, 10f, 13f, mats.OneWay, Ground);
        }

        // ------------------------------------------------------------------ room 1: Shield Brace

        static void BuildShieldBraceRoom(Transform level, TestLevelBuilder.Mats mats)
        {
            var room = new GameObject("Room1_ShieldBrace").transform;
            room.SetParent(level, false);

            // Teach: a low corridor (2.6 m clearance), so the steam can't be jumped over.
            const float corridorStart = 20f, corridorEnd = 32f, clearance = 2.6f;
            TestLevelBuilder.Box(room, "CorridorCeiling", corridorStart, corridorEnd, clearance, clearance + 1.5f, mats.Wall, Ground);
            TestLevelBuilder.Box(room, "CorridorCap", corridorStart - 0.5f, corridorEnd + 0.5f, clearance + 1.5f, RoomTop, mats.Wall, Ground);

            // The steam: blasts from the far end back along the corridor, almost without pause.
            // Its hitbox sits at the far end, so every hit comes from the front for a player walking in.
            var steam = new GameObject("SteamJet");
            steam.transform.SetParent(room, false);
            steam.transform.position = new Vector3(corridorEnd - 0.5f, 0f, 0f);

            GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            strip.name = "SteamGlow";
            Object.DestroyImmediate(strip.GetComponent<Collider>());
            strip.transform.SetParent(steam.transform, false);
            float length = corridorEnd - corridorStart - 1f;
            strip.transform.localPosition = new Vector3(-length * 0.5f, clearance - 0.12f, 0f);
            strip.transform.localScale = new Vector3(length, 0.2f, 2f);
            var stripRenderer = strip.GetComponent<MeshRenderer>();
            stripRenderer.sharedMaterial = TestPlayerSetup.GetOrCreateMaterial("M_HazardPlate", Color.white);

            var hitbox = steam.AddComponent<Hitbox>();
            var hitboxSo = new SerializedObject(hitbox);
            hitboxSo.FindProperty("team").enumValueIndex = (int)Team.Neutral;
            hitboxSo.FindProperty("center").vector3Value = new Vector3(-length * 0.5f, clearance * 0.5f, 0f);
            hitboxSo.FindProperty("size").vector3Value = new Vector3(length, clearance, 2f);
            hitboxSo.FindProperty("damage").intValue = 1;
            hitboxSo.FindProperty("knockback").floatValue = 9f;
            hitboxSo.ApplyModifiedPropertiesWithoutUndo();

            var periodic = steam.AddComponent<PeriodicHitbox>();
            var periodicSo = new SerializedObject(periodic);
            periodicSo.FindProperty("restTime").floatValue = 0.35f;
            periodicSo.FindProperty("telegraphTime").floatValue = 0.25f;
            periodicSo.FindProperty("activeTime").floatValue = 2f;
            periodicSo.FindProperty("indicator").objectReferenceValue = stripRenderer;
            periodicSo.ApplyModifiedPropertiesWithoutUndo();

            // A low curb after the corridor: players hop it, the walker turns around at it instead of
            // wandering into the steam (hazards hurt enemies too).
            TestLevelBuilder.Box(room, "Curb", corridorEnd + 2f, corridorEnd + 2.5f, 0f, 0.7f, mats.Wall, Ground);

            // Twist: a walker past the corridor. Block its attacks with the shield facing it.
            var walkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WalkerPrefabPath);
            if (walkerPrefab != null)
            {
                var walker = (GameObject)PrefabUtility.InstantiatePrefab(walkerPrefab);
                walker.transform.position = new Vector3(44f, 0.05f, 0f);
            }

            // Goal marker at the end of the room.
            TestLevelBuilder.Box(room, "Goal", 56f, 57f, 0f, 2f, mats.OneWay, Ground); // low enough for both to hop into room 2
        }
    }
}
