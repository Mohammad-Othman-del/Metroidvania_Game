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
    /// Tools > Metroidvania > Combat > Create Combo Assets: one attack per combo step for each character, both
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
            public float NextAfter = -1f;               // seconds into recovery; -1 = the shared share
            public bool DodgeAnytime, JumpOutsideSwing; // Spark's cancels
        }

        /// <summary>
        /// Forge: one attack per combo step, named after his clips, with the timings, forward steps and reach from
        /// Forge_timing_table.md. He never moves while he swings (ground or air move 0): only the forward step moves him.
        /// </summary>
        static List<AttackSpec> ForgeAttacks()
        {
            var list = new List<AttackSpec>();

            // Kinds of hit, for damage, knockback and feel.
            void Light(string clip, float s, float a, float r, float step, float reach, float h0, float h1, float knock = 4f) =>
                list.Add(Spec(clip, s, a, r, step, 2, knock, ForgeBox(reach, h0, h1), -1f, -1f));
            void Heavy(string clip, float s, float a, float r, float step, float reach, float h0, float h1) =>
                list.Add(Spec(clip, s, a, r, step, 4, 7f, ForgeBox(reach, h0, h1), 0.09f, 0.28f));
            void LightFinisher(string clip, float s, float a, float r, float step, float reach, float h0, float h1) =>
                list.Add(Spec(clip, s, a, r, step, 3, 10f, ForgeBox(reach, h0, h1), 0.11f, 0.38f));
            void HeavyFinisher(string clip, float s, float a, float r, float step, float reach, float h0, float h1, float back = 0f) =>
                list.Add(Spec(clip, s, a, r, step, 6, 13f, ForgeBox(reach, h0, h1, back), 0.14f, 0.55f));

            //            clip          startup active recovery step  reach  height (Forge_timing_table.md)
            Light("Atk_L",              0.20f, 0.15f, 0.44f, 0.32f, 1.70f, 0.70f, 1.35f);
            Light("Atk_LL",             0.20f, 0.15f, 0.44f, 0.20f, 1.85f, 0.70f, 1.40f);
            Light("Atk_LLL",            0.20f, 0.15f, 0.44f, 0.32f, 1.50f, 0.95f, 1.05f);
            LightFinisher("Atk_LLLL",   0.42f, 0.23f, 0.82f, 0.50f, 1.65f, 0.70f, 1.40f);
            HeavyFinisher("Atk_LLLH",   0.54f, 0.25f, 0.95f, 0.46f, 1.85f, 0.55f, 1.45f);
            Heavy("Atk_LLH",            0.34f, 0.19f, 0.60f, 0.34f, 1.70f, 0.45f, 2.35f);
            LightFinisher("Atk_LLHL",   0.42f, 0.23f, 0.82f, 0.36f, 1.15f, 1.15f, 2.80f);
            Heavy("Atk_LH",             0.34f, 0.19f, 0.60f, 0.36f, 1.50f, 0.85f, 0.95f);
            Light("Atk_LHL",            0.42f, 0.23f, 0.82f, 0.30f, 1.35f, 1.65f, 1.75f, knock: 2.5f); // light knockback: L H L L must connect
            LightFinisher("Atk_LHLL",   0.56f, 0.23f, 0.90f, 0.72f, 2.00f, 0.50f, 2.40f);
            HeavyFinisher("Atk_LHH",    0.66f, 0.35f, 0.95f, 0.30f, 1.80f, 1.45f, 1.55f, back: 1.60f); // all the way round
            Heavy("Atk_H",              0.34f, 0.19f, 0.60f, 0.36f, 1.65f, 1.25f, 1.60f);
            Heavy("Atk_HH",             0.34f, 0.19f, 0.60f, 0.34f, 1.55f, 1.40f, 1.90f);
            HeavyFinisher("Atk_HHH",    0.56f, 0.25f, 0.95f, 0.34f, 1.30f, 0.35f, 2.35f);
            Light("Atk_HHL",            0.20f, 0.15f, 0.44f, 0.24f, 1.80f, 0.50f, 0.80f);
            Light("Atk_HHLL",           0.20f, 0.15f, 0.44f, 0.24f, 1.45f, 0.95f, 2.00f);
            LightFinisher("Atk_HHLLL",  0.54f, 0.23f, 0.88f, 0.55f, 1.50f, 0.90f, 2.40f);
            HeavyFinisher("Atk_HHLLH",  0.62f, 0.25f, 0.95f, 0.40f, 1.80f, 0.35f, 2.50f);

            list.Add(Spec("Atk_Launcher", 0.34f, 0.19f, 0.60f, 0.30f, 3, 0f, ForgeBox(1.20f, 0.65f, 2.65f), 0.09f, 0.28f, AttackKind.Launcher));

            void AirLight(string clip, float s, float a, float r, float reach, float h0, float h1) =>
                list.Add(Spec(clip, s, a, r, 0f, 2, 1f, ForgeBox(reach, h0, h1), -1f, -1f, AttackKind.AirHold));
            AirLight("AirAtk_L",   0.20f, 0.15f, 0.38f, 1.90f, 0.85f, 1.45f);
            AirLight("AirAtk_LL",  0.24f, 0.17f, 0.38f, 1.70f, 1.40f, 1.60f);
            AirLight("AirAtk_LLL", 0.26f, 0.17f, 0.38f, 1.25f, 0.70f, 2.75f);
            AttackSpec airFinisher = Spec("AirAtk_LLLL", 0.60f, 0.23f, 0.82f, 0f, 3, 12f, ForgeBox(1.85f, 1.45f, 1.85f), 0.11f, 0.38f, AttackKind.AirKnockAway);
            airFinisher.KnockbackUp = 4f;
            list.Add(airFinisher);

            // The four slams: startup, then a dive until landing (active is only a safety limit), then the landing recovery.
            void Slam(string clip, float s, float land, float front, float back) =>
                list.Add(Spec(clip, s, 1.5f, land, 0f, 5, 0f, HitBox(front + 0.2f, 0f, 1.1f, back + 0.2f), 0.15f, 0.6f, AttackKind.AirSlam));
            Slam("AirSlam_H",    0.34f, 0.70f, 0.95f, 0.4f);
            Slam("AirSlam_LH",   0.40f, 0.70f, 1.00f, 0.4f);
            Slam("AirSlam_LLH",  0.42f, 0.86f, 1.20f, 1.0f); // the whole body
            Slam("AirSlam_LLLH", 0.59f, 0.80f, 1.30f, 0.4f);

            // When the next attack may start comes from the clips (light 0.14 into the recovery, heavy 0.24, L H L 0.26;
            // finishers wait for the whole clip). He can dash out of any attack at any moment, and jump outside the swing.
            foreach (AttackSpec spec in list)
            {
                spec.NextAfter = ForgeAnimator.NextAttackAt(spec.Name, spec.Startup, spec.Active, spec.Recovery) - spec.Startup - spec.Active;
                spec.DodgeAnytime = true;
                spec.JumpOutsideSwing = true;
            }
            return list;
        }

        /// <summary>
        /// Forge's reach table gives the front of the fist; his gauntlets are thick, so the box is 0.20 m bigger all round. It
        /// always reaches down to 0.90 m, so a high punch still catches a small enemy (the Walker is 1.6 m tall).
        /// </summary>
        static (Vector2 center, Vector2 size) ForgeBox(float reach, float h0, float h1, float back = 0f) =>
            HitBox(reach + 0.2f, Mathf.Min(h0, 1.1f), h1, back > 0f ? back + 0.2f : 0f); // HitBox adds the 0.20 up and down

        /// <summary>
        /// Spark: one attack per combo step, named after his clips (Spark_v3), with the timings, forward steps and reach
        /// from Spark_timing_table.md. He never moves while he swings (ground or air move 0): only the forward step moves him.
        /// </summary>
        static List<AttackSpec> SparkAttacks()
        {
            var list = new List<AttackSpec>();

            // Kinds of hit, for damage, knockback and feel (the same split as before).
            void Light(string clip, float s, float a, float r, float step, float reach, float h0, float h1, float knock = 3.5f) =>
                list.Add(Spec(clip, s, a, r, step, 1, knock, HitBox(reach, h0, h1), -1f, -1f));
            void Heavy(string clip, float s, float a, float r, float step, float reach, float h0, float h1) =>
                list.Add(Spec(clip, s, a, r, step, 2, 6f, HitBox(reach, h0, h1), 0.07f, 0.2f));
            void LightFinisher(string clip, float s, float a, float r, float step, float reach, float h0, float h1) =>
                list.Add(Spec(clip, s, a, r, step, 2, 9f, HitBox(reach, h0, h1), 0.09f, 0.3f));
            void HeavyFinisher(string clip, float s, float a, float r, float step, float reach, float h0, float h1, float back = 0f) =>
                list.Add(Spec(clip, s, a, r, step, 3, 11f, HitBox(reach, h0, h1, back), 0.12f, 0.42f));

            //            clip          startup active recovery step  reach  height (Spark_timing_table.md, with the sword)
            Light("Atk_L",              0.15f, 0.13f, 0.36f, 0.42f, 1.65f, 0.00f, 2.70f);
            Light("Atk_LL",             0.15f, 0.13f, 0.36f, 0.45f, 1.95f, 0.00f, 3.05f);
            Light("Atk_LLL",            0.15f, 0.13f, 0.36f, 0.42f, 1.90f, 0.90f, 1.70f);
            LightFinisher("Atk_LLLL",   0.52f, 0.20f, 0.70f, 0.80f, 2.40f, 0.90f, 1.15f);
            HeavyFinisher("Atk_LLLH",   0.42f, 0.22f, 0.80f, 0.60f, 1.20f, 0.40f, 2.35f);
            Heavy("Atk_LLH",            0.26f, 0.16f, 0.50f, 0.65f, 1.05f, 1.20f, 1.45f);
            LightFinisher("Atk_LLHL",   0.34f, 0.20f, 0.70f, 0.50f, 1.90f, 0.10f, 3.15f);
            Heavy("Atk_LH",             0.26f, 0.16f, 0.50f, 0.60f, 0.95f, 0.50f, 2.40f);
            Light("Atk_LHL",            0.34f, 0.20f, 0.70f, 0.50f, 1.85f, 0.00f, 2.85f, knock: 2f); // light knockback: L H L L must connect
            LightFinisher("Atk_LHLL",   0.54f, 0.22f, 0.70f, 0.70f, 2.40f, 1.05f, 1.95f);
            HeavyFinisher("Atk_LHH",    0.42f, 0.22f, 0.80f, 0.45f, 1.50f, 0.80f, 1.85f);
            Heavy("Atk_H",              0.26f, 0.16f, 0.50f, 0.65f, 1.05f, 1.00f, 1.75f);
            Heavy("Atk_HH",             0.26f, 0.16f, 0.50f, 0.45f, 0.95f, 1.15f, 1.85f);
            HeavyFinisher("Atk_HHH",    0.52f, 0.28f, 0.80f, 0.00f, 1.30f, 0.00f, 0.55f, back: 1.15f); // a low ring, front and back
            Light("Atk_HHL",            0.15f, 0.13f, 0.36f, 0.45f, 1.95f, 0.50f, 0.75f);
            Light("Atk_HHLL",           0.15f, 0.13f, 0.36f, 0.45f, 1.70f, 0.45f, 2.60f);
            LightFinisher("Atk_HHLLL",  0.54f, 0.20f, 0.70f, 0.55f, 1.05f, 0.00f, 2.85f);
            HeavyFinisher("Atk_HHLLH",  0.62f, 0.22f, 0.80f, 0.00f, 1.40f, 0.45f, 2.15f);

            list.Add(Spec("Atk_Launcher", 0.26f, 0.16f, 0.50f, 0.25f, 2, 0f, HitBox(1.05f, 0.45f, 2.75f), 0.07f, 0.2f, AttackKind.Launcher));

            void AirLight(string clip, float s, float a, float r, float reach, float h0, float h1, float back = 0f) =>
                list.Add(Spec(clip, s, a, r, 0f, 1, 1f, HitBox(reach, h0, h1, back), -1f, -1f, AttackKind.AirHold));
            AirLight("AirAtk_L",   0.15f, 0.13f, 0.32f, 2.25f, 1.10f, 1.85f);
            AirLight("AirAtk_LL",  0.23f, 0.17f, 0.32f, 2.05f, 1.55f, 1.70f, back: 2.05f); // a full ring: both sides
            AirLight("AirAtk_LLL", 0.25f, 0.15f, 0.32f, 1.60f, 0.30f, 3.25f);
            AttackSpec airFinisher = Spec("AirAtk_LLLL", 0.48f, 0.20f, 0.70f, 0f, 2, 10f, HitBox(2.10f, 0.35f, 2.85f), 0.09f, 0.3f, AttackKind.AirKnockAway);
            airFinisher.KnockbackUp = 4f;
            list.Add(airFinisher);

            // The four slams: startup, then a dive until landing (active is only a safety limit), then the landing recovery.
            var slamBox = (new Vector2(0.2f, 0.45f), new Vector2(1.5f, 1.2f));
            list.Add(Spec("AirSlam_H",    0.28f, 1.5f, 0.55f, 0f, 3, 0f, slamBox, 0.13f, 0.5f, AttackKind.AirSlam));
            list.Add(Spec("AirSlam_LH",   0.38f, 1.5f, 0.55f, 0f, 3, 0f, slamBox, 0.13f, 0.5f, AttackKind.AirSlam));
            list.Add(Spec("AirSlam_LLH",  0.36f, 1.5f, 0.60f, 0f, 3, 0f, slamBox, 0.13f, 0.5f, AttackKind.AirSlam));
            list.Add(Spec("AirSlam_LLLH", 0.42f, 1.5f, 0.65f, 0f, 3, 0f, slamBox, 0.13f, 0.5f, AttackKind.AirSlam));

            // Spark's clips decide when the next attack may start (light 0.10 into the recovery, heavy 0.18, L H L 0.20;
            // finishers wait for the whole clip), and he can dash out of any attack at any moment and jump out of it
            // outside the swing.
            foreach (AttackSpec spec in list)
            {
                spec.NextAfter = SparkAnimator.NextAttackAt(spec.Name, spec.Startup, spec.Active, spec.Recovery) - spec.Startup - spec.Active;
                spec.DodgeAnytime = true;
                spec.JumpOutsideSwing = true;
            }
            return list;
        }

        static AttackSpec Spec(string name, float startup, float active, float recovery, float step, int damage, float knockback,
            (Vector2 center, Vector2 size) box, float hitStop, float shake, AttackKind kind = AttackKind.Normal) => new()
        {
            Name = name, Startup = startup, Active = active, Recovery = recovery, Step = step, Damage = damage, Knockback = knockback,
            Center = box.center, Size = box.size, HitStop = hitStop, Shake = shake, Kind = kind, GroundMove = 0f, AirMove = 0f,
        };

        /// <summary>
        /// A hitbox from the reach table: forward reach and the height band of the live hit, in metres from Spark's feet.
        /// It starts just in front of his body (or behind him for moves that hit both sides) and is padded a little up and
        /// down, so a band of a few centimetres still catches an enemy.
        /// </summary>
        static (Vector2 center, Vector2 size) HitBox(float reach, float h0, float h1, float back = 0f)
        {
            float x0 = back > 0f ? -back : 0.25f, x1 = reach;
            float y0 = Mathf.Max(0f, h0 - 0.2f), y1 = h1 + 0.2f;
            if (y1 - y0 < 0.6f)
            {
                float mid = (y0 + y1) * 0.5f;
                y0 = Mathf.Max(0f, mid - 0.3f);
                y1 = y0 + 0.6f;
            }
            return (new Vector2((x0 + x1) * 0.5f, (y0 + y1) * 0.5f), new Vector2(x1 - x0, y1 - y0));
        }

        // ------------------------------------------------------------------ combo trees

        /// <summary>Ground steps: (id, kind of attack, next on Light, next on Heavy, ends combo). "" = not part of the combo.</summary>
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
            Debug.Log($"[ComboSetup] Combo assets ready: one attack per step in {AttackDir}/Forge and /Spark, " +
                      $"SO_Combo_Forge and SO_Combo_Spark in {CombatDir}, shared {TuningPath}. Assigned to Forge and Spark.");
        }

        /// <summary>
        /// Gives every step of Forge's combos its own attack, made for his clips (part of Art > Apply Forge Model). His combo asset
        /// is only rebuilt while it still uses the old shared attacks, so tuning done afterwards is kept. Spark isn't touched.
        /// </summary>
        internal static void UseForgeClipAttacks()
        {
            ComboDefinition combo = CreateCharacter("Forge", ForgeAttacks(), out Dictionary<string, AttackDefinition> attacks);
            if (combo.groundSteps.Exists(step => step.id == "L" && step.attack != null && step.attack.animationClip == "Atk_L"))
                return;
            FillTrees(combo, attacks);
            EditorUtility.SetDirty(combo);
            Debug.Log("[ComboSetup] SO_Combo_Forge now plays one attack per step, timed for his clips.");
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

        static ComboDefinition CreateCharacter(string character, List<AttackSpec> specs) => CreateCharacter(character, specs, out _);

        static ComboDefinition CreateCharacter(string character, List<AttackSpec> specs, out Dictionary<string, AttackDefinition> made)
        {
            var attacks = made = new Dictionary<string, AttackDefinition>();
            foreach (AttackSpec spec in specs)
                attacks[spec.Name] = GetOrCreate<AttackDefinition>($"{AttackDir}/{character}/SO_Attack_{character}_{spec.Name}.asset",
                    a => Fill(a, spec));

            return GetOrCreate<ComboDefinition>($"{CombatDir}/SO_Combo_{character}.asset", combo => FillTrees(combo, attacks));
        }

        /// <summary>
        /// Which attack a step plays: every step has its own, named after its clip. "LLH" plays Atk_LLH, "W+H" Atk_Launcher,
        /// "Air LL" AirAtk_LL, "Air LH" AirSlam_LH. (The attack in the tree tables only says what kind of step it is.)
        /// </summary>
        static string AttackFor(string stepId, string kind)
        {
            if (stepId == "W+H")
                return "Atk_Launcher";
            if (stepId.StartsWith("Air "))
                return (kind == "AirSlam" ? "AirSlam_" : "AirAtk_") + stepId.Substring(4);
            return "Atk_" + stepId;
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
                    attack = attacks[AttackFor(row.id, row.attack)],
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
            a.dodgeCancelsAnytime = spec.DodgeAnytime;
            a.jumpCancelsOutsideSwing = spec.JumpOutsideSwing;
            a.nextAttackAfter = spec.NextAfter;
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
