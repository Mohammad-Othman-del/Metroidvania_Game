using System.IO;
using Metroidvania.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Combat > Place Training Dummy: sets up the Hurtbox layer, builds the
    /// TrainingDummy prefab if needed, and places a dummy plus a test hitbox in the open scene.
    /// </summary>
    public static class CombatSetup
    {
        const string DummyPrefabPath = "Assets/_Project/Prefabs/Enemies/TrainingDummy.prefab";
        const float DummyRadius = 0.45f;
        const float DummyHeight = 2f;

        [MenuItem("Tools/Metroidvania/Combat/Place Training Dummy")]
        static void PlaceTrainingDummy()
        {
            int existing = Object.FindObjectsByType<TrainingDummy>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            if (existing > 0 && !EditorUtility.DisplayDialog("Add another dummy?",
                    $"The scene already has {existing} training dummy(s). Add another one (plus a HitboxTester)?",
                    "Add another", "Cancel"))
                return;

            EnsureHurtboxLayer();

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefabPath);
            if (prefab == null)
                prefab = BuildDummyPrefab();

            GameObject spawn = GameObject.Find("PlayerSpawn");
            Vector3 origin = spawn != null ? spawn.transform.position : Vector3.zero;

            var dummy = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(dummy, "Place Training Dummy");
            dummy.transform.position = origin + new Vector3(7f, 0f, 0f);

            // A loose hitbox overlapping the dummy, to try damage before player attacks exist.
            var tester = new GameObject("HitboxTester (delete after testing)");
            Undo.RegisterCreatedObjectUndo(tester, "Place Training Dummy");
            tester.transform.position = dummy.transform.position + new Vector3(-0.8f, 0f, 0f);
            var hitbox = tester.AddComponent<Hitbox>();
            var so = new SerializedObject(hitbox);
            so.FindProperty("center").vector3Value = new Vector3(0.6f, 1f, 0f);
            so.FindProperty("size").vector3Value = new Vector3(1.4f, 1.6f, 2f);
            so.ApplyModifiedPropertiesWithoutUndo();

            Selection.activeGameObject = tester;
            EditorSceneManager.MarkSceneDirty(dummy.scene);
            Debug.Log("[CombatSetup] Placed a TrainingDummy and a HitboxTester. In Play mode, right-click the Hitbox component > Test: activate.");
        }

        // ------------------------------------------------------------------ player attacks

        const string AttackDir = "Assets/_Project/ScriptableObjects/Attacks";
        const string ForgePrefabPath = "Assets/_Project/Prefabs/Player/Forge.prefab";
        const string SparkPrefabPath = "Assets/_Project/Prefabs/Player/Spark.prefab";

        /// <summary>
        /// Tools > Metroidvania > Combat > Setup Player Attacks: creates the light-attack assets and gives
        /// Player_Base a hitbox, a placeholder slash and PlayerCombat. Forge and Spark (variants) each get
        /// their own attack. Existing attack assets are kept, so tuning is never overwritten.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Combat/Setup Player Attacks")]
        static void SetupPlayerAttacks()
        {
            EnsureHurtboxLayer();

            // Starting values from the GDD timing table (section 5). Tune them on the assets.
            AttackDefinition basic = GetOrCreateAttack("SO_Attack_Default_Light", a =>
            {
                a.startup = 0.09f; a.active = 0.09f; a.recovery = 0.2f;
                a.damage = 1; a.knockback = 6f;
                a.hitboxCenter = new Vector2(0.95f, 1f); a.hitboxSize = new Vector2(1.2f, 1f);
                a.groundMoveMultiplier = 0.2f; a.airMoveMultiplier = 0.8f;
            });
            AttackDefinition forge = GetOrCreateAttack("SO_Attack_Forge_Light", a =>
            {
                // Slow, strong, planted, long reach.
                a.startup = 0.12f; a.active = 0.10f; a.recovery = 0.25f;
                a.damage = 2; a.knockback = 9f;
                a.hitboxCenter = new Vector2(1.15f, 1.15f); a.hitboxSize = new Vector2(1.5f, 1.3f);
                a.groundMoveMultiplier = 0f; a.airMoveMultiplier = 0.6f;
            });
            AttackDefinition spark = GetOrCreateAttack("SO_Attack_Spark_Light", a =>
            {
                // Fast, weaker, keeps moving.
                a.startup = 0.06f; a.active = 0.08f; a.recovery = 0.15f;
                a.damage = 1; a.knockback = 4f;
                a.hitboxCenter = new Vector2(0.85f, 0.95f); a.hitboxSize = new Vector2(1f, 0.9f);
                a.groundMoveMultiplier = 0.4f; a.airMoveMultiplier = 0.9f;
            });

            AddCombatToBasePrefab(basic);
            SetVariantAttack(ForgePrefabPath, forge);
            SetVariantAttack(SparkPrefabPath, spark);

            AssetDatabase.SaveAssets();
            Debug.Log("[CombatSetup] Player attacks set up. Forge and Spark each use their own SO_Attack_*_Light asset.");
        }

        static AttackDefinition GetOrCreateAttack(string name, System.Action<AttackDefinition> tune)
        {
            string path = $"{AttackDir}/{name}.asset";
            var attack = AssetDatabase.LoadAssetAtPath<AttackDefinition>(path);
            if (attack != null)
                return attack;

            Directory.CreateDirectory(AttackDir);
            attack = ScriptableObject.CreateInstance<AttackDefinition>();
            tune(attack);
            AssetDatabase.CreateAsset(attack, path);
            return attack;
        }

        static void AddCombatToBasePrefab(AttackDefinition attack)
        {
            string path = TestPlayerSetup.PrefabPath;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform visual = root.transform.Find("Visual");
                if (visual == null)
                {
                    Debug.LogError("[CombatSetup] Player_Base has no 'Visual' child; the hitbox needs it to face the right way.");
                    return;
                }

                // Hitbox under Visual, so it mirrors with the character's facing.
                Transform hitboxTransform = visual.Find("Hitbox");
                if (hitboxTransform == null)
                {
                    hitboxTransform = new GameObject("Hitbox").transform;
                    hitboxTransform.SetParent(visual, false);
                }
                if (!hitboxTransform.TryGetComponent(out Hitbox hitbox))
                    hitbox = hitboxTransform.gameObject.AddComponent<Hitbox>();
                var hitboxSo = new SerializedObject(hitbox);
                hitboxSo.FindProperty("team").enumValueIndex = (int)Team.Players;
                hitboxSo.ApplyModifiedPropertiesWithoutUndo();

                // Placeholder slash shown while the hitbox is active.
                if (hitboxTransform.Find("Slash") == null)
                {
                    GameObject slash = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    slash.name = "Slash";
                    Object.DestroyImmediate(slash.GetComponent<Collider>());
                    slash.transform.SetParent(hitboxTransform, false);
                    var slashRenderer = slash.GetComponent<MeshRenderer>();
                    slashRenderer.sharedMaterial = GetOrCreateUnlitMaterial("M_Slash", new Color(1f, 0.95f, 0.6f));
                    slashRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    slashRenderer.enabled = false;
                }
                if (!hitboxTransform.TryGetComponent(out HitboxVisual hitboxVisual))
                    hitboxVisual = hitboxTransform.gameObject.AddComponent<HitboxVisual>();
                var visualSo = new SerializedObject(hitboxVisual);
                visualSo.FindProperty("slash").objectReferenceValue = hitboxTransform.Find("Slash").GetComponent<Renderer>();
                visualSo.ApplyModifiedPropertiesWithoutUndo();

                if (!root.TryGetComponent(out Metroidvania.Player.PlayerCombat combat))
                    combat = root.AddComponent<Metroidvania.Player.PlayerCombat>();
                var combatSo = new SerializedObject(combat);
                combatSo.FindProperty("lightAttack").objectReferenceValue = attack;
                combatSo.FindProperty("hitbox").objectReferenceValue = hitbox;
                combatSo.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static void SetVariantAttack(string path, AttackDefinition attack)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                Debug.LogWarning($"[CombatSetup] {path} not found; skipped. Run Place Forge and Spark first.");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var combat = root.GetComponent<Metroidvania.Player.PlayerCombat>();
                var so = new SerializedObject(combat);
                so.FindProperty("lightAttack").objectReferenceValue = attack;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ------------------------------------------------------------------ player health

        const float PlayerHurtboxScale = 0.9f; // a bit smaller than the body, so grazes don't count
        const float PlayerHitImmunity = 1f;    // seconds of blinking immunity after taking a hit

        /// <summary>
        /// Tools > Metroidvania > Combat > Setup Player Health: gives Player_Base a Health (team Players),
        /// a Hurtbox and the invulnerability blink. Forge gets 7 pips, Spark 4 (GDD: high / low).
        /// Existing health values are kept; hurtbox sizes always follow each character's body.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Combat/Setup Player Health")]
        static void SetupPlayerHealth()
        {
            EnsureHurtboxLayer();

            bool firstTime = AddHealthToBasePrefab();
            ConfigureVariantHealth(ForgePrefabPath, firstTime ? 7 : -1);
            ConfigureVariantHealth(SparkPrefabPath, firstTime ? 4 : -1);

            AssetDatabase.SaveAssets();
            Debug.Log("[CombatSetup] Player health set up. Forge 7 pips, Spark 4 (unless you changed them).");
        }

        /// <summary>Returns true if Health was added now (rather than already being there).</summary>
        static bool AddHealthToBasePrefab()
        {
            string path = TestPlayerSetup.PrefabPath;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool added = !root.TryGetComponent(out Health health);
                if (added)
                {
                    health = root.AddComponent<Health>();
                    var so = new SerializedObject(health);
                    so.FindProperty("team").enumValueIndex = (int)Team.Players;
                    so.FindProperty("maxHealth").intValue = 5;
                    so.FindProperty("invulnerableAfterHit").floatValue = PlayerHitImmunity;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                SyncHurtbox(root);
                AddHitFlash(root, true, CharacterRenderers(root));

                PrefabUtility.SaveAsPrefabAsset(root, path);
                return added;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <param name="maxHealth">New max health, or -1 to keep the current value.</param>
        static void ConfigureVariantHealth(string path, int maxHealth)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                Debug.LogWarning($"[CombatSetup] {path} not found; skipped.");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (maxHealth > 0)
                {
                    var so = new SerializedObject(root.GetComponent<Health>());
                    so.FindProperty("maxHealth").intValue = maxHealth;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                SyncHurtbox(root); // Forge and Spark have different body sizes
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Creates or resizes the Hurtbox child to match the character's movement capsule.</summary>
        internal static void SyncHurtbox(GameObject root)
        {
            var body = root.GetComponent<CapsuleCollider>();
            Transform hurtboxTransform = root.transform.Find("Hurtbox");
            if (hurtboxTransform == null)
            {
                hurtboxTransform = new GameObject("Hurtbox").transform;
                hurtboxTransform.SetParent(root.transform, false);
            }
            hurtboxTransform.gameObject.layer = CombatLayers.Hurtbox;

            if (!hurtboxTransform.TryGetComponent(out CapsuleCollider capsule))
                capsule = hurtboxTransform.gameObject.AddComponent<CapsuleCollider>();
            capsule.isTrigger = true;
            capsule.radius = body.radius * PlayerHurtboxScale;
            capsule.height = body.height * PlayerHurtboxScale;
            capsule.center = body.center;

            if (!hurtboxTransform.TryGetComponent(out Hurtbox _))
                hurtboxTransform.gameObject.AddComponent<Hurtbox>();
        }

        /// <summary>
        /// Adds (or updates) HitFlash. Also removes the old InvulnerabilityBlink, whose script was
        /// replaced by HitFlash and now shows up as a missing script.
        /// </summary>
        /// <summary>
        /// The renderers that show a character's body: everything visible under Visual (the placeholder
        /// capsule, or a 3D model once one replaces it). The electric arc effect is left out.
        /// </summary>
        internal static Renderer[] CharacterRenderers(GameObject root)
        {
            Transform visual = root.transform.Find("Visual");
            if (visual == null)
                return new Renderer[0];
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (Renderer r in visual.GetComponentsInChildren<Renderer>(false))
                if (r.gameObject.name != "Arc_Mesh")
                    list.Add(r);
            return list.ToArray();
        }

        internal static void AddHitFlash(GameObject root, bool blinkWhileInvulnerable, params Renderer[] renderers)
        {
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(root);

            if (!root.TryGetComponent(out HitFlash flash))
                flash = root.AddComponent<HitFlash>();
            var so = new SerializedObject(flash);
            SerializedProperty list = so.FindProperty("renderers");
            list.arraySize = renderers.Length;
            for (int i = 0; i < renderers.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
            so.FindProperty("blinkWhileInvulnerable").boolValue = blinkWhileInvulnerable;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------ hit feedback

        const string FeedbackSettingsPath = "Assets/_Project/ScriptableObjects/Combat/SO_HitFeedback.asset";
        const string SfxDir = "Assets/_Project/Audio/SFX/Placeholder";
        const string FeedbackObjectName = "CombatFeedback";

        /// <summary>
        /// Tools > Metroidvania > Combat > Setup Hit Feedback: creates SO_HitFeedback (sounds, spark material),
        /// adds a CombatFeedback object and camera-shake listener to the open scene, and gives players and
        /// the training dummy the hit flash. Run it once per scene (MovementTest and NetworkTest).
        /// </summary>
        [MenuItem("Tools/Metroidvania/Combat/Setup Hit Feedback")]
        static void SetupHitFeedback()
        {
            HitFeedbackSettings settings = GetOrCreateFeedbackSettings();

            // Scene: the feedback player and the camera's shake listener.
            GameObject feedbackGo = GameObject.Find(FeedbackObjectName);
            if (feedbackGo == null)
            {
                feedbackGo = new GameObject(FeedbackObjectName);
                Undo.RegisterCreatedObjectUndo(feedbackGo, "Setup Hit Feedback");
            }
            if (!feedbackGo.TryGetComponent(out CombatFeedback feedback))
                feedback = Undo.AddComponent<CombatFeedback>(feedbackGo);
            var feedbackSo = new SerializedObject(feedback);
            feedbackSo.FindProperty("settings").objectReferenceValue = settings;
            feedbackSo.ApplyModifiedPropertiesWithoutUndo();

            Unity.Cinemachine.CinemachineCamera vcam = SideCameraSetup.FindVirtualCamera();
            if (vcam != null && !vcam.TryGetComponent(out Unity.Cinemachine.CinemachineImpulseListener _))
                Undo.AddComponent<Unity.Cinemachine.CinemachineImpulseListener>(vcam.gameObject);
            if (vcam == null)
                Debug.LogWarning("[CombatSetup] No CM_SideCamera in this scene, so there will be no camera shake.");

            // Prefabs: hit flash (and blink) on players, flash + recoil on the dummy.
            UpdatePlayerHitFlash();
            UpdateDummyFeedback();

            EditorSceneManager.MarkSceneDirty(feedbackGo.scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[CombatSetup] Hit feedback set up in this scene. Tune it on SO_HitFeedback.");
        }

        /// <summary>
        /// Hit-stop that pauses only attacker and target: 0.04 s for a normal hit (0.09 s for a combo's last hit is a new
        /// field and starts there by itself). Only moves a value still at the old default, so tuning stays.
        /// </summary>
        internal static void ApplyHitStopDefaults()
        {
            var settings = AssetDatabase.LoadAssetAtPath<HitFeedbackSettings>(FeedbackSettingsPath);
            if (settings == null || !Mathf.Approximately(settings.hitStop, 0.05f))
                return;
            settings.hitStop = 0.04f;
            EditorUtility.SetDirty(settings);
            Debug.Log("[CombatSetup] SO_HitFeedback: normal hit-stop 0.04 s, last hit 0.09 s.");
        }

        static HitFeedbackSettings GetOrCreateFeedbackSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<HitFeedbackSettings>(FeedbackSettingsPath);
            if (settings != null)
            {
                ApplyHitStopDefaults();
                return settings;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(FeedbackSettingsPath));
            settings = ScriptableObject.CreateInstance<HitFeedbackSettings>();
            settings.hitClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxDir}/sfx_hit.wav");
            settings.heavyHitClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxDir}/sfx_hit_heavy.wav");
            settings.playerHurtClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxDir}/sfx_player_hurt.wav");
            settings.swingClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxDir}/sfx_swing.wav");
            settings.sparkMaterial = GetOrCreateSparkMaterial();
            AssetDatabase.CreateAsset(settings, FeedbackSettingsPath);
            return settings;
        }

        static Material GetOrCreateSparkMaterial()
        {
            const string path = "Assets/_Project/Art/Materials/Placeholder/M_HitSpark.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null)
                return mat;

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            mat.SetColor("_BaseColor", Color.white); // particles tint it with their own colour
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static void UpdatePlayerHitFlash()
        {
            string path = TestPlayerSetup.PrefabPath;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (!root.TryGetComponent(out Health _))
                {
                    Debug.LogWarning("[CombatSetup] Player_Base has no Health yet; run Setup Player Health first.");
                    return;
                }
                AddHitFlash(root, true,
                    CharacterRenderers(root));
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static void UpdateDummyFeedback()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefabPath) == null)
                return;

            GameObject root = PrefabUtility.LoadPrefabContents(DummyPrefabPath);
            try
            {
                Transform visual = root.transform.Find("Visual");
                AddHitFlash(root, false, visual != null ? visual.GetComponentInChildren<Renderer>() : null);

                var dummySo = new SerializedObject(root.GetComponent<TrainingDummy>());
                dummySo.FindProperty("visual").objectReferenceValue = visual;
                dummySo.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, DummyPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ------------------------------------------------------------------ death, respawn and HUD

        const string HudLayoutPath = "Assets/_Project/Art/UI/PlayerHud/PlayerHud.uxml";
        const string HudObjectName = "PlayerHud";

        /// <summary>
        /// Tools > Metroidvania > Combat > Setup Player Life and HUD: gives Player_Base the death / respawn
        /// logic (PlayerLife) and adds the health-pip HUD to the open scene. Run it once per scene
        /// (MovementTest and NetworkTest); the prefab part only happens once.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Combat/Setup Player Life and HUD")]
        static void SetupPlayerLifeAndHud()
        {
            string path = TestPlayerSetup.PrefabPath;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (!root.TryGetComponent(out Health _))
                {
                    EditorUtility.DisplayDialog("No player health", "Run Tools > Metroidvania > Combat > Setup Player Health first.", "OK");
                    return;
                }
                if (!root.TryGetComponent(out Metroidvania.Player.PlayerLife _))
                {
                    root.AddComponent<Metroidvania.Player.PlayerLife>();
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            var layout = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>(HudLayoutPath);
            GameObject hud = GameObject.Find(HudObjectName);
            if (hud == null)
            {
                hud = new GameObject(HudObjectName);
                Undo.RegisterCreatedObjectUndo(hud, "Add Player HUD");
            }
            if (!hud.TryGetComponent(out UnityEngine.UIElements.UIDocument document))
                document = Undo.AddComponent<UnityEngine.UIElements.UIDocument>(hud);
            document.panelSettings = NetworkSetup.GetOrCreatePanelSettings();
            document.visualTreeAsset = layout;
            document.sortingOrder = -1; // menus draw on top of the HUD
            if (!hud.TryGetComponent(out Metroidvania.UI.PlayerHud _))
                Undo.AddComponent<Metroidvania.UI.PlayerHud>(hud);

            // The downed / revive / respawn rules, with their values tunable in the Inspector.
            if (Object.FindFirstObjectByType<Metroidvania.Player.CoopRules>() == null)
            {
                var rules = new GameObject("CoopRules");
                Undo.RegisterCreatedObjectUndo(rules, "Add Coop Rules");
                rules.AddComponent<Metroidvania.Player.CoopRules>();
            }

            EditorSceneManager.MarkSceneDirty(hud.scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[CombatSetup] PlayerLife added to Player_Base and the HUD added to this scene. Save the scene.");
        }

        // ------------------------------------------------------------------ charge meter

        /// <summary>
        /// Tools > Metroidvania > Combat > Setup Charge Meter: adds the charge meter to Player_Base.
        /// Spark gains 11 per hit; Forge 16, since his attacks are slower and land less often.
        /// Existing values are kept if the meter is already there.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Combat/Setup Charge Meter")]
        static void SetupChargeMeter()
        {
            string path = TestPlayerSetup.PrefabPath;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            bool added;
            try
            {
                added = !root.TryGetComponent(out Metroidvania.Player.ChargeMeter _);
                if (added)
                {
                    root.AddComponent<Metroidvania.Player.ChargeMeter>();
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            if (added && AssetDatabase.LoadAssetAtPath<GameObject>(ForgePrefabPath) != null)
            {
                GameObject forge = PrefabUtility.LoadPrefabContents(ForgePrefabPath);
                try
                {
                    var so = new SerializedObject(forge.GetComponent<Metroidvania.Player.ChargeMeter>());
                    so.FindProperty("gainPerHit").intValue = 16;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(forge, ForgePrefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(forge);
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log(added ? "[CombatSetup] Charge meter added (Spark 11 per hit, Forge 16)." : "[CombatSetup] Players already have a charge meter.");
        }

        // ------------------------------------------------------------------ hazard tester

        /// <summary>
        /// Tools > Metroidvania > Combat > Place Hazard Tester: a floor plate that glows orange, then hits
        /// anyone on it, on a loop. Stand on it to take damage; dodge through it to test the i-frames.
        /// </summary>
        [MenuItem("Tools/Metroidvania/Combat/Place Hazard Tester")]
        static void PlaceHazardTester()
        {
            EnsureHurtboxLayer();

            GameObject spawn = GameObject.Find("PlayerSpawn");
            Vector3 origin = spawn != null ? spawn.transform.position : Vector3.zero;

            var root = new GameObject("HazardTester");
            Undo.RegisterCreatedObjectUndo(root, "Place Hazard Tester");
            root.transform.position = origin + new Vector3(16f, 0f, 0f);

            GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "Plate";
            Object.DestroyImmediate(plate.GetComponent<Collider>());
            plate.transform.SetParent(root.transform, false);
            plate.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            plate.transform.localScale = new Vector3(1.6f, 0.12f, 2f);
            var plateRenderer = plate.GetComponent<MeshRenderer>();
            plateRenderer.sharedMaterial = TestPlayerSetup.GetOrCreateMaterial("M_HazardPlate", Color.white);

            var hitbox = root.AddComponent<Hitbox>();
            var hitboxSo = new SerializedObject(hitbox);
            hitboxSo.FindProperty("team").enumValueIndex = (int)Team.Neutral; // hazards hurt everyone
            hitboxSo.FindProperty("center").vector3Value = new Vector3(0f, 0.9f, 0f);
            hitboxSo.FindProperty("size").vector3Value = new Vector3(1.6f, 1.8f, 2f);
            hitboxSo.FindProperty("damage").intValue = 1;
            hitboxSo.FindProperty("knockback").floatValue = 0f;
            hitboxSo.ApplyModifiedPropertiesWithoutUndo();

            var periodic = root.AddComponent<PeriodicHitbox>();
            var periodicSo = new SerializedObject(periodic);
            periodicSo.FindProperty("indicator").objectReferenceValue = plateRenderer;
            periodicSo.ApplyModifiedPropertiesWithoutUndo();

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(root.scene);
            Debug.Log("[CombatSetup] Placed a HazardTester 16 m right of the spawn.");
        }

        static Material GetOrCreateUnlitMaterial(string name, Color color)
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

        /// <summary>Creates the Hurtbox layer and stops it colliding with anything: hurtboxes are only for hit queries.</summary>
        internal static void EnsureHurtboxLayer()
        {
            TestLevelBuilder.EnsureLayer(CombatLayers.Hurtbox, CombatLayers.HurtboxName);
            for (int layer = 0; layer < 32; layer++)
                Physics.IgnoreLayerCollision(CombatLayers.Hurtbox, layer, true);
        }

        static GameObject BuildDummyPrefab()
        {
            Material mat = TestPlayerSetup.GetOrCreateMaterial("M_TrainingDummy", new Color(0.55f, 0.32f, 0.28f));

            var root = new GameObject("TrainingDummy");
            try
            {
                var health = root.AddComponent<Health>();
                var healthSo = new SerializedObject(health);
                healthSo.FindProperty("team").enumValueIndex = (int)Team.Enemies;
                healthSo.FindProperty("maxHealth").intValue = 5;
                healthSo.ApplyModifiedPropertiesWithoutUndo();

                // Visual (no collider: the dummy doesn't block movement).
                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "Body";
                Object.DestroyImmediate(body.GetComponent<Collider>());
                body.transform.SetParent(visual, false);
                body.transform.localPosition = new Vector3(0f, DummyHeight * 0.5f, 0f);
                body.transform.localScale = new Vector3(DummyRadius * 2f, DummyHeight * 0.5f, DummyRadius * 2f);
                var bodyRenderer = body.GetComponent<MeshRenderer>();
                bodyRenderer.sharedMaterial = mat;

                // Hurtbox, slightly inside the visual so grazing hits don't count.
                var hurtboxGo = new GameObject("Hurtbox");
                hurtboxGo.layer = CombatLayers.Hurtbox;
                hurtboxGo.transform.SetParent(root.transform, false);
                var capsule = hurtboxGo.AddComponent<CapsuleCollider>();
                capsule.isTrigger = true;
                capsule.radius = DummyRadius * 0.95f;
                capsule.height = DummyHeight * 0.95f;
                capsule.center = new Vector3(0f, DummyHeight * 0.5f, 0f);
                hurtboxGo.AddComponent<Hurtbox>();

                var dummy = root.AddComponent<TrainingDummy>();
                var dummySo = new SerializedObject(dummy);
                dummySo.FindProperty("visual").objectReferenceValue = visual;
                dummySo.ApplyModifiedPropertiesWithoutUndo();
                AddHitFlash(root, false, bodyRenderer);

                Directory.CreateDirectory(Path.GetDirectoryName(DummyPrefabPath));
                return PrefabUtility.SaveAsPrefabAsset(root, DummyPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
