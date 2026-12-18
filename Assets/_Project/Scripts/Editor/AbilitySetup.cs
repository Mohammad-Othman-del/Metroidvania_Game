using System.IO;
using Metroidvania.Abilities;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Abilities > Setup Ability Assets: creates the four slice abilities
    /// (GDD section 4) and gives each character its own: Forge = Shield Brace + Ground Slam,
    /// Spark = Wall Cling + Power Surge. Existing assets are kept, so tuning isn't overwritten.
    /// </summary>
    public static class AbilitySetup
    {
        const string AbilityDir = "Assets/_Project/ScriptableObjects/Abilities";
        const string ForgePath = "Assets/_Project/Prefabs/Player/Forge.prefab";
        const string SparkPath = "Assets/_Project/Prefabs/Player/Spark.prefab";

        [MenuItem("Tools/Metroidvania/Abilities/Setup Ability Assets")]
        static void Setup()
        {
            // Costs are 0 for now: these abilities open gates and solve puzzles, so they must never be
            // blocked by an empty charge meter (that could soft-lock a player). Tune in playtests.
            AbilityDefinition shieldBrace = GetOrCreate("ShieldBrace", "shield_brace", "Shield Brace", CharacterSlot.Forge, true, 0.3f,
                "Blocks frontal hits and steam. Hold to brace. Co-op: hold a crusher up so Spark can pass.");
            AbilityDefinition groundSlam = GetOrCreate("GroundSlam", "ground_slam", "Ground Slam", CharacterSlot.Forge, false, 0.6f,
                "Heavy downward hit that breaks cracked floors and presses plates. Co-op: break a floor to drop Spark to a hidden route.");
            AbilityDefinition wallCling = GetOrCreate("WallCling", "wall_cling", "Wall Cling", CharacterSlot.Spark, true, 0f,
                "Sticks to marked walls and wall-jumps. Co-op: climb up and drop a rope or lift for Forge.");
            AbilityDefinition powerSurge = GetOrCreate("PowerSurge", "power_surge", "Power Surge", CharacterSlot.Spark, false, 0.8f,
                "Electric bolt that powers circuits at range: doors, lifts, conveyors. Co-op: power a machine while Forge pushes the load.");

            ConfigureCharacter(TestPlayerSetup.PrefabPath, CharacterSlot.None);
            ConfigureCharacter(ForgePath, CharacterSlot.Forge, shieldBrace, groundSlam);
            ConfigureCharacter(SparkPath, CharacterSlot.Spark, wallCling, powerSurge);

            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Abilities created. Forge: Shield Brace, Ground Slam. Spark: Wall Cling, Power Surge.");
        }

        // ------------------------------------------------------------------ Shield Brace

        const string FeedbackSettingsPath = "Assets/_Project/ScriptableObjects/Combat/SO_HitFeedback.asset";
        const string BlockClipPath = "Assets/_Project/Audio/SFX/Placeholder/sfx_block.wav";

        /// <summary>
        /// Tools > Metroidvania > Abilities > Setup Shield Brace: gives Forge the Shield Brace behaviour and a
        /// placeholder shield, and adds the block sound to SO_HitFeedback. Run Setup Ability Assets first.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Abilities/Setup Shield Brace")]
        static void SetupShieldBrace()
        {
            var definition = AssetDatabase.LoadAssetAtPath<AbilityDefinition>($"{AbilityDir}/SO_Ability_ShieldBrace.asset");
            if (definition == null || AssetDatabase.LoadAssetAtPath<GameObject>(ForgePath) == null)
            {
                EditorUtility.DisplayDialog("Missing setup", "Run Tools > Metroidvania > Abilities > Setup Ability Assets first (and Place Forge and Spark).", "OK");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(ForgePath);
            try
            {
                Transform visual = root.transform.Find("Visual");
                Transform shield = visual != null ? visual.Find("ShieldVisual") : null;
                if (visual != null && shield == null)
                {
                    // A flat slab in front of Forge, mirrored with the Visual so it faces the right way.
                    float radius = root.GetComponent<CapsuleCollider>().radius;
                    GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    slab.name = "ShieldVisual";
                    Object.DestroyImmediate(slab.GetComponent<Collider>());
                    slab.transform.SetParent(visual, false);
                    slab.transform.localPosition = new Vector3(radius + 0.15f, 1.1f, 0f);
                    slab.transform.localScale = new Vector3(0.14f, 1.5f, 1.3f);
                    var renderer = slab.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = UnlitMaterial("M_ShieldBrace", new Color(0.55f, 0.8f, 1f));
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    shield = slab.transform;
                }

                if (!root.TryGetComponent(out ShieldBraceAbility ability))
                    ability = root.AddComponent<ShieldBraceAbility>();
                var so = new SerializedObject(ability);
                so.FindProperty("definition").objectReferenceValue = definition;
                so.FindProperty("shieldVisual").objectReferenceValue = shield != null ? shield.gameObject : null;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, ForgePath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            var feedback = AssetDatabase.LoadAssetAtPath<Metroidvania.Combat.HitFeedbackSettings>(FeedbackSettingsPath);
            if (feedback != null && feedback.blockClip == null)
            {
                feedback.blockClip = AssetDatabase.LoadAssetAtPath<AudioClip>(BlockClipPath);
                EditorUtility.SetDirty(feedback);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Forge has Shield Brace: hold Q (right trigger) on the ground.");
        }

        // ------------------------------------------------------------------ Wall Cling

        /// <summary>
        /// Tools > Metroidvania > Abilities > Setup Wall Cling: gives Spark the Wall Cling behaviour.
        /// Run Setup Ability Assets first.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Abilities/Setup Wall Cling")]
        static void SetupWallCling()
        {
            var definition = AssetDatabase.LoadAssetAtPath<AbilityDefinition>($"{AbilityDir}/SO_Ability_WallCling.asset");
            if (definition == null || AssetDatabase.LoadAssetAtPath<GameObject>(SparkPath) == null)
            {
                EditorUtility.DisplayDialog("Missing setup", "Run Tools > Metroidvania > Abilities > Setup Ability Assets first (and Place Forge and Spark).", "OK");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(SparkPath);
            try
            {
                if (!root.TryGetComponent(out WallClingAbility ability))
                    ability = root.AddComponent<WallClingAbility>();
                var so = new SerializedObject(ability);
                so.FindProperty("definition").objectReferenceValue = definition;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, SparkPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Spark has Wall Cling: push toward a teal wall in the air, Jump to wall-jump.");
        }

        // ------------------------------------------------------------------ Power Surge

        const string BoltPrefabPath = "Assets/_Project/Prefabs/Abilities/PowerBolt.prefab";
        const string ZapClipPath = "Assets/_Project/Audio/SFX/Placeholder/sfx_zap.wav";

        /// <summary>
        /// Tools > Metroidvania > Abilities > Setup Power Surge: builds the PowerBolt prefab (if needed) and
        /// gives Spark the Power Surge behaviour. Run Setup Ability Assets first.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Abilities/Setup Power Surge")]
        static void SetupPowerSurge()
        {
            var definition = AssetDatabase.LoadAssetAtPath<AbilityDefinition>($"{AbilityDir}/SO_Ability_PowerSurge.asset");
            if (definition == null || AssetDatabase.LoadAssetAtPath<GameObject>(SparkPath) == null)
            {
                EditorUtility.DisplayDialog("Missing setup", "Run Tools > Metroidvania > Abilities > Setup Ability Assets first (and Place Forge and Spark).", "OK");
                return;
            }

            PowerBolt boltPrefab = GetOrCreateBoltPrefab();

            GameObject root = PrefabUtility.LoadPrefabContents(SparkPath);
            try
            {
                if (!root.TryGetComponent(out PowerSurgeAbility ability))
                    ability = root.AddComponent<PowerSurgeAbility>();
                var so = new SerializedObject(ability);
                so.FindProperty("definition").objectReferenceValue = definition;
                so.FindProperty("boltPrefab").objectReferenceValue = boltPrefab;
                so.FindProperty("hitLayers").intValue =
                    (1 << 0) | (1 << TestLevelBuilder.GroundLayer) | (1 << Metroidvania.Combat.CombatLayers.Hurtbox);
                so.FindProperty("fireClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ZapClipPath);
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, SparkPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Spark has Power Surge (locked until unlocked: use the debug panel to test). Press Q to fire.");
        }

        static PowerBolt GetOrCreateBoltPrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<PowerBolt>(BoltPrefabPath);
            if (existing != null)
                return existing;

            GameObject bolt = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            try
            {
                bolt.name = "PowerBolt";
                Object.DestroyImmediate(bolt.GetComponent<Collider>()); // it sweeps its own path; no physics body
                bolt.transform.localScale = new Vector3(0.45f, 0.3f, 0.3f);
                var renderer = bolt.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = UnlitMaterial("M_PowerBolt", new Color(0.6f, 1f, 1f));
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                bolt.AddComponent<PowerBolt>();

                Directory.CreateDirectory(Path.GetDirectoryName(BoltPrefabPath));
                return PrefabUtility.SaveAsPrefabAsset(bolt, BoltPrefabPath).GetComponent<PowerBolt>();
            }
            finally
            {
                Object.DestroyImmediate(bolt);
            }
        }

        // ------------------------------------------------------------------ Ground Slam

        const string HeavyHitClipPath = "Assets/_Project/Audio/SFX/Placeholder/sfx_hit_heavy.wav";

        /// <summary>
        /// Tools > Metroidvania > Abilities > Setup Ground Slam: gives Forge the Ground Slam behaviour and a
        /// shockwave hitbox around his feet (with a placeholder flash). Run Setup Ability Assets first.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Abilities/Setup Ground Slam")]
        static void SetupGroundSlam()
        {
            var definition = AssetDatabase.LoadAssetAtPath<AbilityDefinition>($"{AbilityDir}/SO_Ability_GroundSlam.asset");
            if (definition == null || AssetDatabase.LoadAssetAtPath<GameObject>(ForgePath) == null)
            {
                EditorUtility.DisplayDialog("Missing setup", "Run Tools > Metroidvania > Abilities > Setup Ability Assets first (and Place Forge and Spark).", "OK");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(ForgePath);
            try
            {
                // Shockwave: a wide, low box centred on the feet, so it hits both sides at once.
                Transform wave = root.transform.Find("SlamShockwave");
                if (wave == null)
                {
                    wave = new GameObject("SlamShockwave").transform;
                    wave.SetParent(root.transform, false);
                }
                if (!wave.TryGetComponent(out Metroidvania.Combat.Hitbox hitbox))
                    hitbox = wave.gameObject.AddComponent<Metroidvania.Combat.Hitbox>();
                var hitboxSo = new SerializedObject(hitbox);
                hitboxSo.FindProperty("team").enumValueIndex = (int)Metroidvania.Combat.Team.Players;
                hitboxSo.FindProperty("center").vector3Value = new Vector3(0f, 0.6f, 0f);
                hitboxSo.FindProperty("size").vector3Value = new Vector3(4.4f, 1.2f, 2f);
                hitboxSo.ApplyModifiedPropertiesWithoutUndo();

                if (wave.Find("Flash") == null)
                {
                    GameObject flash = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    flash.name = "Flash";
                    Object.DestroyImmediate(flash.GetComponent<Collider>());
                    flash.transform.SetParent(wave, false);
                    var flashRenderer = flash.GetComponent<MeshRenderer>();
                    flashRenderer.sharedMaterial = UnlitMaterial("M_SlamShockwave", new Color(1f, 0.85f, 0.55f));
                    flashRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    flashRenderer.enabled = false;
                }
                if (!wave.TryGetComponent(out Metroidvania.Combat.HitboxVisual visual))
                    visual = wave.gameObject.AddComponent<Metroidvania.Combat.HitboxVisual>();
                var visualSo = new SerializedObject(visual);
                visualSo.FindProperty("slash").objectReferenceValue = wave.Find("Flash").GetComponent<Renderer>();
                visualSo.ApplyModifiedPropertiesWithoutUndo();

                if (!root.TryGetComponent(out GroundSlamAbility ability))
                    ability = root.AddComponent<GroundSlamAbility>();
                var so = new SerializedObject(ability);
                so.FindProperty("definition").objectReferenceValue = definition;
                so.FindProperty("shockwave").objectReferenceValue = hitbox;
                so.FindProperty("targetLayers").intValue = (1 << 0) | (1 << TestLevelBuilder.GroundLayer);
                so.FindProperty("impactClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(HeavyHitClipPath);
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, ForgePath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Forge has Ground Slam (locked until unlocked: use the debug panel). Press Q in the air.");
        }

        static Material UnlitMaterial(string name, Color color)
        {
            const string dir = "Assets/_Project/Art/Materials/Placeholder";
            string path = $"{dir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null)
                return mat;
            Directory.CreateDirectory(dir);
            mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static AbilityDefinition GetOrCreate(string assetName, string id, string displayName, CharacterSlot owner,
            bool startsUnlocked, float cooldown, string description)
        {
            string path = $"{AbilityDir}/SO_Ability_{assetName}.asset";
            var ability = AssetDatabase.LoadAssetAtPath<AbilityDefinition>(path);
            if (ability != null)
                return ability;

            Directory.CreateDirectory(AbilityDir);
            ability = ScriptableObject.CreateInstance<AbilityDefinition>();
            ability.id = id;
            ability.displayName = displayName;
            ability.owner = owner;
            ability.startsUnlocked = startsUnlocked;
            ability.cooldown = cooldown;
            ability.chargeCost = 0;
            ability.description = description;
            AssetDatabase.CreateAsset(ability, path);
            return ability;
        }

        static void ConfigureCharacter(string path, CharacterSlot slot, params AbilityDefinition[] abilities)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                Debug.LogWarning($"[AbilitySetup] {path} not found; skipped.");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (!root.TryGetComponent(out AbilityController controller))
                    controller = root.AddComponent<AbilityController>();

                var so = new SerializedObject(controller);
                so.FindProperty("slot").enumValueIndex = (int)slot;
                SerializedProperty list = so.FindProperty("abilities");
                list.arraySize = abilities.Length;
                for (int i = 0; i < abilities.Length; i++)
                    list.GetArrayElementAtIndex(i).objectReferenceValue = abilities[i];
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
