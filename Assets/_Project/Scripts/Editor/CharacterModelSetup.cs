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

                // The electric arc is only shown while the cutter is powered (README).
                Transform arc = FindDeep(instance.transform, "Arc_Mesh");
                if (arc != null)
                    arc.gameObject.SetActive(false);

                // Hide the placeholder capsule and its nose.
                foreach (string placeholder in new[] { "Body", "FacingIndicator" })
                {
                    Transform t = visual.Find(placeholder);
                    if (t != null)
                        t.gameObject.SetActive(false);
                }

                // A 3D model turns around instead of being mirrored.
                var controllerSo = new SerializedObject(root.GetComponent<PlayerController>());
                controllerSo.FindProperty("turnToFace").boolValue = true;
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

        static Transform FindDeep(Transform parent, string name)
        {
            foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
                if (child.name == name)
                    return child;
            return null;
        }
    }
}
