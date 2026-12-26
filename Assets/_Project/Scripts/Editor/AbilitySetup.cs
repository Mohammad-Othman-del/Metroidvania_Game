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

            AbilityDefinition airDash = AirDashDefinition();
            AbilityDefinition heavyThrow = HeavyThrowDefinition();
            AbilityDefinition spikeThrow = SpikeThrowDefinition();
            AbilityDefinition cutThrough = CutThroughDefinition();
            AbilityDefinition furnaceCharge = FurnaceChargeDefinition();
            AbilityDefinition heatShield = HeatShieldDefinition();
            AbilityDefinition chargedFists = ChargedFistsDefinition();

            ConfigureCharacter(TestPlayerSetup.PrefabPath, CharacterSlot.None);
            ConfigureCharacter(ForgePath, CharacterSlot.Forge, shieldBrace, groundSlam, heavyThrow, furnaceCharge, heatShield, chargedFists);
            ConfigureCharacter(SparkPath, CharacterSlot.Spark, wallCling, powerSurge, airDash, spikeThrow, cutThrough, chargedFists);

            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Abilities created. Forge: Shield Brace, Ground Slam, Heavy Throw. Spark: Wall Cling, Power Surge, Air Dash.");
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

        // The two abilities beyond the slice (GDD Phase 11, built early).
        static AbilityDefinition AirDashDefinition() => GetOrCreate("AirDash", "air_dash", "Air Dash", CharacterSlot.Spark, false, 0f,
            "One long dash through the air per jump (press Dodge in the air). Crosses wide gaps. Co-op: Spark crosses first and opens a switch for Forge.");

        static AbilityDefinition HeavyThrowDefinition() => GetOrCreate("HeavyThrow", "heavy_throw", "Heavy Throw", CharacterSlot.Forge, false, 0.3f,
            "Lift and throw crates, or launch Spark high into the air (Interact). Reaches high ledges. Co-op: launch Spark to a ledge, Spark opens the way back.");

        // Extra abilities (GDD section 4, full game).
        static AbilityDefinition SpikeThrowDefinition() => GetOrCreate("SpikeThrow", "spike_throw", "Spike Throw", CharacterSlot.Spark, false, 0.15f,
            "Throws the spike (Ability 2). It sticks in soft metal panels as a step; press again to call it back. Co-op: Spark makes a step that Forge can climb.");

        static AbilityDefinition CutThroughDefinition() => GetOrCreate("CutThrough", "cut_through", "Cut Through", CharacterSlot.Spark, false, 0.3f,
            "Hold Ability 3 (F) to charge the sword and send a slash wave: it damages enemies and cuts marked bars, grates and chains. Co-op: Spark cuts a load down, Forge uses it.");

        static AbilityDefinition FurnaceChargeDefinition() => GetOrCreate("FurnaceCharge", "furnace_charge", "Furnace Charge", CharacterSlot.Forge, false, 0.9f,
            "Shoulder dash (Ability 2) that smashes through weak walls and slams into enemies.");

        static AbilityDefinition HeatShieldDefinition() => GetOrCreate("HeatShield", "heat_shield", "Heat Shield", CharacterSlot.Forge, false, 6f,
            "Withstand extreme heat for a few seconds (Ability 3): walk through heat zones.");

        static AbilityDefinition ChargedFistsDefinition() => GetOrCreate("ChargedFists", "charged_fists", "Charged Fists", CharacterSlot.Forge, false, 0f,
            "Spark's Power Surge charges Forge's gauntlets: his next punch is a shock punch that breaks enemy shields.");

        /// <summary>Adds an ability to a character's list if it isn't there yet.</summary>
        static void AddAbilityToCharacter(GameObject root, AbilityDefinition ability)
        {
            var controller = root.GetComponent<AbilityController>();
            if (controller == null || controller.Has(ability))
                return;
            var so = new SerializedObject(controller);
            SerializedProperty list = so.FindProperty("abilities");
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = ability;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------ Air Dash

        /// <summary>
        /// Tools > Metroidvania > Abilities > Setup Air Dash: creates the Air Dash asset and gives Spark the
        /// ability and an afterimage trail. Press Dodge in the air once it's unlocked.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Abilities/Setup Air Dash")]
        static void SetupAirDash()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(SparkPath) == null)
            {
                EditorUtility.DisplayDialog("Missing setup", "Run Place Forge and Spark and Setup Ability Assets first.", "OK");
                return;
            }
            AbilityDefinition definition = AirDashDefinition();

            GameObject root = PrefabUtility.LoadPrefabContents(SparkPath);
            try
            {
                AddAbilityToCharacter(root, definition);

                Transform trailTransform = root.transform.Find("DashTrail");
                if (trailTransform == null)
                {
                    trailTransform = new GameObject("DashTrail").transform;
                    trailTransform.SetParent(root.transform, false);
                    trailTransform.localPosition = new Vector3(0f, 0.9f, 0f);
                }
                if (!trailTransform.TryGetComponent(out TrailRenderer trail))
                    trail = trailTransform.gameObject.AddComponent<TrailRenderer>();
                trail.time = 0.22f;
                trail.startWidth = 0.9f;
                trail.endWidth = 0f;
                trail.minVertexDistance = 0.05f;
                trail.emitting = false;
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.startColor = new Color(0.4f, 0.95f, 1f, 0.8f);
                trail.endColor = new Color(0.4f, 0.95f, 1f, 0f);
                trail.sharedMaterial = ParticleMaterial("M_DashTrail");

                if (!root.TryGetComponent(out AirDashAbility ability))
                    ability = root.AddComponent<AirDashAbility>();
                var so = new SerializedObject(ability);
                so.FindProperty("definition").objectReferenceValue = definition;
                so.FindProperty("trail").objectReferenceValue = trail;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, SparkPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Spark has Air Dash (locked until its shrine): press Dodge in the air.");
        }

        // ------------------------------------------------------------------ Heavy Throw

        /// <summary>
        /// Tools > Metroidvania > Abilities > Setup Heavy Throw: creates the Heavy Throw asset and gives Forge the
        /// ability and the crate shown over his head while carrying. Press Interact (E) once it's unlocked.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Abilities/Setup Heavy Throw")]
        static void SetupHeavyThrow()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ForgePath) == null)
            {
                EditorUtility.DisplayDialog("Missing setup", "Run Place Forge and Spark and Setup Ability Assets first.", "OK");
                return;
            }
            AbilityDefinition definition = HeavyThrowDefinition();

            GameObject root = PrefabUtility.LoadPrefabContents(ForgePath);
            try
            {
                AddAbilityToCharacter(root, definition);

                // The carried crate: a plain box over his head (not mirrored, so it sits on the Forge root).
                float height = root.GetComponent<CapsuleCollider>().height;
                var size = new Vector3(1.1f, 1.1f, 1.4f);
                Transform held = root.transform.Find("HeldCrate");
                if (held == null)
                {
                    GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    box.name = "HeldCrate";
                    Object.DestroyImmediate(box.GetComponent<Collider>());
                    box.transform.SetParent(root.transform, false);
                    box.GetComponent<MeshRenderer>().sharedMaterial = TestLevelBuilder.GetOrCreateMaterial("M_Crate",
                        new Color(0.72f, 0.5f, 0.28f), TestLevelBuilder.GetOrCreateGridTexture());
                    held = box.transform;
                }
                held.localPosition = new Vector3(0f, height + 0.1f + size.y * 0.5f, 0f);
                held.localScale = size;
                held.gameObject.SetActive(false);

                if (!root.TryGetComponent(out HeavyThrowAbility ability))
                    ability = root.AddComponent<HeavyThrowAbility>();
                var so = new SerializedObject(ability);
                so.FindProperty("definition").objectReferenceValue = definition;
                so.FindProperty("heldVisual").objectReferenceValue = held.gameObject;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, ForgePath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            GateSetup.Get(GateSetup.ThrowableCrate);
            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Forge has Heavy Throw (locked until its shrine): press E next to a crate, or next to Spark online.");
        }

        // ------------------------------------------------------------------ Forge's extra abilities

        /// <summary>
        /// Tools > Metroidvania > Abilities > Setup Furnace Charge: creates the asset and gives Forge the shoulder dash
        /// (Ability 2, R / RB) and its trail, and builds the weak wall prefab.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Abilities/Setup Furnace Charge")]
        static void SetupFurnaceCharge()
        {
            if (!ForgeExists())
                return;
            AbilityDefinition definition = FurnaceChargeDefinition();
            EditForge(root =>
            {
                AddAbilityToCharacter(root, definition);
                Transform trailTransform = root.transform.Find("ChargeTrail");
                if (trailTransform == null)
                {
                    trailTransform = new GameObject("ChargeTrail").transform;
                    trailTransform.SetParent(root.transform, false);
                    trailTransform.localPosition = new Vector3(0f, 1.1f, 0f);
                }
                if (!trailTransform.TryGetComponent(out TrailRenderer trail))
                    trail = trailTransform.gameObject.AddComponent<TrailRenderer>();
                trail.time = 0.25f;
                trail.startWidth = 1.3f;
                trail.endWidth = 0f;
                trail.minVertexDistance = 0.05f;
                trail.emitting = false;
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.startColor = new Color(1f, 0.85f, 0.55f, 0.8f);
                trail.endColor = new Color(1f, 0.6f, 0.3f, 0f);
                trail.sharedMaterial = ParticleMaterial("M_DashTrail");

                if (!root.TryGetComponent(out FurnaceChargeAbility ability))
                    ability = root.AddComponent<FurnaceChargeAbility>();
                var so = new SerializedObject(ability);
                so.FindProperty("definition").objectReferenceValue = definition;
                so.FindProperty("trail").objectReferenceValue = trail;
                so.FindProperty("chargeClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SFX/Placeholder/sfx_swing.wav");
                so.ApplyModifiedPropertiesWithoutUndo();
            });
            GateSetup.Get(GateSetup.WeakWall);
            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Forge has Furnace Charge (locked until its shrine): R / RB to shoulder-charge through weak walls.");
        }

        /// <summary>
        /// Tools > Metroidvania > Abilities > Setup Heat Shield: creates the asset and gives Forge the Heat Shield
        /// (Ability 3, F / R3) and its glowing shell, and builds the heat zone prefab.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Abilities/Setup Heat Shield")]
        static void SetupHeatShield()
        {
            if (!ForgeExists())
                return;
            AbilityDefinition definition = HeatShieldDefinition();
            EditForge(root =>
            {
                AddAbilityToCharacter(root, definition);
                Transform aura = root.transform.Find("HeatAura");
                if (aura == null)
                {
                    var capsule = root.GetComponent<CapsuleCollider>();
                    GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    sphere.name = "HeatAura";
                    Object.DestroyImmediate(sphere.GetComponent<Collider>());
                    sphere.transform.SetParent(root.transform, false);
                    sphere.transform.localPosition = new Vector3(0f, capsule.height * 0.5f, 0f);
                    sphere.transform.localScale = new Vector3(capsule.radius * 3f, capsule.height * 1.15f, capsule.radius * 3f);
                    var auraRenderer = sphere.GetComponent<MeshRenderer>();
                    auraRenderer.sharedMaterial = GateSetup.TransparentColor("M_HeatAura", new Color(1f, 0.75f, 0.35f, 0.25f));
                    auraRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    sphere.SetActive(false);
                    aura = sphere.transform;
                }

                if (!root.TryGetComponent(out HeatShieldAbility ability))
                    ability = root.AddComponent<HeatShieldAbility>();
                var so = new SerializedObject(ability);
                so.FindProperty("definition").objectReferenceValue = definition;
                so.FindProperty("aura").objectReferenceValue = aura.gameObject;
                so.FindProperty("activateClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(BlockClipPath);
                so.ApplyModifiedPropertiesWithoutUndo();
            });
            GateSetup.Get(GateSetup.HeatZone);
            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Forge has Heat Shield (locked until its shrine): F / R3 to walk through heat zones for 4 s.");
        }

        /// <summary>
        /// Tools > Metroidvania > Abilities > Setup Charged Fists: creates the asset and gives Forge Charged Fists (Spark's
        /// Power Surge charges his gauntlets; the next punch is a shock punch) and the gauntlet glow, and sets the shock
        /// crackle in SO_HitFeedback.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Abilities/Setup Charged Fists")]
        static void SetupChargedFists()
        {
            if (!ForgeExists())
                return;
            AbilityDefinition definition = ChargedFistsDefinition();
            EditForge(root =>
            {
                AddAbilityToCharacter(root, definition);
                Transform glow = root.transform.Find("FistGlow");
                if (glow == null)
                {
                    var capsule = root.GetComponent<CapsuleCollider>();
                    glow = new GameObject("FistGlow").transform;
                    glow.SetParent(root.transform, false);
                    Material cyan = UnlitMaterial("M_FistGlow", new Color(0.55f, 0.95f, 1f));
                    foreach (float side in new[] { -1f, 1f })
                    {
                        GameObject fist = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        fist.name = side < 0f ? "Left" : "Right";
                        Object.DestroyImmediate(fist.GetComponent<Collider>());
                        fist.transform.SetParent(glow, false);
                        fist.transform.localPosition = new Vector3(side * (capsule.radius + 0.1f), capsule.height * 0.45f, -0.2f);
                        fist.transform.localScale = Vector3.one * 0.35f;
                        var fistRenderer = fist.GetComponent<MeshRenderer>();
                        fistRenderer.sharedMaterial = cyan;
                        fistRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    glow.gameObject.SetActive(false);
                }

                if (!root.TryGetComponent(out ChargedFistsAbility ability))
                    ability = root.AddComponent<ChargedFistsAbility>();
                var so = new SerializedObject(ability);
                so.FindProperty("definition").objectReferenceValue = definition;
                so.FindProperty("glow").objectReferenceValue = glow.gameObject;
                so.FindProperty("chargeClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ZapClipPath);
                so.ApplyModifiedPropertiesWithoutUndo();
            });

            // Spark's side: facing Forge up close, Ability sends the charge over (same unlock as Forge's).
            if (AssetDatabase.LoadAssetAtPath<GameObject>(SparkPath) != null)
            {
                GameObject spark = PrefabUtility.LoadPrefabContents(SparkPath);
                try
                {
                    AddAbilityToCharacter(spark, definition);
                    if (!spark.TryGetComponent(out ChargeTransferAbility transfer))
                        transfer = spark.AddComponent<ChargeTransferAbility>();
                    var transferSo = new SerializedObject(transfer);
                    transferSo.FindProperty("definition").objectReferenceValue = definition;
                    transferSo.FindProperty("arcMaterial").objectReferenceValue = ParticleMaterial("M_DashTrail");
                    transferSo.FindProperty("transferClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ZapClipPath);
                    transferSo.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(spark, SparkPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(spark);
                }
            }

            var feedback = AssetDatabase.LoadAssetAtPath<Metroidvania.Combat.HitFeedbackSettings>(FeedbackSettingsPath);
            if (feedback != null && feedback.shockClip == null)
            {
                feedback.shockClip = AssetDatabase.LoadAssetAtPath<AudioClip>(ZapClipPath);
                EditorUtility.SetDirty(feedback);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Forge has Charged Fists (locked until its shrine): Spark's Power Surge on Forge, or Spark's Ability " +
                      "(Q) while facing him up close, charges his gauntlets for 5 s; the next punch breaks enemy shields. " +
                      "Offline: F1 panel > Charge fists (test).");
        }

        static bool ForgeExists()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ForgePath) != null)
                return true;
            EditorUtility.DisplayDialog("Missing setup", "Run Place Forge and Spark and Setup Ability Assets first.", "OK");
            return false;
        }

        static void EditForge(System.Action<GameObject> edit)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ForgePath);
            try
            {
                edit(root);
                PrefabUtility.SaveAsPrefabAsset(root, ForgePath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ------------------------------------------------------------------ Cut Through

        /// <summary>
        /// Tools > Metroidvania > Abilities > Setup Cut Through: creates the Cut Through asset and the SlashWave prefab, gives
        /// Spark the ability and a charge glow (placeholder until his sword exists), and builds the cuttable gate prefabs.
        /// Hold Ability 3 (F / R3) once it's unlocked.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Abilities/Setup Cut Through")]
        static void SetupCutThrough()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(SparkPath) == null)
            {
                EditorUtility.DisplayDialog("Missing setup", "Run Place Forge and Spark and Setup Ability Assets first.", "OK");
                return;
            }
            AbilityDefinition definition = CutThroughDefinition();

            GameObject root = PrefabUtility.LoadPrefabContents(SparkPath);
            try
            {
                AddAbilityToCharacter(root, definition);
                if (!root.TryGetComponent(out CutThroughAbility ability))
                    ability = root.AddComponent<CutThroughAbility>();

                // Placeholder charge glow at the hand until Spark's sword exists.
                Transform glow = root.transform.Find("CutCharge");
                if (glow == null)
                {
                    GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    sphere.name = "CutCharge";
                    Object.DestroyImmediate(sphere.GetComponent<Collider>());
                    sphere.transform.SetParent(root.transform, false);
                    var glowRenderer = sphere.GetComponent<MeshRenderer>();
                    glowRenderer.sharedMaterial = UnlitMaterial("M_CutCharge", new Color(0.6f, 0.95f, 1f));
                    glowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    sphere.SetActive(false);
                    glow = sphere.transform;
                }

                var so = new SerializedObject(ability);
                so.FindProperty("definition").objectReferenceValue = definition;
                so.FindProperty("wavePrefab").objectReferenceValue = GetOrCreateSlashWavePrefab();
                so.FindProperty("chargeVisual").objectReferenceValue = glow;
                so.FindProperty("chargeClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ZapClipPath);
                so.FindProperty("slashClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SFX/Placeholder/sfx_swing.wav");
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, SparkPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            foreach (string gate in new[] { GateSetup.CuttableBars, GateSetup.CuttableChain, GateSetup.HangingLoad, GateSetup.LoadBreakableFloor })
                GateSetup.Get(gate);
            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Spark has Cut Through (locked until its shrine): hold F (R3) to charge, then a slash wave " +
                      "damages enemies and cuts violet bars and chains.");
        }

        const string SlashWavePrefabPath = "Assets/_Project/Prefabs/Abilities/SlashWave.prefab";

        /// <summary>The slash wave: a tall, thin, glowing blade of light (placeholder) that SlashWave moves.</summary>
        static SlashWave GetOrCreateSlashWavePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<SlashWave>(SlashWavePrefabPath);
            if (existing != null)
                return existing;

            var root = new GameObject("SlashWave");
            try
            {
                GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blade.name = "Blade";
                Object.DestroyImmediate(blade.GetComponent<Collider>());
                blade.transform.SetParent(root.transform, false);
                blade.transform.localScale = new Vector3(0.18f, 1.9f, 0.6f);
                var bladeRenderer = blade.GetComponent<MeshRenderer>();
                bladeRenderer.sharedMaterial = UnlitMaterial("M_SlashWave", new Color(0.75f, 0.97f, 1f));
                bladeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                var wave = root.AddComponent<SlashWave>();
                var so = new SerializedObject(wave);
                so.FindProperty("hitLayers").intValue =
                    (1 << 0) | (1 << TestLevelBuilder.GroundLayer) | (1 << Metroidvania.Combat.CombatLayers.Hurtbox);
                so.ApplyModifiedPropertiesWithoutUndo();

                Directory.CreateDirectory(Path.GetDirectoryName(SlashWavePrefabPath));
                return PrefabUtility.SaveAsPrefabAsset(root, SlashWavePrefabPath).GetComponent<SlashWave>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------------ Spike Throw

        const string SpikePrefabPath = "Assets/_Project/Prefabs/Abilities/ThrownSpike.prefab";
        const int OneWayPlatformLayer = 7;

        /// <summary>
        /// Tools > Metroidvania > Abilities > Setup Spike Throw: creates the Spike Throw asset and the ThrownSpike prefab
        /// (a placeholder bar and the one-way step players stand on), and gives Spark the ability, plus its network
        /// sync if Spark is a networked prefab. Press Ability 2 (R / RB) once it's unlocked.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Abilities/Setup Spike Throw")]
        static void SetupSpikeThrow()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(SparkPath) == null)
            {
                EditorUtility.DisplayDialog("Missing setup", "Run Place Forge and Spark and Setup Ability Assets first.", "OK");
                return;
            }
            AbilityDefinition definition = SpikeThrowDefinition();
            ThrownSpike spikePrefab = GetOrCreateSpikePrefab();

            GameObject root = PrefabUtility.LoadPrefabContents(SparkPath);
            try
            {
                AddAbilityToCharacter(root, definition);
                if (!root.TryGetComponent(out SpikeThrowAbility ability))
                    ability = root.AddComponent<SpikeThrowAbility>();
                var so = new SerializedObject(ability);
                so.FindProperty("definition").objectReferenceValue = definition;
                so.FindProperty("spikePrefab").objectReferenceValue = spikePrefab;
                so.FindProperty("throwClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SFX/Placeholder/sfx_swing.wav");
                so.FindProperty("stickClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SFX/Placeholder/sfx_block.wav");
                so.ApplyModifiedPropertiesWithoutUndo();

                // Online the host owns the spike: needs the network sync on a networked Spark.
                if (root.GetComponent<Unity.Netcode.NetworkObject>() != null && root.GetComponent<Metroidvania.Network.NetworkSpikeThrow>() == null)
                    root.AddComponent<Metroidvania.Network.NetworkSpikeThrow>();

                PrefabUtility.SaveAsPrefabAsset(root, SparkPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            GateSetup.Get(GateSetup.SoftMetalPanel);
            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Spark has Spike Throw (locked until its shrine): Ability 2 (R / RB) throws, again calls it back. " +
                      "It sticks in copper soft metal panels.");
        }

        static ThrownSpike GetOrCreateSpikePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<ThrownSpike>(SpikePrefabPath);
            if (existing != null)
                return existing;

            var root = new GameObject("ThrownSpike");
            try
            {
                // Placeholder spike: a thin steel bar along +X, until Spark's model has its spike.
                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = "Bar";
                Object.DestroyImmediate(bar.GetComponent<Collider>());
                bar.transform.SetParent(root.transform, false);
                bar.transform.localScale = new Vector3(1f, 0.09f, 0.09f);
                var barRenderer = bar.GetComponent<MeshRenderer>();
                barRenderer.sharedMaterial = UnlitMaterial("M_Spike", new Color(0.82f, 0.86f, 0.92f));
                barRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                // The step: a thin box on the OneWayPlatform layer (stand on it, jump up through it).
                var stepObject = new GameObject("Step") { layer = OneWayPlatformLayer };
                stepObject.transform.SetParent(root.transform, false);
                var step = stepObject.AddComponent<BoxCollider>();
                step.size = new Vector3(0.8f, 0.12f, 1.6f);
                step.enabled = false;

                var spike = root.AddComponent<ThrownSpike>();
                var so = new SerializedObject(spike);
                so.FindProperty("visual").objectReferenceValue = bar.transform;
                so.FindProperty("step").objectReferenceValue = step;
                so.FindProperty("hitLayers").intValue =
                    (1 << 0) | (1 << TestLevelBuilder.GroundLayer) | (1 << Metroidvania.Combat.CombatLayers.Hurtbox);
                so.ApplyModifiedPropertiesWithoutUndo();

                Directory.CreateDirectory(Path.GetDirectoryName(SpikePrefabPath));
                return PrefabUtility.SaveAsPrefabAsset(root, SpikePrefabPath).GetComponent<ThrownSpike>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>A material that shows vertex colours (for trails and similar effects).</summary>
        static Material ParticleMaterial(string name)
        {
            const string dir = "Assets/_Project/Art/Materials/Placeholder";
            string path = $"{dir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null)
                return mat;
            Directory.CreateDirectory(dir);
            mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            mat.SetColor("_BaseColor", Color.white);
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
