using System.IO;
using Metroidvania.Combat;
using Metroidvania.Enemies;
using Metroidvania.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Combat > Build Enemy Test Scenes: makes EnemyTest (one player) and NetworkEnemyTest (two
    /// players). They start as copies of MovementTest and NetworkTest, for their camera, players, HUD and network menu;
    /// those two scenes are not changed. The level is replaced by one flat hall, left to right: a walker, an inspection
    /// drone, a ceiling turret, and a wall turret at the far end. Builds the drone and turret prefabs if they are missing
    /// and gives the Walker its warning sound.
    /// </summary>
    public static class EnemyTestSceneBuilder
    {
        const string SceneDir = "Assets/_Project/Scenes/Test/";
        const string WalkerPrefabPath = EnemySetup.EnemyDir + "/Walker.prefab";
        const int Ground = TestLevelBuilder.GroundLayer;
        const float End = 84f;
        const float Top = 20f; // tall enough for the camera's view to fit inside its bounds

        [MenuItem("Tools/Metroidvania/Combat/Build Enemy Test Scenes")]
        static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if ((File.Exists(SceneDir + "EnemyTest.unity") || File.Exists(SceneDir + "NetworkEnemyTest.unity"))
                && !EditorUtility.DisplayDialog("Rebuild enemy test scenes?",
                    "EnemyTest and NetworkEnemyTest are built again, including any hand edits in them.", "Rebuild", "Cancel"))
                return;

            EnemySetup.AddWalkerWarning();
            bool network = BuildFrom("NetworkTest", "NetworkEnemyTest", network: true, BuildHall);
            if (network)
            {
                NetworkSetup.AddToBuildSettings(SceneDir + "NetworkEnemyTest.unity");
                GiveNetworkIds("NetworkEnemyTest");
            }
            bool offline = BuildFrom("MovementTest", "EnemyTest", network: false, BuildHall); // last, so it is the one left open
            AssetDatabase.SaveAssets();
            if (network && offline)
                Debug.Log("[EnemyTestSceneBuilder] Built EnemyTest and NetworkEnemyTest: walker (x 16), drone (x 33), ceiling turret (x 51), wall turret (x 82).");
        }

        /// <summary>Enemies placed in a new scene get their network ids once it exists on disk: opens and saves it again.</summary>
        internal static void GiveNetworkIds(string target)
        {
            var saved = EditorSceneManager.OpenScene($"{SceneDir}{target}.unity", OpenSceneMode.Single);
            EditorSceneManager.MarkSceneDirty(saved);
            EditorSceneManager.SaveScene(saved);
        }

        /// <summary>Copies a scene for its camera, players, HUD and network menu, and replaces its level.</summary>
        internal static bool BuildFrom(string source, string target, bool network, System.Action buildLevel)
        {
            string sourcePath = $"{SceneDir}{source}.unity", targetPath = $"{SceneDir}{target}.unity";
            if (!File.Exists(sourcePath))
            {
                Debug.LogError($"[EnemyTestSceneBuilder] {sourcePath} not found; {target} was not built.");
                return false;
            }
            if (File.Exists(targetPath))
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); // it may be the open one
                AssetDatabase.DeleteAsset(targetPath);
            }
            if (!AssetDatabase.CopyAsset(sourcePath, targetPath))
            {
                Debug.LogError($"[EnemyTestSceneBuilder] Could not copy {sourcePath}.");
                return false;
            }
            var scene = EditorSceneManager.OpenScene(targetPath, OpenSceneMode.Single);

            ClearLevel();
            buildLevel();
            if (network)
                NetworkSetup.AddWorldState(); // so the host knows what the second player unlocked (NetworkTest has none)
            SideCameraSetup.ConfigureBounds();
            EditorSceneManager.MarkSceneDirty(scene);
            return EditorSceneManager.SaveScene(scene);
        }

        /// <summary>Takes the copied level, its enemies and its test hazards out.</summary>
        internal static void ClearLevel()
        {
            foreach (EnemyBase enemy in Object.FindObjectsByType<EnemyBase>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.DestroyImmediate(enemy.gameObject);
            foreach (TrainingDummy dummy in Object.FindObjectsByType<TrainingDummy>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.DestroyImmediate(dummy.gameObject);
            foreach (string name in new[] { "Level", "HazardTester", "HitboxTester (delete after testing)" })
            {
                GameObject go = GameObject.Find(name);
                if (go != null)
                    Object.DestroyImmediate(go);
            }
        }

        internal static Material Greybox(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Project/Art/Materials/Greybox/M_Greybox_{name}.mat");

        static void BuildHall()
        {
            // Only loaded: CreateMaterials would also reset these shared materials and rewrite their grid texture.
            Material floor = Greybox("Floor"), wall = Greybox("Wall"), background = Greybox("Background");
            var level = new GameObject("Level").transform;
            TestLevelBuilder.Box(level, "Floor", -2f, End, -3f, 0f, floor, Ground);
            TestLevelBuilder.Box(level, "LeftWall", -2f, 0f, 0f, Top, wall, Ground);
            TestLevelBuilder.Box(level, "RightWall", End - 2f, End, 0f, Top, wall, Ground);
            TestLevelBuilder.Box(level, "BackWall", -2f, End, -3f, Top, background, 0,
                depth: 0.5f, zCenter: TestLevelBuilder.Depth * 0.5f + 0.25f, collider: false);
            // Low curbs the walker turns around at; players hop them.
            TestLevelBuilder.Box(level, "CurbLeft", 9.5f, 10f, 0f, 0.7f, wall, Ground);
            TestLevelBuilder.Box(level, "CurbRight", 22f, 22.5f, 0f, 0.7f, wall, Ground);
            TestLevelBuilder.Box(level, "TurretCeiling", 46f, 56f, 4.5f, 5.5f, wall, Ground);

            PlacePlayers(new Vector3(3f, 0f, 0f));

            var walker = AssetDatabase.LoadAssetAtPath<GameObject>(WalkerPrefabPath);
            if (walker != null)
                EnemySetup.Place(walker, new Vector3(16f, 0.05f, 0f));
            EnemySetup.Place(DroneSetup.GetOrBuildPrefab(), new Vector3(33f, 2.6f, 0f));
            TurretSetup.Place(new Vector3(51f, 4.5f, 0f), SentryTurret.MountSide.Ceiling);
            TurretSetup.Place(new Vector3(End - 2f, 1.3f, 0f), SentryTurret.MountSide.RightWall);
        }

        /// <summary>Moves the spawn point, and the players already in the scene, to the start of the new level.</summary>
        internal static void PlacePlayers(Vector3 start)
        {
            GameObject spawn = GameObject.Find("PlayerSpawn");
            if (spawn == null)
                spawn = new GameObject("PlayerSpawn");
            spawn.transform.position = start;
            foreach (PlayerController player in Object.FindObjectsByType<PlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                player.transform.position = start + new Vector3(0f, 0.05f, 0f);
        }
    }
}
