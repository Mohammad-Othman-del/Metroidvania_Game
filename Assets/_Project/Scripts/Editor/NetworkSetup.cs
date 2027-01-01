using System.Collections.Generic;
using System.IO;
using Metroidvania.Network;
using Metroidvania.Player;
using Metroidvania.UI;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Setup Network Test Scene:
    /// 1. Makes Player_Base networked (NetworkObject, owner-authoritative NetworkTransform, NetworkPlayer);
    ///    Forge and Spark inherit this because they are variants.
    /// 2. Copies the Movement test scene to NetworkTest, removes the offline players, and adds a
    ///    NetworkManager with Relay transport, session handling, spawning and the Host / Join menu.
    /// The offline Movement scene is left as it is.
    /// Tools > Metroidvania > Add Network Menu to Open Scene upgrades an existing NetworkTest scene.
    /// </summary>
    public static class NetworkSetup
    {
        const string SourceScene = "Assets/_Project/Scenes/Test/MovementTest.unity";
        const string NetworkScene = "Assets/_Project/Scenes/Test/NetworkTest.unity";
        const string ForgePath = "Assets/_Project/Prefabs/Player/Forge.prefab";
        const string SparkPath = "Assets/_Project/Prefabs/Player/Spark.prefab";

        [MenuItem("Tools/Metroidvania/Setup Network Test Scene")]
        static void Setup()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ForgePath) == null || AssetDatabase.LoadAssetAtPath<GameObject>(SparkPath) == null)
            {
                EditorUtility.DisplayDialog("Forge and Spark missing", "Run Tools > Metroidvania > Place Forge and Spark first.", "OK");
                return;
            }
            if (!File.Exists(SourceScene))
            {
                EditorUtility.DisplayDialog("Movement scene missing", $"{SourceScene} not found.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (File.Exists(NetworkScene) && !EditorUtility.DisplayDialog("Rebuild network test scene?",
                    $"{NetworkScene} already exists. Rebuilding copies the Movement scene again and replaces it.", "Rebuild", "Cancel"))
                return;

            // 1. Networked prefabs.
            MakeNetworked(TestPlayerSetup.PrefabPath);
            ResaveVariant(ForgePath); // gives each variant its own network id
            ResaveVariant(SparkPath);
            var forge = AssetDatabase.LoadAssetAtPath<GameObject>(ForgePath);
            var spark = AssetDatabase.LoadAssetAtPath<GameObject>(SparkPath);
            NetworkPrefabsList prefabList = GetPrefabList();
            Register(prefabList, forge);
            Register(prefabList, spark);

            // 2. Scene.
            if (File.Exists(NetworkScene))
                AssetDatabase.DeleteAsset(NetworkScene);
            AssetDatabase.CopyAsset(SourceScene, NetworkScene);
            var scene = EditorSceneManager.OpenScene(NetworkScene, OpenSceneMode.Single);

            RemoveOfflinePlayers();
            SessionService sessions = CreateNetworkManager(forge, spark, prefabList);
            CreateNetworkMenu(sessions);

            EditorSceneManager.SaveScene(scene);
            AddToBuildSettings(NetworkScene);
            Debug.Log($"[NetworkSetup] Built {NetworkScene}. Host plays Forge, the joining player plays Spark.");
        }

        static void MakeNetworked(string prefabPath)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                if (!root.TryGetComponent(out NetworkObject _))
                    root.AddComponent<NetworkObject>();

                if (!root.TryGetComponent(out NetworkTransform transform))
                    transform = root.AddComponent<NetworkTransform>();

                // The owner moves its own character; everyone else receives the position.
                transform.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
                transform.SyncPositionX = true;
                transform.SyncPositionY = true;
                transform.SyncPositionZ = false; // always on the gameplay plane
                transform.SyncRotAngleX = transform.SyncRotAngleY = transform.SyncRotAngleZ = false; // root never rotates
                transform.SyncScaleX = transform.SyncScaleY = transform.SyncScaleZ = false;          // facing is synced separately
                transform.Interpolate = true;

                if (!root.TryGetComponent(out NetworkPlayer _))
                    root.AddComponent<NetworkPlayer>();

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static void ResaveVariant(string path)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        const string DefaultPrefabListPath = "Assets/DefaultNetworkPrefabs.asset"; // created by Netcode itself

        static NetworkPrefabsList GetPrefabList()
        {
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(DefaultPrefabListPath);
            if (list != null)
                return list;

            foreach (string guid in AssetDatabase.FindAssets("t:NetworkPrefabsList"))
            {
                list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(AssetDatabase.GUIDToAssetPath(guid));
                if (list != null)
                    return list;
            }

            list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
            AssetDatabase.CreateAsset(list, DefaultPrefabListPath);
            return list;
        }

        static void Register(NetworkPrefabsList list, GameObject prefab)
        {
            if (list.Contains(prefab))
                return;
            list.Add(new NetworkPrefab { Prefab = prefab });
            EditorUtility.SetDirty(list);
            AssetDatabase.SaveAssetIfDirty(list);
        }

        static void RemoveOfflinePlayers()
        {
            foreach (var switcher in Object.FindObjectsByType<TestCharacterSwitcher>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.DestroyImmediate(switcher.gameObject);
            foreach (var player in Object.FindObjectsByType<PlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.DestroyImmediate(player.gameObject);
        }

        // ------------------------------------------------------------------ Host / Join menu

        const string UiDir = "Assets/_Project/Art/UI";
        const string ThemePath = UiDir + "/FoundryRuntimeTheme.tss";
        const string PanelSettingsPath = UiDir + "/PanelSettings_Game.asset";
        const string MenuLayoutPath = UiDir + "/NetworkMenu/NetworkMenu.uxml";
        const string MenuObjectName = "NetworkMenu";

        /// <summary>Adds (or refreshes) the Host / Join menu in the open scene, replacing the old spike box.</summary>
        [MenuItem("Tools/Metroidvania/Add Network Menu to Open Scene")]
        static void AddNetworkMenuToOpenScene()
        {
            var sessions = Object.FindFirstObjectByType<SessionService>();
            if (sessions == null)
            {
                EditorUtility.DisplayDialog("No SessionService", "Open the NetworkTest scene first (it has the NetworkManager).", "OK");
                return;
            }

            // The old spike menu script was deleted; drop its leftover component.
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(sessions.gameObject);

            CreateNetworkMenu(sessions);
            EditorSceneManager.MarkSceneDirty(sessions.gameObject.scene);
            Debug.Log("[NetworkSetup] Host / Join menu added. Save the scene.");
        }

        static void CreateNetworkMenu(SessionService sessions)
        {
            PanelSettings panelSettings = GetOrCreatePanelSettings();
            var layout = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(MenuLayoutPath);
            if (layout == null)
            {
                Debug.LogError($"[NetworkSetup] {MenuLayoutPath} not found.");
                return;
            }

            GameObject go = GameObject.Find(MenuObjectName);
            if (go == null)
            {
                go = new GameObject(MenuObjectName);
                Undo.RegisterCreatedObjectUndo(go, "Add Network Menu");
            }

            if (!go.TryGetComponent(out UIDocument document))
                document = Undo.AddComponent<UIDocument>(go);
            document.panelSettings = panelSettings;
            document.visualTreeAsset = layout;

            if (!go.TryGetComponent(out NetworkMenu menu))
                menu = Undo.AddComponent<NetworkMenu>(go);
            var so = new SerializedObject(menu);
            so.FindProperty("sessions").objectReferenceValue = sessions;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Shared runtime UI settings: Unity's default theme, scaled for 1920x1080.</summary>
        internal static PanelSettings GetOrCreatePanelSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (settings != null)
                return settings;

            Directory.CreateDirectory(UiDir);
            if (!File.Exists(ThemePath))
            {
                // Same content Unity writes for Create > UI Toolkit > Default Runtime Theme File.
                File.WriteAllText(ThemePath, "@import url(\"unity-theme://default\");\nVisualElement {}\n");
                AssetDatabase.ImportAsset(ThemePath);
            }

            settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            AssetDatabase.CreateAsset(settings, PanelSettingsPath);
            return settings;
        }

        // ------------------------------------------------------------------ network objects

        static SessionService CreateNetworkManager(GameObject forge, GameObject spark, NetworkPrefabsList prefabList)
        {
            var go = new GameObject("NetworkManager");
            var manager = go.AddComponent<NetworkManager>();
            var transport = go.AddComponent<UnityTransport>();

            manager.NetworkConfig ??= new NetworkConfig();
            manager.NetworkConfig.NetworkTransport = transport;
            manager.NetworkConfig.PlayerPrefab = null; // PlayerSpawner decides who gets which character
            if (!manager.NetworkConfig.Prefabs.NetworkPrefabsLists.Contains(prefabList))
                manager.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(prefabList);

            var spawner = go.AddComponent<PlayerSpawner>();
            var so = new SerializedObject(spawner);
            so.FindProperty("hostCharacter").objectReferenceValue = forge.GetComponent<NetworkObject>();
            so.FindProperty("clientCharacter").objectReferenceValue = spark.GetComponent<NetworkObject>();
            so.ApplyModifiedPropertiesWithoutUndo();

            return go.AddComponent<SessionService>();
        }

        // ------------------------------------------------------------------ networked combat

        const string DummyPrefabPath = "Assets/_Project/Prefabs/Enemies/TrainingDummy.prefab";

        /// <summary>
        /// Tools > Metroidvania > Combat > Setup Networked Combat: makes health host-owned and synced.
        /// Adds NetworkHealth to Player_Base (Forge and Spark inherit it), turns the TrainingDummy prefab
        /// into a network object both players share, and places a dummy in the open scene if it has none.
        /// Run it with NetworkTest open.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Combat/Setup Networked Combat")]
        static void SetupNetworkedCombat()
        {
            AddComponentToPrefab<NetworkHealth>(TestPlayerSetup.PrefabPath, addNetworkObject: false);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(TestPlayerSetup.PrefabPath).GetComponent<Metroidvania.Player.PlayerLife>() != null)
                AddComponentToPrefab<NetworkPlayerLife>(TestPlayerSetup.PrefabPath, addNetworkObject: false);
            else
                Debug.LogWarning("[NetworkSetup] Player_Base has no PlayerLife yet: run Setup Player Life and HUD, then this again.");

            if (AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefabPath) == null)
            {
                EditorUtility.DisplayDialog("No training dummy",
                    "Run Tools > Metroidvania > Combat > Place Training Dummy once (in any scene) first.", "OK");
                return;
            }
            AddComponentToPrefab<NetworkHealth>(DummyPrefabPath, addNetworkObject: true);
            var dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefabPath);
            Register(GetPrefabList(), dummyPrefab);

            // A shared dummy in this scene. Placed in the scene, so the host spawns it when the session starts.
            if (Object.FindFirstObjectByType<Metroidvania.Combat.TrainingDummy>() == null)
            {
                var dummy = (GameObject)PrefabUtility.InstantiatePrefab(dummyPrefab);
                Undo.RegisterCreatedObjectUndo(dummy, "Place Training Dummy");
                GameObject spawn = GameObject.Find("PlayerSpawn");
                dummy.transform.position = (spawn != null ? spawn.transform.position : Vector3.zero) + new Vector3(7f, 0f, 0f);
                EditorSceneManager.MarkSceneDirty(dummy.scene);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[NetworkSetup] Networked combat set up. Save the scene.");
        }

        // ------------------------------------------------------------------ network ability rooms

        const string AbilityRoomsScene = "Assets/_Project/Scenes/Test/AbilityRooms.unity";
        const string NetworkAbilityRoomsScene = "Assets/_Project/Scenes/Test/NetworkAbilityRooms.unity";

        /// <summary>
        /// Tools > Metroidvania > Abilities > Setup Network Ability Rooms: copies AbilityRooms to
        /// NetworkAbilityRooms for the Phase 4 two-player test. Replaces the offline players with the
        /// network setup (host = Forge, client = Spark), adds a WorldState object that syncs ability
        /// unlocks, and gives every gate a NetworkObject + NetworkGate so the host owns its state.
        /// Rebuild AbilityRooms first if you changed it; run this again afterwards.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Abilities/Setup Network Ability Rooms")]
        static void SetupNetworkAbilityRooms()
        {
            if (!File.Exists(AbilityRoomsScene))
            {
                EditorUtility.DisplayDialog("No ability rooms", "Run Tools > Metroidvania > Abilities > Build Ability Test Rooms first.", "OK");
                return;
            }
            var forge = AssetDatabase.LoadAssetAtPath<GameObject>(ForgePath);
            var spark = AssetDatabase.LoadAssetAtPath<GameObject>(SparkPath);
            if (forge == null || spark == null || forge.GetComponent<NetworkObject>() == null)
            {
                EditorUtility.DisplayDialog("Players not networked", "Run Tools > Metroidvania > Setup Network Test Scene once first.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (File.Exists(NetworkAbilityRoomsScene) && !EditorUtility.DisplayDialog("Rebuild network ability rooms?",
                    $"{NetworkAbilityRoomsScene} already exists. Rebuilding copies AbilityRooms again and replaces it.", "Rebuild", "Cancel"))
                return;

            NetworkPrefabsList prefabList = GetPrefabList();
            foreach (string path in new[] { ForgePath, SparkPath, WalkerPrefabPath, DummyPrefabPath })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.GetComponent<NetworkObject>() != null)
                    Register(prefabList, prefab);
            }

            if (File.Exists(NetworkAbilityRoomsScene))
                AssetDatabase.DeleteAsset(NetworkAbilityRoomsScene);
            AssetDatabase.CopyAsset(AbilityRoomsScene, NetworkAbilityRoomsScene);
            var scene = EditorSceneManager.OpenScene(NetworkAbilityRoomsScene, OpenSceneMode.Single);

            RemoveOfflinePlayers();
            SessionService sessions = CreateNetworkManager(forge, spark, prefabList);
            CreateNetworkMenu(sessions);

            AddWorldState();

            // Every gate gets a network identity. Moved to the scene root so no network object is nested
            // under a plain one.
            int gates = 0;
            foreach (MonoBehaviour behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (behaviour is not Metroidvania.World.INetworkedGate)
                    continue;
                MakeGateNetworked(behaviour);
                gates++;
            }

            EditorSceneManager.SaveScene(scene);
            AddToBuildSettings(NetworkAbilityRoomsScene);
            Debug.Log($"[NetworkSetup] Built {NetworkAbilityRoomsScene} with {gates} networked gates. Host plays Forge, the client plays Spark.");
        }

        /// <summary>
        /// Syncs what belongs to the whole world and not to one object: ability unlocks and scrap (both host-owned). Without
        /// it, what the client unlocks stays unknown to the host.
        /// </summary>
        internal static void AddWorldState()
        {
            if (Object.FindFirstObjectByType<NetworkAbilityUnlocks>(FindObjectsInactive.Include) != null)
                return;
            var world = new GameObject("WorldState");
            world.AddComponent<NetworkObject>();
            world.AddComponent<NetworkAbilityUnlocks>();
            EnemySetup.Edit(world.AddComponent<NetworkScrap>(), so => so.FindProperty("piecePrefab").objectReferenceValue = Phase5EnemySetup.Scrap());
        }

        /// <summary>Gives a gate in the open scene its network identity, at the scene's top level. Safe to run again.</summary>
        internal static void MakeGateNetworked(MonoBehaviour gate)
        {
            GameObject go = gate.gameObject;
            if (go.transform.parent != null)
                go.transform.SetParent(null, true);
            if (!go.TryGetComponent(out NetworkObject _))
                go.AddComponent<NetworkObject>();
            if (!go.TryGetComponent(out NetworkGate _))
                go.AddComponent<NetworkGate>();
            if (gate is Metroidvania.World.ThrowableCrate)
                MakeCrateNetworked(go);
        }

        /// <summary>Crates move: the host runs their physics and a NetworkTransform shows it to clients.</summary>
        static void MakeCrateNetworked(GameObject crate)
        {
            if (!crate.TryGetComponent(out NetworkTransform transform))
                transform = crate.AddComponent<NetworkTransform>();
            transform.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            transform.SyncPositionX = true;
            transform.SyncPositionY = true;
            transform.SyncPositionZ = false;
            transform.SyncRotAngleX = transform.SyncRotAngleY = transform.SyncRotAngleZ = false;
            transform.SyncScaleX = transform.SyncScaleY = transform.SyncScaleZ = false;
            transform.Interpolate = true;
            if (!crate.TryGetComponent(out NetworkRigidbody _))
                crate.AddComponent<NetworkRigidbody>(); // clients keep the body kinematic and just follow
        }

        // ------------------------------------------------------------------ networked combos

        /// <summary>
        /// Tools > Metroidvania > Combat > Setup Networked Combos: makes the walker and the training dummy host-run
        /// for combos online. Both get a host-authority NetworkTransform (position) and NetworkAirborneBody (launch,
        /// hold and slam state, and clients' requests); the walker also gets NetworkObject, NetworkHealth and
        /// NetworkEnemy. Then NetworkAbilityRooms and NetworkTest are re-saved so the enemies placed in them get
        /// their network ids. Run Combat > Setup Launchable Enemies first. Safe to run again.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Combat/Setup Networked Combos")]
        static void SetupNetworkedCombos()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            bool walker = MakeLaunchableNetworked(WalkerPrefabPath, root =>
            {
                if (!root.TryGetComponent(out NetworkHealth _))
                    root.AddComponent<NetworkHealth>();
                if (!root.TryGetComponent(out NetworkEnemy _))
                    root.AddComponent<NetworkEnemy>();
            });
            bool dummy = MakeLaunchableNetworked(DummyPrefabPath, root =>
            {
                if (!root.TryGetComponent(out NetworkHealth _))
                    root.AddComponent<NetworkHealth>();
            });
            AssetDatabase.SaveAssets();
            if (!walker && !dummy)
                return;

            // Enemies placed in the network scenes need their network ids: open and save each scene once.
            string original = EditorSceneManager.GetActiveScene().path;
            foreach (string path in new[] { NetworkAbilityRoomsScene, NetworkScene })
            {
                if (!File.Exists(path))
                    continue;
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            if (!string.IsNullOrEmpty(original) && File.Exists(original))
                EditorSceneManager.OpenScene(original, OpenSceneMode.Single);

            Debug.Log("[NetworkSetup] Walker and training dummy are host-run for online combos (position, health, air state). " +
                      "NetworkAbilityRooms and NetworkTest re-saved.");
        }

        /// <summary>Adds the network parts every combo-able enemy needs, plus <paramref name="extra"/>. False if it isn't launchable yet.</summary>
        static bool MakeLaunchableNetworked(string prefabPath, System.Action<GameObject> extra)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
            {
                Debug.LogWarning($"[NetworkSetup] {prefabPath} not found; skipped.");
                return false;
            }
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                if (!root.TryGetComponent(out Metroidvania.Combat.AirborneBody _))
                {
                    Debug.LogWarning($"[NetworkSetup] {prefabPath} has no AirborneBody: run Combat > Setup Launchable Enemies first.");
                    return false;
                }
                if (!root.TryGetComponent(out NetworkObject _))
                    root.AddComponent<NetworkObject>();

                if (!root.TryGetComponent(out NetworkTransform transform))
                    transform = root.AddComponent<NetworkTransform>();
                transform.AuthorityMode = NetworkTransform.AuthorityModes.Server; // the host moves enemies
                transform.SyncPositionX = true;
                transform.SyncPositionY = true;
                transform.SyncPositionZ = false;
                transform.SyncRotAngleX = transform.SyncRotAngleY = transform.SyncRotAngleZ = false;
                transform.SyncScaleX = transform.SyncScaleY = transform.SyncScaleZ = false;
                transform.Interpolate = true;

                extra(root);
                if (!root.TryGetComponent(out NetworkAirborneBody _))
                    root.AddComponent<NetworkAirborneBody>();

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ------------------------------------------------------------------ networked walker

        const string WalkerPrefabPath = "Assets/_Project/Prefabs/Enemies/Walker.prefab";

        /// <summary>
        /// Tools > Metroidvania > Combat > Setup Networked Walker: makes the Walker prefab host-run
        /// (NetworkObject, host-authority NetworkTransform, NetworkHealth, NetworkEnemy) and places one
        /// in the open scene if it has none. Run it with NetworkTest open.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Combat/Setup Networked Walker")]
        static void SetupNetworkedWalker()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(WalkerPrefabPath) == null)
            {
                EditorUtility.DisplayDialog("No walker",
                    "Run Tools > Metroidvania > Combat > Place Walker once (in any scene) first.", "OK");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(WalkerPrefabPath);
            try
            {
                if (!root.TryGetComponent(out NetworkObject _))
                    root.AddComponent<NetworkObject>();

                if (!root.TryGetComponent(out NetworkTransform transform))
                    transform = root.AddComponent<NetworkTransform>();
                transform.AuthorityMode = NetworkTransform.AuthorityModes.Server; // the host moves enemies
                transform.SyncPositionX = true;
                transform.SyncPositionY = true;
                transform.SyncPositionZ = false;
                transform.SyncRotAngleX = transform.SyncRotAngleY = transform.SyncRotAngleZ = false;
                transform.SyncScaleX = transform.SyncScaleY = transform.SyncScaleZ = false; // facing is synced separately
                transform.Interpolate = true;

                if (!root.TryGetComponent(out NetworkHealth _))
                    root.AddComponent<NetworkHealth>();
                if (!root.TryGetComponent(out NetworkEnemy _))
                    root.AddComponent<NetworkEnemy>();

                PrefabUtility.SaveAsPrefabAsset(root, WalkerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WalkerPrefabPath);
            Register(GetPrefabList(), prefab);

            if (Object.FindFirstObjectByType<Metroidvania.Enemies.Walker>() == null)
            {
                var walker = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                Undo.RegisterCreatedObjectUndo(walker, "Place Walker");
                GameObject spawn = GameObject.Find("PlayerSpawn");
                walker.transform.position = (spawn != null ? spawn.transform.position : Vector3.zero) + new Vector3(12f, 0.05f, 0f);
                EditorSceneManager.MarkSceneDirty(walker.scene);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[NetworkSetup] Walker is now host-run. Save the scene.");
        }

        // ------------------------------------------------------------------ any other enemy

        /// <summary>
        /// Makes an enemy prefab host-run, whatever its type: NetworkObject, NetworkHealth and NetworkEnemy, plus a
        /// host-authority NetworkTransform if it can move and NetworkAirborneBody if combos can move it. Safe to run again.
        /// </summary>
        internal static void MakeEnemyNetworked(string prefabPath)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                if (!root.TryGetComponent(out NetworkObject _))
                    root.AddComponent<NetworkObject>();

                if (root.TryGetComponent(out CharacterMotor _) || root.TryGetComponent(out Metroidvania.Enemies.CargoClaw _)) // turrets never move
                {
                    if (!root.TryGetComponent(out NetworkTransform transform))
                        transform = root.AddComponent<NetworkTransform>();
                    transform.AuthorityMode = NetworkTransform.AuthorityModes.Server; // the host moves enemies
                    transform.SyncPositionX = true;
                    transform.SyncPositionY = true;
                    transform.SyncPositionZ = false;
                    transform.SyncRotAngleX = transform.SyncRotAngleY = transform.SyncRotAngleZ = false;
                    transform.SyncScaleX = transform.SyncScaleY = transform.SyncScaleZ = false;
                    transform.Interpolate = true;
                }

                if (!root.TryGetComponent(out NetworkHealth _))
                    root.AddComponent<NetworkHealth>();
                if (!root.TryGetComponent(out NetworkEnemy _))
                    root.AddComponent<NetworkEnemy>();
                if (root.TryGetComponent(out Metroidvania.Combat.AirborneBody _) && !root.TryGetComponent(out NetworkAirborneBody _))
                    root.AddComponent<NetworkAirborneBody>();

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            Register(GetPrefabList(), AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath));
        }

        static void AddComponentToPrefab<T>(string path, bool addNetworkObject) where T : Component
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                if (addNetworkObject && !root.TryGetComponent(out NetworkObject _))
                {
                    root.AddComponent<NetworkObject>();
                    changed = true;
                }
                if (!root.TryGetComponent(out T _))
                {
                    root.AddComponent<T>();
                    changed = true;
                }
                if (changed)
                    PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        internal static void AddToBuildSettings(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => !File.Exists(s.path));
            if (!scenes.Exists(s => s.path == path))
                scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
