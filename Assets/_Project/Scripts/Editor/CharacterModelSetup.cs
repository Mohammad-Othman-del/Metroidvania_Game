using System.Collections.Generic;
using System.IO;
using System.Linq;
using Metroidvania.Abilities;
using Metroidvania.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Art > Apply Spark Model: swaps the placeholder capsule (or an older model) in Spark.prefab
    /// for the 3D model in Art/Characters/Spark_v3. The model goes under the prefab's Visual child, so every gameplay
    /// component (movement, abilities, health, network) stays as it is. It also builds the clip controller from the
    /// FBX, adds the animation link and the clip effects, and sets the timings the clips need (Spark_timing_table.md).
    /// Safe to run again, e.g. after the FBX is re-exported. The same steps will work for Forge's model.
    /// </summary>
    public static class CharacterModelSetup
    {
        const string SparkPrefabPath = "Assets/_Project/Prefabs/Player/Spark.prefab";
        const string SparkModelPath = "Assets/_Project/Art/Characters/Spark_v3/Spark_v3.fbx";
        const string SparkControllerPath = "Assets/_Project/Art/Characters/Spark_v3/Spark_Clips.controller";
        const string TrailMaterialPath = "Assets/_Project/Art/Materials/Placeholder/M_DashTrail.mat";
        const string ModelName = "Model";

        // Spark is 1.90 m to the top of his head. The capsule matches it; its radius puts his origin 0.40 m from a wall
        // he clings to, where the wall clips expect it.
        const float SparkHeight = 1.9f;
        const float SparkRadius = 0.4f;

        // Clips that loop (the package's clip tool sets the same ones).
        static readonly string[] LoopingClips =
        {
            "Idle", "Idle_Empty", "Run", "Run_Empty", "Jump_Fall", "WallCling_Loop", "WallCling_Empty", "CutThrough_Hold",
            "PowerSurge_Hold1", "PowerSurge_Hold2", "PowerSurge_Hold3", "Downed_Loop",
            "AirSlam_H_Loop", "AirSlam_LH_Loop", "AirSlam_LLH_Loop", "AirSlam_LLLH_Loop",
        };

        // Turns the model to face +X (right), the facing every character starts with.
        // If she runs backwards, change this to -90 and run the tool again.
        const float SparkModelYaw = 90f;

        [MenuItem("Tools/Metroidvania/Art/Apply Spark Model")]
        static void ApplySparkModel() => ApplyModel(SparkPrefabPath, SparkModelPath, SparkHeight, SparkModelYaw);

        static void ApplyModel(string prefabPath, string modelPath, float height, float yaw)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null || AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
            {
                EditorUtility.DisplayDialog("Missing files", $"Need both {prefabPath} and {modelPath}.", "OK");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                Transform visual = root.transform.Find("Visual");
                if (visual == null)
                {
                    Debug.LogError($"[CharacterModelSetup] {prefabPath} has no Visual child.");
                    return;
                }

                // Replace an earlier copy of the model, if this was run before.
                Transform old = visual.Find(ModelName);
                if (old != null)
                    Object.DestroyImmediate(old.gameObject);

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, visual);
                instance.name = ModelName;
                instance.transform.localPosition = Vector3.zero; // the model's origin is on the ground between the feet
                instance.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                instance.transform.localScale = Vector3.one;

                // An older model's electric arc (v3 has none): only shown while the cutter is powered.
                Transform arc = FindDeep(instance.transform, "Arc_Mesh");
                if (arc != null && arc.TryGetComponent(out Renderer arcRenderer))
                {
                    arc.gameObject.SetActive(true);
                    arcRenderer.enabled = false;
                }

                bool animated = SetUpAnimation(root, instance);

                // Hide the placeholder capsule and its nose.
                foreach (string placeholder in new[] { "Body", "FacingIndicator" })
                {
                    Transform t = visual.Find(placeholder);
                    if (t != null)
                        t.gameObject.SetActive(false);
                }

                // A 3D model turns around instead of being mirrored. With its animator, the animator turns it.
                var controllerSo = new SerializedObject(root.GetComponent<PlayerController>());
                controllerSo.FindProperty("turnToFace").boolValue = !animated;
                controllerSo.FindProperty("modelTurnsItself").boolValue = animated;
                controllerSo.ApplyModifiedPropertiesWithoutUndo();

                // Movement capsule, hurtbox and camera height follow the model's height.
                var capsule = root.GetComponent<CapsuleCollider>();
                capsule.height = height;
                capsule.radius = SparkRadius;
                capsule.center = new Vector3(0f, height * 0.5f, 0f);
                CombatSetup.SyncHurtbox(root);
                var follow = root.GetComponent<CameraFollowTarget>();
                if (follow != null)
                {
                    var followSo = new SerializedObject(follow);
                    followSo.FindProperty("height").floatValue = height * 0.75f;
                    followSo.ApplyModifiedPropertiesWithoutUndo();
                }

                // The hit flash and blink colour the model now.
                if (root.TryGetComponent(out Metroidvania.Combat.HitFlash _))
                    CombatSetup.AddHitFlash(root, true, CombatSetup.CharacterRenderers(root));

                if (animated)
                    ApplyClipTimings(root);

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[CharacterModelSetup] {prefabPath} now uses {modelPath}. Scenes using the prefab update automatically.");
        }

        /// <summary>
        /// Plays the model's clips: Spark_Animator on its Animator, SparkAnimator to pick and blend them, and
        /// SparkAnimationLink on the character to feed it the real movement. Returns false if the controller
        /// asset is missing (the model then just stands in its rest pose).
        /// </summary>
        static bool SetUpAnimation(GameObject root, GameObject model)
        {
            RuntimeAnimatorController controllerAsset = BuildClipController(SparkModelPath, SparkControllerPath);
            if (controllerAsset == null)
            {
                Debug.LogWarning($"[CharacterModelSetup] No clips found in {SparkModelPath}: the model won't animate.");
                return false;
            }

            if (!model.TryGetComponent(out Animator animator))
                animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controllerAsset;
            animator.applyRootMotion = false; // the movement code moves her, the clips stay in place

            if (!model.TryGetComponent(out SparkAnimator sparkAnimator))
                sparkAnimator = model.AddComponent<SparkAnimator>();

            // Match the clips to her movement settings: jump speed picks the rise/apex/fall pose, dash time
            // how long the dash pose holds.
            MovementSettings settings = root.GetComponent<PlayerController>().Settings;
            var animatorSo = new SerializedObject(sparkAnimator);
            if (settings != null)
            {
                animatorSo.FindProperty("jumpSpeed").floatValue = settings.JumpVelocity;
                animatorSo.FindProperty("dashTime").floatValue = settings.dodgeDuration;
            }
            // The sword's tip lies on the same floors he walks on.
            if (root.TryGetComponent(out CharacterMotor motor))
                animatorSo.FindProperty("groundLayers").intValue = motor.FloorLayers.value;
            animatorSo.ApplyModifiedPropertiesWithoutUndo();

            if (!root.TryGetComponent(out SparkAnimationLink link))
                link = root.AddComponent<SparkAnimationLink>();
            var linkSo = new SerializedObject(link);
            linkSo.FindProperty("model").objectReferenceValue = sparkAnimator;
            linkSo.ApplyModifiedPropertiesWithoutUndo();

            // The clip effects (trails, sparks, dust), on every machine.
            if (!root.TryGetComponent(out SparkEffects effects))
                effects = root.AddComponent<SparkEffects>();
            var effectsSo = new SerializedObject(effects);
            effectsSo.FindProperty("model").objectReferenceValue = sparkAnimator;
            effectsSo.FindProperty("trailMaterial").objectReferenceValue = TrailMaterial();
            effectsSo.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        /// <summary>
        /// One Animator state per clip in the FBX, named like the clip, no transitions (SparkAnimator does the blending),
        /// and the looping clips set to loop. Built from this FBX only, next to it.
        /// </summary>
        static AnimatorController BuildClipController(string fbxPath, string controllerPath)
        {
            if (AssetImporter.GetAtPath(fbxPath) is not ModelImporter importer)
                return null;
            List<ModelImporterClipAnimation> clipSettings = importer.clipAnimations.ToList();
            bool changed = false;
            foreach (ModelImporterClipAnimation take in importer.defaultClipAnimations)
                if (!clipSettings.Any(c => c.takeName == take.takeName))
                {
                    clipSettings.Add(take);
                    changed = true;
                }
            foreach (ModelImporterClipAnimation clip in clipSettings)
                if (LoopingClips.Contains(clip.name) && !clip.loopTime)
                {
                    clip.loopTime = true;
                    changed = true;
                }
            if (changed)
            {
                importer.clipAnimations = clipSettings.ToArray();
                importer.SaveAndReimport();
            }

            List<AnimationClip> clips = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview")).OrderBy(c => c.name).ToList();
            if (clips.Count == 0)
                return null;

            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(controllerPath));
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            }
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            foreach (ChildAnimatorState s in machine.states)
                if (!clips.Any(c => c.name == s.state.name))
                    machine.RemoveState(s.state);
            int i = 0;
            foreach (AnimationClip clip in clips)
            {
                AnimatorState state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == clip.name)
                                      ?? machine.AddState(clip.name, new Vector3(260 + 240 * (i / 14), 50 * (i % 14), 0));
                state.motion = clip;
                i++;
                if (clip.name == "Idle")
                    machine.defaultState = state;
            }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            Debug.Log($"[CharacterModelSetup] {clips.Count} clips in {controllerPath}.");
            return controller;
        }

        /// <summary>
        /// The timings Spark's clips are made for (Spark_timing_table.md): hit stagger, wall-jump coil, Air Dash wind-up,
        /// Cut Through charge, get-up and respawn wait. New fields already default to these; this sets the ones the prefab
        /// had saved with older values.
        /// </summary>
        static void ApplyClipTimings(GameObject root)
        {
            var controller = root.GetComponent<PlayerController>();
            SetFloat(controller, "getUpTime", 2.0f); // the get-up clip stands him up at 2.0 s

            MovementSettings settings = controller.Settings;
            if (settings != null && AssetDatabase.Contains(settings))
            {
                var so = new SerializedObject(settings);
                so.FindProperty("hurtStunTime").floatValue = 0.2f;      // light hit: he can act again at 0.20
                so.FindProperty("heavyHurtStunTime").floatValue = 0.5f; // heavy hit: 0.50
                so.FindProperty("wallJumpWindup").floatValue = 0.2f;    // feet leave the wall at 0.20
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(settings);
            }

            if (root.TryGetComponent(out PlayerLife life))
                SetFloat(life, "respawnDelay", 1.8f); // dying from lying down takes 1.7 s
            if (root.TryGetComponent(out AirDashAbility airDash))
            {
                SetFloat(airDash, "speed", 30f);
                SetFloat(airDash, "duration", 0.24f);
                SetFloat(airDash, "windup", 0.12f);
            }
            if (root.TryGetComponent(out CutThroughAbility cut))
            {
                SetFloat(cut, "chargeTime", 0.8f);
                SetFloat(cut, "fireDelay", 0.317f);  // the wave leaves the sword 0.317 s into the slash
                SetFloat(cut, "afterFire", 0.983f);  // the rest of the 1.30 s slash
                SetFloat(cut, "waveHeight", 3.2f);
            }
            if (root.TryGetComponent(out SpikeThrowAbility throwing))
            {
                SetFloat(throwing, "releaseAt", 0.38f); // the sword leaves his hand
                SetFloat(throwing, "cancelFrom", 0.48f);
            }
        }

        static void SetFloat(Object target, string property, float value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(property);
            if (p == null)
            {
                Debug.LogWarning($"[CharacterModelSetup] {target.GetType().Name} has no '{property}'.");
                return;
            }
            p.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static Material TrailMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(TrailMaterialPath);
            if (material != null)
                return material;
            Directory.CreateDirectory(Path.GetDirectoryName(TrailMaterialPath));
            material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            material.SetColor("_BaseColor", Color.white);
            AssetDatabase.CreateAsset(material, TrailMaterialPath);
            return material;
        }

        static Transform FindDeep(Transform parent, string name)
        {
            foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
                if (child.name == name)
                    return child;
            return null;
        }
    }
}
