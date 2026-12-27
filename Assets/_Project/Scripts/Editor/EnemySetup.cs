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
    /// Tools > Metroidvania > Combat > Place Walker: builds the Walker prefab if needed and places one
    /// 12 m right of the player spawn. The prefab is reused afterwards, so tuning on it is kept.
    /// </summary>
    public static class EnemySetup
    {
        const string WalkerPrefabPath = "Assets/_Project/Prefabs/Enemies/Walker.prefab";
        const string WalkerDataPath = "Assets/_Project/ScriptableObjects/Enemies/SO_Enemy_LineWorker.asset";
        const string MaterialDir = "Assets/_Project/Art/Materials/Placeholder";
        const float Radius = 0.45f;
        const float Height = 1.6f;

        [MenuItem("Tools/Metroidvania/Combat/Place Walker")]
        static void PlaceWalker()
        {
            TestLevelBuilder.EnsureLayer(CombatLayers.Enemy, CombatLayers.EnemyName);
            TestLevelBuilder.EnsureLayer(CombatLayers.Hurtbox, CombatLayers.HurtboxName);
            for (int layer = 0; layer < 32; layer++)
                Physics.IgnoreLayerCollision(CombatLayers.Hurtbox, layer, true);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WalkerPrefabPath);
            if (prefab == null)
                prefab = BuildWalkerPrefab();

            GameObject spawn = GameObject.Find("PlayerSpawn");
            Vector3 origin = spawn != null ? spawn.transform.position : Vector3.zero;

            var walker = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(walker, "Place Walker");
            walker.transform.position = origin + new Vector3(12f, 0.05f, 0f);

            Selection.activeGameObject = walker;
            EditorSceneManager.MarkSceneDirty(walker.scene);
            Debug.Log("[EnemySetup] Placed a Walker 12 m right of the spawn. It respawns 3 s after dying (testing).");
        }

        static GameObject BuildWalkerPrefab()
        {
            var root = new GameObject("Walker");
            try
            {
                root.layer = CombatLayers.Enemy;

                var capsule = root.AddComponent<CapsuleCollider>();
                capsule.radius = Radius;
                capsule.height = Height;
                capsule.center = new Vector3(0f, Height * 0.5f, 0f);

                var body = root.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;

                var motor = root.AddComponent<CharacterMotor>();
                var motorSo = new SerializedObject(motor);
                motorSo.FindProperty("solidLayers").intValue = (1 << 0) | (1 << TestLevelBuilder.GroundLayer);
                motorSo.FindProperty("oneWayLayers").intValue = 1 << TestLevelBuilder.OneWayPlatformLayer;
                motorSo.ApplyModifiedPropertiesWithoutUndo();

                var health = root.AddComponent<Health>();
                var healthSo = new SerializedObject(health);
                healthSo.FindProperty("team").enumValueIndex = (int)Team.Enemies;
                healthSo.ApplyModifiedPropertiesWithoutUndo();

                // Visual (mirrored for facing) > Body (squashed during the wind-up) > meshes.
                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);
                var bodyPivot = new GameObject("Body").transform;
                bodyPivot.SetParent(visual, false);

                Renderer mesh = Primitive(PrimitiveType.Capsule, "Mesh", bodyPivot,
                    new Vector3(0f, Height * 0.5f, 0f), new Vector3(Radius * 2f, Height * 0.5f, Radius * 2f),
                    TestPlayerSetup.GetOrCreateMaterial("M_Walker", new Color(0.32f, 0.4f, 0.33f)));
                Primitive(PrimitiveType.Cube, "Eye", bodyPivot,
                    new Vector3(Radius * 0.85f, Height * 0.72f, 0f), new Vector3(0.18f, 0.12f, 0.4f),
                    TestPlayerSetup.GetOrCreateMaterial("M_WalkerEye", new Color(0.1f, 0.1f, 0.12f)));
                Renderer glow = Primitive(PrimitiveType.Sphere, "TelegraphGlow", bodyPivot,
                    new Vector3(Radius * 0.55f, Height * 0.68f, 0f), new Vector3(0.55f, 0.55f, 0.55f),
                    UnlitMaterial("M_TelegraphGlow", new Color(1f, 0.55f, 0.1f)));
                glow.gameObject.SetActive(false);

                // Attack hitbox, mirrored with the visual.
                var hitboxGo = new GameObject("Hitbox");
                hitboxGo.transform.SetParent(visual, false);
                var hitbox = hitboxGo.AddComponent<Hitbox>();
                var hitboxSo = new SerializedObject(hitbox);
                hitboxSo.FindProperty("team").enumValueIndex = (int)Team.Enemies;
                hitboxSo.FindProperty("center").vector3Value = new Vector3(0.85f, 0.8f, 0f);
                hitboxSo.FindProperty("size").vector3Value = new Vector3(1.1f, 1f, 2f);
                hitboxSo.ApplyModifiedPropertiesWithoutUndo();
                Renderer slash = Primitive(PrimitiveType.Cube, "Slash", hitboxGo.transform,
                    Vector3.zero, Vector3.one, UnlitMaterial("M_EnemySlash", new Color(1f, 0.3f, 0.2f)));
                slash.enabled = false;
                var hitboxVisual = hitboxGo.AddComponent<HitboxVisual>();
                var hitboxVisualSo = new SerializedObject(hitboxVisual);
                hitboxVisualSo.FindProperty("slash").objectReferenceValue = slash;
                hitboxVisualSo.ApplyModifiedPropertiesWithoutUndo();

                // Hurtbox, a little smaller than the body.
                var hurtboxGo = new GameObject("Hurtbox") { layer = CombatLayers.Hurtbox };
                hurtboxGo.transform.SetParent(root.transform, false);
                var hurtCapsule = hurtboxGo.AddComponent<CapsuleCollider>();
                hurtCapsule.isTrigger = true;
                hurtCapsule.radius = Radius * 0.9f;
                hurtCapsule.height = Height * 0.95f;
                hurtCapsule.center = capsule.center;
                hurtboxGo.AddComponent<Hurtbox>();

                var flash = root.AddComponent<HitFlash>();
                var flashSo = new SerializedObject(flash);
                SerializedProperty renderers = flashSo.FindProperty("renderers");
                renderers.arraySize = 1;
                renderers.GetArrayElementAtIndex(0).objectReferenceValue = mesh;
                flashSo.FindProperty("blinkWhileInvulnerable").boolValue = false;
                flashSo.ApplyModifiedPropertiesWithoutUndo();

                var walker = root.AddComponent<Walker>();
                var walkerSo = new SerializedObject(walker);
                walkerSo.FindProperty("data").objectReferenceValue = AssetDatabase.LoadAssetAtPath<EnemyData>(WalkerDataPath);
                walkerSo.FindProperty("floorLayers").intValue =
                    (1 << 0) | (1 << TestLevelBuilder.GroundLayer) | (1 << TestLevelBuilder.OneWayPlatformLayer);
                walkerSo.FindProperty("visual").objectReferenceValue = visual;
                walkerSo.FindProperty("body").objectReferenceValue = bodyPivot;
                walkerSo.FindProperty("hitbox").objectReferenceValue = hitbox;
                walkerSo.FindProperty("telegraphGlow").objectReferenceValue = glow.gameObject;
                walkerSo.ApplyModifiedPropertiesWithoutUndo();
                AddWarning(root, null, null, 1f);

                Directory.CreateDirectory(Path.GetDirectoryName(WalkerPrefabPath));
                return PrefabUtility.SaveAsPrefabAsset(root, WalkerPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// Gives the Walker prefab the warning sound. Its glow, timing, damage and movement stay as they are: it already
        /// has its own glow. Every scene using the prefab gets it. Safe to run again.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Combat/Add Warning Sound to Walker")]
        internal static void AddWalkerWarning()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(WalkerPrefabPath) == null)
            {
                Debug.LogWarning($"[EnemySetup] {WalkerPrefabPath} not found. Run Tools > Metroidvania > Combat > Place Walker first.");
                return;
            }
            GameObject root = PrefabUtility.LoadPrefabContents(WalkerPrefabPath);
            try
            {
                if (root.TryGetComponent(out AttackWarning _))
                {
                    Debug.Log("[EnemySetup] The Walker already has its warning sound.");
                    return;
                }
                AddWarning(root, null, null, 1f);
                PrefabUtility.SaveAsPrefabAsset(root, WalkerPrefabPath);
                Debug.Log("[EnemySetup] The Walker now has its warning sound.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        internal static Renderer Primitive(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return renderer;
        }

        // ------------------------------------------------------------------ parts every new enemy shares

        internal const string EnemyDir = "Assets/_Project/Prefabs/Enemies";
        internal const string SfxDir = "Assets/_Project/Audio/SFX/Placeholder";
        internal const int SolidLayers = (1 << 0) | (1 << TestLevelBuilder.GroundLayer);

        internal static void EnsureLayers()
        {
            TestLevelBuilder.EnsureLayer(CombatLayers.Enemy, CombatLayers.EnemyName);
            CombatSetup.EnsureHurtboxLayer();
        }

        /// <summary>Changes a component's or asset's serialized fields.</summary>
        internal static void Edit(Object target, System.Action<SerializedObject> edit)
        {
            var so = new SerializedObject(target);
            edit(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The enemy's numbers. An existing asset is kept, so tuning is never overwritten.</summary>
        internal static EnemyData GetOrCreateData(string name, System.Action<SerializedObject> tune)
        {
            string path = $"Assets/_Project/ScriptableObjects/Enemies/{name}.asset";
            var data = AssetDatabase.LoadAssetAtPath<EnemyData>(path);
            if (data != null)
                return data;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            data = ScriptableObject.CreateInstance<EnemyData>();
            Edit(data, tune);
            AssetDatabase.CreateAsset(data, path);
            return data;
        }

        internal static void AddHealth(GameObject root) =>
            Edit(root.AddComponent<Health>(), so => so.FindProperty("team").enumValueIndex = (int)Team.Enemies);

        internal static Transform AddHurtbox(GameObject root, float radius, float height, Vector3 center)
        {
            var go = new GameObject("Hurtbox") { layer = CombatLayers.Hurtbox };
            go.transform.SetParent(root.transform, false);
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.isTrigger = true;
            capsule.radius = radius;
            capsule.height = height;
            capsule.center = center;
            go.AddComponent<Hurtbox>();
            return go.transform;
        }

        /// <summary>The red light on every controlled robot. On its near side, towards the camera.</summary>
        internal static void AddChipLight(Transform parent, Vector3 position) =>
            Primitive(PrimitiveType.Sphere, "ChipLight", parent, position, Vector3.one * 0.16f,
                UnlitMaterial("M_ChipLight", new Color(1f, 0.08f, 0.08f)));

        /// <summary>
        /// Orange glow and sound before each attack. Add the enemy's own script first. Leave the glow and the tinted part
        /// empty for an enemy that already shows its own glow (the Walker).
        /// </summary>
        internal static void AddWarning(GameObject root, Renderer glow, Renderer tinted, float pitch) =>
            Edit(root.AddComponent<AttackWarning>(), so =>
            {
                so.FindProperty("glow").objectReferenceValue = glow != null ? glow.gameObject : null;
                SerializedProperty list = so.FindProperty("tinted");
                list.arraySize = tinted != null ? 1 : 0;
                if (tinted != null)
                    list.GetArrayElementAtIndex(0).objectReferenceValue = tinted;
                so.FindProperty("clip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxDir}/sfx_attack_warning.wav");
                so.FindProperty("pitch").floatValue = pitch;
            });

        /// <summary>Puts a prefab in the open scene and selects it.</summary>
        internal static GameObject Place(GameObject prefab, Vector3 position)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(go, $"Place {prefab.name}");
            go.transform.position = position;
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);
            return go;
        }

        internal static Material UnlitMaterial(string name, Color color)
        {
            string path = $"{MaterialDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null)
                return mat;

            Directory.CreateDirectory(MaterialDir);
            mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }
    }
}
