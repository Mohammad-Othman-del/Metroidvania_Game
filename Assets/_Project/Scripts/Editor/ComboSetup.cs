using System;
using System.Collections.Generic;
using System.IO;
using Metroidvania.Combat;
using Metroidvania.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Combat > Create Combo Assets: the 13 attacks for each character, both
    /// characters' combo trees (9 ground combos + launcher, 5 air combos) and the shared SO_CombatTuning,
    /// then plugs them into Forge and Spark. Assets that already exist are kept as they are, so tuning
    /// done in the Inspector is never overwritten. Delete an asset and run it again to get the default back.
    /// </summary>
    public static class ComboSetup
    {
        const string AttackDir = "Assets/_Project/ScriptableObjects/Attacks";
        const string CombatDir = "Assets/_Project/ScriptableObjects/Combat";
        const string TuningPath = CombatDir + "/SO_CombatTuning.asset";
        const string ForgePrefabPath = "Assets/_Project/Prefabs/Player/Forge.prefab";
        const string SparkPrefabPath = "Assets/_Project/Prefabs/Player/Spark.prefab";

        // ------------------------------------------------------------------ starting values

        /// <summary>One attack's starting numbers (the table from the combo spec; feel values are proposals).</summary>
        sealed class AttackSpec
        {
            public string Name;
            public float Startup, Active, Recovery;
            public int Damage;
            public float Knockback, KnockbackUp, Step, GroundMove, AirMove = 0.8f;
            public Vector2 Center, Size;
            public AttackKind Kind;
            public float HitStop = -1f, Shake = -1f;
        }

        static List<AttackSpec> ForgeAttacks()
        {
            // Forge: slow, planted, hits hard. Short steps on heavies and finishers only.
            var light = new Vector2(1.15f, 1.15f);
            var lightSize = new Vector2(1.5f, 1.3f);
            var air = new Vector2(1f, 1f);
            var airSize = new Vector2(1.6f, 1.6f);
            return new List<AttackSpec>
            {
                new() { Name = "Light1", Startup = 0.12f, Active = 0.10f, Recovery = 0.25f, Damage = 2, Knockback = 4f, Center = light, Size = lightSize },
                new() { Name = "Light2", Startup = 0.12f, Active = 0.10f, Recovery = 0.25f, Damage = 2, Knockback = 4f, Center = light, Size = lightSize },
                // Light knockback: L H L uses it as its third hit, and the fourth must still connect.
                new() { Name = "Light3", Startup = 0.12f, Active = 0.10f, Recovery = 0.25f, Damage = 2, Knockback = 2.5f, Center = light, Size = lightSize },
                new() { Name = "Heavy1", Startup = 0.28f, Active = 0.12f, Recovery = 0.40f, Damage = 4, Knockback = 7f, Step = 0.35f,
                    Center = new(1.3f, 1.15f), Size = new(1.9f, 1.5f), HitStop = 0.09f, Shake = 0.28f },
                new() { Name = "Heavy2", Startup = 0.28f, Active = 0.12f, Recovery = 0.40f, Damage = 4, Knockback = 7f, Step = 0.35f,
                    Center = new(1.3f, 1.15f), Size = new(1.9f, 1.5f), HitStop = 0.09f, Shake = 0.28f },
                new() { Name = "LightFinisher", Startup = 0.16f, Active = 0.12f, Recovery = 0.40f, Damage = 3, Knockback = 10f, Step = 0.5f,
                    Center = new(1.3f, 1.15f), Size = new(1.8f, 1.4f), HitStop = 0.11f, Shake = 0.38f },
                new() { Name = "HeavyFinisher", Startup = 0.35f, Active = 0.14f, Recovery = 0.55f, Damage = 6, Knockback = 13f, Step = 0.6f,
                    Center = new(1.4f, 1.2f), Size = new(2.1f, 1.7f), HitStop = 0.14f, Shake = 0.55f },
                new() { Name = "Launcher", Startup = 0.22f, Active = 0.12f, Recovery = 0.45f, Damage = 3, Kind = AttackKind.Launcher, Step = 0.2f,
                    Center = new(1.1f, 1.5f), Size = new(1.5f, 2.2f), HitStop = 0.09f, Shake = 0.28f },
                new() { Name = "AirLight1", Startup = 0.12f, Active = 0.10f, Recovery = 0.25f, Damage = 2, Knockback = 1f, Kind = AttackKind.AirHold, AirMove = 0.3f, Center = air, Size = airSize },
                new() { Name = "AirLight2", Startup = 0.12f, Active = 0.10f, Recovery = 0.25f, Damage = 2, Knockback = 1f, Kind = AttackKind.AirHold, AirMove = 0.3f, Center = air, Size = airSize },
                new() { Name = "AirLight3", Startup = 0.12f, Active = 0.10f, Recovery = 0.25f, Damage = 2, Knockback = 1f, Kind = AttackKind.AirHold, AirMove = 0.3f, Center = air, Size = airSize },
                new() { Name = "AirFinisher", Startup = 0.16f, Active = 0.12f, Recovery = 0.40f, Damage = 3, Knockback = 12f, KnockbackUp = 4f,
                    Kind = AttackKind.AirKnockAway, AirMove = 0.3f, Center = air, Size = new(1.8f, 1.7f), HitStop = 0.11f, Shake = 0.38f },
                // Active is only a safety limit for the slam: it lasts until landing.
                new() { Name = "AirSlam", Startup = 0.20f, Active = 1.5f, Recovery = 0.45f, Damage = 5, Kind = AttackKind.AirSlam, AirMove = 0f,
                    Center = new(0.3f, 0.5f), Size = new(1.8f, 1.4f), HitStop = 0.15f, Shake = 0.6f },
            };
        }

        static List<AttackSpec> SparkAttacks()
        {
            // Spark: fast and mobile. Keeps moving during lights, planted for heavies.
            var light = new Vector2(0.85f, 0.95f);
            var lightSize = new Vector2(1f, 0.9f);
            var air = new Vector2(0.9f, 0.9f);
            var airSize = new Vector2(1.3f, 1.3f);
            return new List<AttackSpec>
            {
                new() { Name = "Light1", Startup = 0.06f, Active = 0.08f, Recovery = 0.15f, Damage = 1, Knockback = 3.5f, GroundMove = 0.5f, Center = light, Size = lightSize },
                new() { Name = "Light2", Startup = 0.06f, Active = 0.08f, Recovery = 0.15f, Damage = 1, Knockback = 3.5f, GroundMove = 0.5f, Center = light, Size = lightSize },
                new() { Name = "Light3", Startup = 0.06f, Active = 0.08f, Recovery = 0.15f, Damage = 1, Knockback = 2f, GroundMove = 0.5f, Center = light, Size = lightSize },
                new() { Name = "Heavy1", Startup = 0.16f, Active = 0.10f, Recovery = 0.28f, Damage = 2, Knockback = 6f, Step = 0.3f,
                    Center = new(1f, 1f), Size = new(1.4f, 1.2f), HitStop = 0.07f, Shake = 0.2f },
                new() { Name = "Heavy2", Startup = 0.16f, Active = 0.10f, Recovery = 0.28f, Damage = 2, Knockback = 6f, Step = 0.3f,
                    Center = new(1f, 1f), Size = new(1.4f, 1.2f), HitStop = 0.07f, Shake = 0.2f },
                new() { Name = "LightFinisher", Startup = 0.10f, Active = 0.10f, Recovery = 0.30f, Damage = 2, Knockback = 9f, Step = 0.4f, GroundMove = 0.3f,
                    Center = new(1.05f, 1f), Size = new(1.4f, 1.1f), HitStop = 0.09f, Shake = 0.3f },
                new() { Name = "HeavyFinisher", Startup = 0.22f, Active = 0.12f, Recovery = 0.40f, Damage = 3, Knockback = 11f, Step = 0.5f,
                    Center = new(1.1f, 1.05f), Size = new(1.7f, 1.4f), HitStop = 0.12f, Shake = 0.42f },
                new() { Name = "Launcher", Startup = 0.12f, Active = 0.10f, Recovery = 0.30f, Damage = 2, Kind = AttackKind.Launcher, Step = 0.15f,
                    Center = new(0.95f, 1.3f), Size = new(1.2f, 1.9f), HitStop = 0.07f, Shake = 0.2f },
                new() { Name = "AirLight1", Startup = 0.06f, Active = 0.08f, Recovery = 0.15f, Damage = 1, Knockback = 1f, Kind = AttackKind.AirHold, AirMove = 0.4f, Center = air, Size = airSize },
                new() { Name = "AirLight2", Startup = 0.06f, Active = 0.08f, Recovery = 0.15f, Damage = 1, Knockback = 1f, Kind = AttackKind.AirHold, AirMove = 0.4f, Center = air, Size = airSize },
                new() { Name = "AirLight3", Startup = 0.06f, Active = 0.08f, Recovery = 0.15f, Damage = 1, Knockback = 1f, Kind = AttackKind.AirHold, AirMove = 0.4f, Center = air, Size = airSize },
                new() { Name = "AirFinisher", Startup = 0.10f, Active = 0.10f, Recovery = 0.30f, Damage = 2, Knockback = 10f, KnockbackUp = 4f,
                    Kind = AttackKind.AirKnockAway, AirMove = 0.4f, Center = air, Size = new(1.5f, 1.4f), HitStop = 0.09f, Shake = 0.3f },
                new() { Name = "AirSlam", Startup = 0.12f, Active = 1.5f, Recovery = 0.30f, Damage = 3, Kind = AttackKind.AirSlam, AirMove = 0f,
                    Center = new(0.2f, 0.45f), Size = new(1.5f, 1.2f), HitStop = 0.13f, Shake = 0.5f },
            };
        }

        // ------------------------------------------------------------------ combo trees

        /// <summary>Ground steps: (id, attack, next on Light, next on Heavy, ends combo). "" = not part of the combo.</summary>
        static readonly (string id, string attack, string light, string heavy, bool ends)[] GroundTree =
        {
            ("L", "Light1", "LL", "LH", false),
            ("LL", "Light2", "LLL", "LLH", false),
            ("LLL", "Light3", "LLLL", "LLLH", false),
            ("LLLL", "LightFinisher", "", "", true),
            ("LLLH", "HeavyFinisher", "", "", true),
            ("LLH", "Heavy1", "LLHL", "", false),
            ("LLHL", "LightFinisher", "", "", true),
            ("LH", "Heavy1", "LHL", "LHH", false),
            ("LHL", "Light3", "LHLL", "", false), // also a completed combo (see below)
            ("LHLL", "LightFinisher", "", "", true),
            ("LHH", "HeavyFinisher", "", "", true),
            ("H", "Heavy1", "", "HH", false),
            ("HH", "Heavy2", "HHL", "HHH", false),
            ("HHH", "HeavyFinisher", "", "", true),
            ("HHL", "Light1", "HHLL", "", false),
            ("HHLL", "Light2", "HHLLL", "HHLLH", false),
            ("HHLLL", "LightFinisher", "", "", true),
            ("HHLLH", "HeavyFinisher", "", "", true),
            ("W+H", "Launcher", "", "", false), // a hit switches to the air tree
        };

        static readonly (string id, string attack, string light, string heavy, bool ends)[] AirTree =
        {
            ("Air L", "AirLight1", "Air LL", "Air LH", false),
            ("Air LL", "AirLight2", "Air LLL", "Air LLH", false),
            ("Air LLL", "AirLight3", "Air LLLL", "Air LLLH", false),
            ("Air LLLL", "AirFinisher", "", "", true),
            ("Air LLLH", "AirSlam", "", "", true),
            ("Air LLH", "AirSlam", "", "", true),
            ("Air LH", "AirSlam", "", "", true),
            ("Air H", "AirSlam", "", "", true),
        };

        // ------------------------------------------------------------------ menu

        static bool overwrite;

        /// <summary>
        /// Tools > Metroidvania > Combat > Reset Combo Assets to Defaults: puts every attack, both combo trees and
        /// SO_CombatTuning back to the starting values in this file (asks first; tuning done in the Inspector is lost).
        /// </summary>
        [MenuItem("Tools/Metroidvania/Combat/Reset Combo Assets to Defaults")]
        static void ResetAll()
        {
            if (!EditorUtility.DisplayDialog("Reset combo assets?",
                    "Every attack asset, SO_Combo_Forge, SO_Combo_Spark and SO_CombatTuning go back to their default values. " +
                    "Changes made in the Inspector are lost.", "Reset", "Cancel"))
                return;
            overwrite = true;
            try
            {
                CreateAll();
            }
            finally
            {
                overwrite = false;
            }
        }

        [MenuItem("Tools/Metroidvania/Combat/Create Combo Assets")]
        static void CreateAll()
        {
            CombatTuning tuning = GetOrCreate<CombatTuning>(TuningPath, _ => { });
            ComboDefinition forge = CreateCharacter("Forge", ForgeAttacks());
            ComboDefinition spark = CreateCharacter("Spark", SparkAttacks());

            Assign(ForgePrefabPath, forge, tuning);
            Assign(SparkPrefabPath, spark, tuning);

            AssetDatabase.SaveAssets();
            foreach (ComboDefinition combo in new[] { forge, spark })
                foreach (string problem in combo.Validate())
                    Debug.LogWarning($"[ComboSetup] {combo.name}: {problem}", combo);
            Debug.Log($"[ComboSetup] Combo assets ready: 13 attacks each in {AttackDir}/Forge and /Spark, " +
                      $"SO_Combo_Forge and SO_Combo_Spark in {CombatDir}, shared {TuningPath}. Assigned to Forge and Spark.");
        }

        // ------------------------------------------------------------------ launchable enemies

        const string WalkerPrefabPath = "Assets/_Project/Prefabs/Enemies/Walker.prefab";
        const string DummyPrefabPath = "Assets/_Project/Prefabs/Enemies/TrainingDummy.prefab";
        const int EnemyLayer = 10;
        const int DummyMinHealth = 40; // enough to take any full combo (it refills itself); dying mid-air drops it

        /// <summary>
        /// Tools > Metroidvania > Combat > Setup Launchable Enemies: gives the walker and the training dummy an
        /// AirborneBody (can be launched: on). The dummy also gets a body to move with (capsule, kinematic
        /// rigidbody, CharacterMotor) on the Enemy layer like the walker, so players still walk through it,
        /// and at least 40 health so a full combo never kills it mid-air.
        /// Safe to run again. Run Create Combo Assets first (for SO_CombatTuning).
        /// </summary>
        [MenuItem("Tools/Metroidvania/Combat/Setup Launchable Enemies")]
        static void SetupLaunchableEnemies()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<CombatTuning>(TuningPath);
            if (tuning == null)
            {
                EditorUtility.DisplayDialog("Missing tuning", "Run Tools > Metroidvania > Combat > Create Combo Assets first.", "OK");
                return;
            }
            int done = 0;
            if (EditPrefab(WalkerPrefabPath, root => AddAirborneBody(root, tuning)))
                done++;
            if (EditPrefab(DummyPrefabPath, root =>
                {
                    GiveDummyABody(root);
                    AddAirborneBody(root, tuning);
                    var healthSo = new SerializedObject(root.GetComponent<Health>());
                    SerializedProperty max = healthSo.FindProperty("maxHealth");
                    if (max.intValue < DummyMinHealth)
                        max.intValue = DummyMinHealth;
                    healthSo.ApplyModifiedPropertiesWithoutUndo();
                }))
                done++;
            AssetDatabase.SaveAssets();
            Debug.Log($"[ComboSetup] {done} enemy prefab(s) can now be launched, held and slammed (Walker, TrainingDummy).");
        }

        static void AddAirborneBody(GameObject root, CombatTuning tuning)
        {
            if (!root.TryGetComponent(out AirborneBody body))
                body = root.AddComponent<AirborneBody>();
            var so = new SerializedObject(body);
            so.FindProperty("tuning").objectReferenceValue = tuning;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void GiveDummyABody(GameObject root)
        {
            root.layer = EnemyLayer; // like the walker: players and their motors pass through it

            if (!root.TryGetComponent(out CapsuleCollider capsule))
                capsule = root.AddComponent<CapsuleCollider>();
            capsule.radius = 0.45f;
            capsule.height = 2f;
            capsule.center = new Vector3(0f, 1f, 0f);
            capsule.isTrigger = false;

            if (!root.TryGetComponent(out Rigidbody body))
                body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            if (!root.TryGetComponent(out CharacterMotor motor))
                motor = root.AddComponent<CharacterMotor>();
            var so = new SerializedObject(motor);
            so.FindProperty("solidLayers").intValue = LayerMask.GetMask("Default", "Ground");
            so.FindProperty("oneWayLayers").intValue = LayerMask.GetMask("OneWayPlatform");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static bool EditPrefab(string path, Action<GameObject> edit)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                Debug.LogWarning($"[ComboSetup] {path} not found; skipped.");
                return false;
            }
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                edit(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static ComboDefinition CreateCharacter(string character, List<AttackSpec> specs)
        {
            var attacks = new Dictionary<string, AttackDefinition>();
            foreach (AttackSpec spec in specs)
                attacks[spec.Name] = GetOrCreate<AttackDefinition>($"{AttackDir}/{character}/SO_Attack_{character}_{spec.Name}.asset",
                    a => Fill(a, spec));

            return GetOrCreate<ComboDefinition>($"{CombatDir}/SO_Combo_{character}.asset", combo => FillTrees(combo, attacks));
        }

        static void FillTrees(ComboDefinition combo, Dictionary<string, AttackDefinition> attacks)
        {
            combo.groundSteps = BuildSteps(GroundTree, attacks);
            combo.airSteps = BuildSteps(AirTree, attacks);
            foreach (ComboStep step in combo.groundSteps)
                if (step.id == "LHL")
                    step.completesCombo = true; // L H L is a full combo that can still go on to L H L L
        }

        /// <summary>
        /// The default combo for "Forge" or "Spark", built in memory (not saved): the same trees and starting
        /// values as the menu item. Used by the tests, so they check the rules, not someone's tuning.
        /// </summary>
        internal static ComboDefinition BuildInMemory(string character, out CombatTuning tuning)
        {
            tuning = ScriptableObject.CreateInstance<CombatTuning>();
            var attacks = new Dictionary<string, AttackDefinition>();
            foreach (AttackSpec spec in character == "Forge" ? ForgeAttacks() : SparkAttacks())
            {
                var attack = ScriptableObject.CreateInstance<AttackDefinition>();
                attack.name = $"{character}_{spec.Name}";
                Fill(attack, spec);
                attacks[spec.Name] = attack;
            }
            var combo = ScriptableObject.CreateInstance<ComboDefinition>();
            FillTrees(combo, attacks);
            return combo;
        }

        internal const string ForgeComboPath = CombatDir + "/SO_Combo_Forge.asset";
        internal const string SparkComboPath = CombatDir + "/SO_Combo_Spark.asset";

        static List<ComboStep> BuildSteps((string id, string attack, string light, string heavy, bool ends)[] tree,
            Dictionary<string, AttackDefinition> attacks)
        {
            var steps = new List<ComboStep>();
            foreach (var row in tree)
                steps.Add(new ComboStep
                {
                    id = row.id,
                    attack = attacks[row.attack],
                    nextOnLight = row.light,
                    nextOnHeavy = row.heavy,
                    endsCombo = row.ends,
                    completesCombo = row.ends,
                });
            return steps;
        }

        static void Fill(AttackDefinition a, AttackSpec spec)
        {
            a.startup = spec.Startup;
            a.active = spec.Active;
            a.recovery = spec.Recovery;
            a.damage = spec.Damage;
            a.knockback = spec.Knockback;
            a.knockbackUp = spec.KnockbackUp;
            a.hitboxCenter = spec.Center;
            a.hitboxSize = spec.Size;
            a.groundMoveMultiplier = spec.GroundMove;
            a.airMoveMultiplier = spec.AirMove;
            a.kind = spec.Kind;
            a.forwardStep = spec.Step;
            a.hitStop = spec.HitStop;
            a.cameraShake = spec.Shake;
            a.animationClip = spec.Name;
            a.dodgeCancelsRecovery = true;
            a.jumpCancelsRecovery = true;
        }

        static void Assign(string prefabPath, ComboDefinition combo, CombatTuning tuning)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
            {
                Debug.LogWarning($"[ComboSetup] {prefabPath} not found; skipped.");
                return;
            }
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                if (!root.TryGetComponent(out PlayerCombat combat))
                {
                    Debug.LogWarning($"[ComboSetup] {prefabPath} has no PlayerCombat; run Combat > Setup Player Attacks first.");
                    return;
                }
                var so = new SerializedObject(combat);
                so.FindProperty("combo").objectReferenceValue = combo;
                so.FindProperty("tuning").objectReferenceValue = tuning;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Loads the asset, or creates it with <paramref name="fill"/> if it doesn't exist yet. While resetting,
        /// an existing asset is refilled with the defaults instead (same asset, so links to it stay).
        /// </summary>
        static T GetOrCreate<T>(string path, Action<T> fill) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null && overwrite)
            {
                var fresh = ScriptableObject.CreateInstance<T>();
                fill(fresh);
                string assetName = existing.name;
                EditorUtility.CopySerialized(fresh, existing);
                existing.name = assetName;
                Object.DestroyImmediate(fresh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            if (existing != null)
                return existing;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var asset = ScriptableObject.CreateInstance<T>();
            fill(asset);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
