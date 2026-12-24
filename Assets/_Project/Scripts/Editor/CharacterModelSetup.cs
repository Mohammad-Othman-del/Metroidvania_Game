using Metroidvania.Player;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Art > Apply Spark Model: swaps the placeholder capsule in Spark.prefab for the
    /// 3D model in Art/Characters/Spark. The model goes under the prefab's Visual child, so every gameplay
    /// component (movement, abilities, health, network) stays as it is. Safe to run again, e.g. after the
    /// FBX is re-exported. The same steps will work for Forge's model.
    /// </summary>
    public static class CharacterModelSetup
    {
        const string SparkPrefabPath = "Assets/_Project/Prefabs/Player/Spark.prefab";
        const string SparkModelPath = "Assets/_Project/Art/Characters/Spark/Spark.fbx";
        const string SparkControllerPath = "Assets/_Project/Art/Characters/Spark/Spark_Animator.controller";
        const string ModelName = "Model";

        // Spark is 1.90 m to the top of her head (model README). The capsule matches it.
        const float SparkHeight = 1.9f;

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

                // The electric arc is only shown while the cutter is powered (README). Its object stays active
                // and only the renderer is off, so SparkAnimator.SetPower(true) can show it as an effect later.
                Transform arc = FindDeep(instance.transform, "Arc_Mesh");
                if (arc != null && arc.TryGetComponent(out Renderer arcRenderer))
                {
                    arc.gameObject.SetActive(true);
                    arcRenderer.enabled = false;
                }
                else
                    Debug.LogWarning("[CharacterModelSetup] No Arc_Mesh found in the model; nothing to switch off.");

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
            var controllerAsset = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SparkControllerPath);
            if (controllerAsset == null)
            {
                Debug.LogWarning($"[CharacterModelSetup] {SparkControllerPath} not found: the model won't animate.");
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
            animatorSo.ApplyModifiedPropertiesWithoutUndo();

            if (!root.TryGetComponent(out SparkAnimationLink link))
                link = root.AddComponent<SparkAnimationLink>();
            var linkSo = new SerializedObject(link);
            linkSo.FindProperty("model").objectReferenceValue = sparkAnimator;
            linkSo.ApplyModifiedPropertiesWithoutUndo();
            return true;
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
