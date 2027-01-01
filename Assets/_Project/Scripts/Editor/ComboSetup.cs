using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Metroidvania.Combat;
using Metroidvania.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Combat > Create Combo Assets: each character's combo as three lists (ground hits, the
    /// launcher, air hits) with one attack asset per hit, named by what it is (SO_Attack_Forge_Ground1,
    /// SO_Attack_Forge_Launcher, SO_Attack_Forge_Air3...), and the shared SO_CombatTuning; then plugs them into Forge and
    /// Spark. An attack that already exists keeps its tuning. The first time, the old per-clip attack a hit is made from
    /// (SO_Attack_Forge_Atk_L...) is renamed into it, so its timing, reach and damage stay; every attack the combos no
    /// longer use is deleted afterwards.
    /// </summary>
    public static class ComboSetup
    {
        const string AttackDir = "Assets/_Project/ScriptableObjects/Attacks";
        const string CombatDir = "Assets/_Project/ScriptableObjects/Combat";
        const string TuningPath = CombatDir + "/SO_CombatTuning.asset";
        const string ForgePrefabPath = "Assets/_Project/Prefabs/Player/Forge.prefab";
        const string SparkPrefabPath = "Assets/_Project/Prefabs/Player/Spark.prefab";

        internal const string ForgeComboPath = CombatDir + "/SO_Combo_Forge.asset";
        internal const string SparkComboPath = CombatDir + "/SO_Combo_Spark.asset";

        // ------------------------------------------------------------------ starting values

        /// <summary>One hit's starting numbers: the values its placeholder clip's attack asset has today.</summary>
        sealed class AttackSpec
        {
            public string Role, Clip;           // "Ground1", "Launcher", "Air3"; the clip it plays
            public float Startup, Active, Recovery;
            public int Damage;
            public float Knockback, KnockbackUp, Step, Shake = -1f;
            public Vector2 Center, Size;
            public AttackKind Kind;
            public float NextAfter;             // seconds into recovery when the next attack may start
            public bool IsLast;                 // the ground or air finisher
            public bool ForcesHit;              // damage and knockback are part of the role (a new finisher)
        }

        sealed class CharacterSpec
        {
            public string Name;
            public int ChargePerHit;
            public List<AttackSpec> Ground = new(), Air = new();
            public AttackSpec Launcher;
            public IEnumerable<AttackSpec> All => Ground.Append(Launcher).Concat(Air);
        }

        static AttackSpec Hit(string role, string clip, float startup, float active, float recovery, int damage, float knockback,
            float step, Vector2 center, Vector2 size, float nextAfter, float shake = -1f) => new()
        {
            Role = role, Clip = clip, Startup = startup, Active = active, Recovery = recovery, Damage = damage, Knockback = knockback,
            Step = step, Center = center, Size = size, NextAfter = nextAfter, Shake = shake,
        };

        /// <summary>
        /// Marks the last hit of a list: the next press may start a new combo about halfway through its recovery.
        /// </summary>
        static AttackSpec Last(AttackSpec spec)
        {
            spec.IsLast = true;
            spec.NextAfter = spec.Recovery * 0.5f;
            return spec;
        }

        static CharacterSpec Forge()
        {
            var forge = new CharacterSpec { Name = "Forge", ChargePerHit = 8 }; // 3 hits x 8 = 24 for a full combo
            forge.Ground.Add(Hit("Ground1", "Atk_L", 0.20f, 0.15f, 0.44f, 2, 4f, 0.32f, new(1.075f, 1.025f), new(1.65f, 1.05f), 0.14f));
            forge.Ground.Add(Hit("Ground2", "Atk_LL", 0.20f, 0.15f, 0.44f, 2, 4f, 0.20f, new(1.15f, 1.05f), new(1.8f, 1.1f), 0.14f));
            AttackSpec finisher = Last(Hit("Ground3", "Atk_LLH", 0.34f, 0.19f, 0.60f, 6, 12f, 0.34f, new(1.075f, 1.4f), new(1.65f, 2.3f), 0f, 0.28f));
            finisher.ForcesHit = true; // Atk_LLH becomes the finisher: damage 6, knockback 12
            forge.Ground.Add(finisher);
            forge.Launcher = Hit("Launcher", "Atk_Launcher", 0.34f, 0.19f, 0.60f, 3, 0f, 0.30f, new(0.825f, 1.65f), new(1.15f, 2.4f), 0.60f, 0.28f);
            forge.Air.Add(Hit("Air1", "AirAtk_L", 0.20f, 0.15f, 0.38f, 2, 1f, 0f, new(1.175f, 1.15f), new(1.85f, 1.0f), 0.14f));
            forge.Air.Add(Hit("Air2", "AirAtk_LL", 0.24f, 0.17f, 0.38f, 2, 1f, 0f, new(1.075f, 1.35f), new(1.65f, 0.9f), 0.14f));
            AttackSpec airLast = Last(Hit("Air3", "AirAtk_LLLL", 0.60f, 0.23f, 0.82f, 3, 12f, 0f, new(1.15f, 1.475f), new(1.8f, 1.15f), 0f, 0.38f));
            airLast.KnockbackUp = 4f;
            forge.Air.Add(airLast);
            return forge;
        }

        static CharacterSpec Spark()
        {
            var spark = new CharacterSpec { Name = "Spark", ChargePerHit = 6 }; // 4 hits x 6 = 24 for a full combo
            spark.Ground.Add(Hit("Ground1", "Atk_L", 0.15f, 0.13f, 0.36f, 1, 3.5f, 0.42f, new(0.95f, 1.45f), new(1.4f, 2.9f), 0.10f));
            spark.Ground.Add(Hit("Ground2", "Atk_LL", 0.15f, 0.13f, 0.36f, 1, 3.5f, 0.45f, new(1.1f, 1.625f), new(1.7f, 3.25f), 0.10f));
            spark.Ground.Add(Hit("Ground3", "Atk_LLL", 0.15f, 0.13f, 0.36f, 1, 3.5f, 0.42f, new(1.075f, 1.3f), new(1.65f, 1.2f), 0.10f));
            spark.Ground.Add(Last(Hit("Ground4", "Atk_LLLH", 0.42f, 0.22f, 0.80f, 3, 11f, 0.60f, new(0.725f, 1.375f), new(0.95f, 2.35f), 0f, 0.42f)));
            spark.Launcher = Hit("Launcher", "Atk_Launcher", 0.26f, 0.16f, 0.50f, 2, 0f, 0.25f, new(0.65f, 1.6f), new(0.8f, 2.7f), 0.50f, 0.2f);
            spark.Air.Add(Hit("Air1", "AirAtk_L", 0.15f, 0.13f, 0.32f, 1, 1f, 0f, new(1.25f, 1.475f), new(2f, 1.15f), 0.10f));
            spark.Air.Add(Hit("Air2", "AirAtk_LL", 0.23f, 0.17f, 0.32f, 1, 1f, 0f, new(0f, 1.625f), new(4.1f, 0.6f), 0.10f));
            spark.Air.Add(Hit("Air3", "AirAtk_LLL", 0.25f, 0.15f, 0.32f, 1, 1f, 0f, new(0.925f, 1.775f), new(1.35f, 3.35f), 0.10f));
            AttackSpec airLast = Last(Hit("Air4", "AirAtk_LLLL", 0.48f, 0.20f, 0.70f, 2, 10f, 0f, new(1.175f, 1.6f), new(1.85f, 2.9f), 0f, 0.3f));
            airLast.KnockbackUp = 4f;
            spark.Air.Add(airLast);
            return spark;
        }

        static CharacterSpec ForCharacter(string character) => character == "Forge" ? Forge() : Spark();

        /// <summary>The kind each list gives its hits: ground hits are normal, air hits hold, the last air hit knocks away.</summary>
        static void SetKinds(CharacterSpec character)
        {
            foreach (AttackSpec hit in character.Ground)
                hit.Kind = AttackKind.Normal;
            character.Launcher.Kind = AttackKind.Launcher;
            foreach (AttackSpec hit in character.Air)
                hit.Kind = hit.IsLast ? AttackKind.AirKnockAway : AttackKind.AirHold;
        }

        // ------------------------------------------------------------------ menu

        static bool overwrite;

        /// <summary>
        /// Tools > Metroidvania > Combat > Reset Combo Assets to Defaults: puts every attack, both combos and SO_CombatTuning
        /// back to the starting values in this file (asks first; tuning done in the Inspector is lost).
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
            ComboDefinition forge = CreateCharacter(Forge());
            ComboDefinition spark = CreateCharacter(Spark());

            Assign(ForgePrefabPath, forge, tuning);
            Assign(SparkPrefabPath, spark, tuning);
            CombatSetup.ApplyHitStopDefaults();
            AssetDatabase.SaveAssets();

            // Only now that both combos use the new attacks: remove the ones nothing uses any more.
            int deleted = DeleteUnusedAttacks("Forge", forge) + DeleteUnusedAttacks("Spark", spark);

            foreach (ComboDefinition combo in new[] { forge, spark })
                foreach (string problem in combo.Validate())
                    Debug.LogWarning($"[ComboSetup] {combo.name}: {problem}", combo);
            Debug.Log($"[ComboSetup] Combos ready: Forge {forge.groundHits.Count} ground hits + launcher + {forge.airHits.Count} air hits, " +
                      $"Spark {spark.groundHits.Count} + launcher + {spark.airHits.Count}, in {AttackDir}/Forge and /Spark. " +
                      $"{deleted} unused attack asset(s) deleted. Assigned to Forge and Spark.");
        }

        // ------------------------------------------------------------------ building

        static string AttackPath(string character, string name) => $"{AttackDir}/{character}/SO_Attack_{character}_{name}.asset";

        static ComboDefinition CreateCharacter(CharacterSpec character)
        {
            SetKinds(character);
            var attacks = new Dictionary<AttackSpec, AttackDefinition>();
            foreach (AttackSpec spec in character.All)
                attacks[spec] = GetOrConvertAttack(character.Name, spec);

            string comboPath = $"{CombatDir}/SO_Combo_{character.Name}.asset";
            ComboDefinition combo = GetOrCreate<ComboDefinition>(comboPath, c => FillCombo(c, character, attacks));
            // The lists are the combo's shape, not tuning: always point them at these attacks. The charge per hit is tuning,
            // so it is only set when the combo is new or still had the old tree (no lists yet).
            bool converting = combo.groundHits.Count == 0;
            int charge = combo.chargePerHit;
            FillCombo(combo, character, attacks);
            if (!converting && !overwrite)
                combo.chargePerHit = charge;
            EditorUtility.SetDirty(combo);
            return combo;
        }

        static void FillCombo(ComboDefinition combo, CharacterSpec character, Dictionary<AttackSpec, AttackDefinition> attacks)
        {
            combo.groundHits = character.Ground.Select(spec => attacks[spec]).ToList();
            combo.launcher = attacks[character.Launcher];
            combo.airHits = character.Air.Select(spec => attacks[spec]).ToList();
            combo.chargePerHit = character.ChargePerHit;
            combo.RefreshSteps();
        }

        /// <summary>
        /// The attack for this hit: the existing one; otherwise the old per-clip attack renamed into it (so its tuning
        /// stays) with what the role decides; otherwise a new one with the starting values.
        /// </summary>
        static AttackDefinition GetOrConvertAttack(string character, AttackSpec spec)
        {
            string path = AttackPath(character, spec.Role);
            string oldPath = AttackPath(character, spec.Clip);
            var attack = AssetDatabase.LoadAssetAtPath<AttackDefinition>(path);
            bool oldExists = AssetDatabase.LoadAssetAtPath<AttackDefinition>(oldPath) != null;

            // An old asset that only has this hit's name (the original tree's generic "Launcher") while the per-clip attack
            // still exists: move it aside so the per-clip attack takes the name; the unused one is deleted at the end.
            // A role asset whose clip was changed later (new animations) has no per-clip attack left, so it is kept.
            if (attack != null && oldExists && attack.animationClip != spec.Clip)
            {
                string aside = Path.GetFileNameWithoutExtension(path) + "_Unused";
                string error = AssetDatabase.RenameAsset(path, aside);
                if (!string.IsNullOrEmpty(error))
                    Debug.LogError($"[ComboSetup] Couldn't move {path} aside: {error}");
                attack = AssetDatabase.LoadAssetAtPath<AttackDefinition>(path);
            }

            if (attack == null)
            {
                if (oldExists)
                {
                    string error = AssetDatabase.RenameAsset(oldPath, Path.GetFileNameWithoutExtension(path));
                    if (!string.IsNullOrEmpty(error))
                        Debug.LogError($"[ComboSetup] Couldn't rename {oldPath}: {error}");
                    attack = AssetDatabase.LoadAssetAtPath<AttackDefinition>(path);
                    if (attack != null)
                    {
                        ApplyRole(attack, spec);
                        EditorUtility.SetDirty(attack);
                        return attack;
                    }
                }
            }
            return GetOrCreate<AttackDefinition>(path, a => Fill(a, spec));
        }

        /// <summary>What a hit's place in the combo decides, whatever its tuning: its kind, when the next attack may start
        /// after a finisher, the shared hit-stop, and a new finisher's damage.</summary>
        static void ApplyRole(AttackDefinition a, AttackSpec spec)
        {
            a.kind = spec.Kind;
            a.animationClip = spec.Clip;
            a.hitStop = -1f; // SO_HitFeedback decides: short for normal hits, longer for the last one
            if (spec.IsLast)
                a.nextAttackAfter = a.recovery * 0.5f;
            if (spec.ForcesHit)
            {
                a.damage = spec.Damage;
                a.knockback = spec.Knockback;
            }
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
            a.groundMoveMultiplier = 0f; // planted while swinging: only the forward step moves him
            a.airMoveMultiplier = 0f;
            a.forwardStep = spec.Step;
            a.cameraShake = spec.Shake;
            a.dodgeCancelsRecovery = true;
            a.jumpCancelsRecovery = true;
            a.dodgeCancelsAnytime = true;
            a.jumpCancelsOutsideSwing = true;
            a.nextAttackAfter = spec.NextAfter;
            ApplyRole(a, spec);
        }

        /// <summary>
        /// Deletes the character's attack assets the combo doesn't use (the old per-clip and generic ones), with their .meta
        /// files. One that something else still points at is kept and reported instead.
        /// </summary>
        static int DeleteUnusedAttacks(string character, ComboDefinition combo)
        {
            var used = new HashSet<string>(combo.groundHits.Append(combo.launcher).Concat(combo.airHits)
                .Where(a => a != null).Select(AssetDatabase.GetAssetPath));
            string folder = $"{AttackDir}/{character}";
            var unused = AssetDatabase.FindAssets("t:AttackDefinition", new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => !used.Contains(path) && Path.GetFileName(path).StartsWith($"SO_Attack_{character}_"))
                .ToList();
            if (unused.Count == 0)
                return 0;

            HashSet<string> stillUsed = ReferencedElsewhere(unused);
            int deleted = 0;
            foreach (string path in unused)
            {
                if (stillUsed.Contains(path))
                {
                    Debug.LogWarning($"[ComboSetup] Kept {path}: something else still uses it.");
                    continue;
                }
                if (AssetDatabase.DeleteAsset(path))
                    deleted++;
            }
            return deleted;
        }

        /// <summary>Which of these assets a prefab, scene or other ScriptableObject in the project still points at.</summary>
        static HashSet<string> ReferencedElsewhere(List<string> paths)
        {
            var wanted = new HashSet<string>(paths);
            var found = new HashSet<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab t:Scene t:ScriptableObject", new[] { "Assets/_Project" }))
            {
                string owner = AssetDatabase.GUIDToAssetPath(guid);
                if (wanted.Contains(owner) || owner == ForgeComboPath || owner == SparkComboPath)
                    continue; // the combos were just pointed at the new attacks (their saved dependencies may lag behind)
                foreach (string dependency in AssetDatabase.GetDependencies(owner, false))
                    if (wanted.Contains(dependency))
                        found.Add(dependency);
            }
            return found;
        }

        /// <summary>
        /// The default combo for "Forge" or "Spark", built in memory (not saved): the same lists and starting values as the
        /// menu item. Used by the tests, so they check the rules, not someone's tuning.
        /// </summary>
        internal static ComboDefinition BuildInMemory(string character, out CombatTuning tuning)
        {
            tuning = ScriptableObject.CreateInstance<CombatTuning>();
            CharacterSpec spec = ForCharacter(character);
            SetKinds(spec);
            var attacks = new Dictionary<AttackSpec, AttackDefinition>();
            foreach (AttackSpec hit in spec.All)
            {
                var attack = ScriptableObject.CreateInstance<AttackDefinition>();
                attack.name = $"{character}_{hit.Role}";
                Fill(attack, hit);
                attacks[hit] = attack;
            }
            var combo = ScriptableObject.CreateInstance<ComboDefinition>();
            FillCombo(combo, spec, attacks);
            return combo;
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
            Debug.Log($"[ComboSetup] {done} enemy prefab(s) can now be launched and held (Walker, TrainingDummy).");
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
