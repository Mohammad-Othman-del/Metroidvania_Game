using System.Collections.Generic;
using System.Linq;
using Metroidvania.Combat;
using Metroidvania.Enemies;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Art > Apply Enemy Models: puts the DOCK-07 models on the enemy prefabs (Line Worker = Walker.prefab,
    /// Rivet Gunner, Inspection Drone, Sentry Turret, Cargo Claw) and builds their clip controllers. Only the looks change: AI, colliders,
    /// hitboxes, health and network stay as they are, and every scene using the prefabs updates by itself. Safe to run again.
    /// </summary>
    public static class EnemyModelSetup
    {
        const string Art = "Assets/_Project/Art/Characters/";
        const string ModelName = "Model", WallModelName = "Model_Wall";

        [MenuItem("Tools/Metroidvania/Art/Apply Enemy Models")]
        internal static void Apply()
        {
            int done = 0;
            done += On("Walker", LineWorker);
            done += On("RivetGunner", RivetGunner);
            done += On("InspectionDrone", InspectionDrone);
            done += On("SentryTurret", SentryTurret);
            done += On("CargoClaw", CargoClaw);
            AssetDatabase.SaveAssets();
            Debug.Log($"[EnemyModelSetup] {done} of 5 enemies have their model.");
        }

        // ------------------------------------------------------------------ each enemy

        static bool LineWorker(GameObject root)
        {
            LineWorkerClipSetup.BuildMenu();
            GameObject model = AddAnimated<LineWorkerAnimator>("LineWorker/LineWorker.fbx", "LineWorker/LineWorker_Clips.controller", root, ModelName);
            if (model == null)
                return false;
            EnemySetup.Edit(model.GetComponent<LineWorkerAnimator>(), so =>
            {
                so.FindProperty("swingWarning").floatValue = Data(root).TelegraphTime;
                so.FindProperty("rushWarning").floatValue = Data(root).TelegraphTime;
                so.FindProperty("wrenchAlert").objectReferenceValue = Mat("LineWorker/Materials/M_LineWorker_Wrench_Alert.mat");
            });
            Transform visual = root.transform.Find("Visual"), still = visual.Find($"Body/{ModelName}");
            if (still != null)
                Object.DestroyImmediate(still.gameObject); // the model without clips that stood here before
            Hide(visual);
            EnemySetup.Edit(root.GetComponentInChildren<HitboxVisual>(true), so => so.FindProperty("slash").objectReferenceValue = null); // no red box: the wrench shows the hit
            Link(root, model, null, null);
            return true;
        }

        static bool RivetGunner(GameObject root)
        {
            RivetGunnerClipSetup.BuildMenu();
            GameObject model = AddAnimated<RivetGunnerAnimator>("RivetGunner/RivetGunner.fbx", "RivetGunner/RivetGunner_Clips.controller", root, ModelName);
            if (model == null)
                return false;
            EnemySetup.Edit(model.GetComponent<RivetGunnerAnimator>(), so =>
            {
                so.FindProperty("warningTime").floatValue = Data(root).TelegraphTime;
                so.FindProperty("barrelAlert").objectReferenceValue = Mat("RivetGunner/Materials/M_RivetGunner_Barrel_Alert.mat");
            });
            Transform visual = root.transform.Find("Visual");
            Hide(visual);
            Link(root, model, null, visual.Find("Gun"));
            return true;
        }

        static bool InspectionDrone(GameObject root)
        {
            InspectionDroneClipSetup.BuildMenu();
            GameObject model = AddAnimated<InspectionDroneAnimator>("InspectionDrone/InspectionDrone.fbx",
                "InspectionDrone/InspectionDrone_Clips.controller", root, ModelName);
            if (model == null)
                return false;
            model.transform.localPosition = new Vector3(0f, 0.35f, 0f); // the middle of its capsule
            EnemySetup.Edit(model.GetComponent<InspectionDroneAnimator>(), so => so.FindProperty("warningTime").floatValue = Data(root).TelegraphTime);
            Transform visual = root.transform.Find("Visual");
            Hide(visual);
            EnemySetup.Edit(Link(root, model, null, visual.Find("ScanBeam")), so =>
            {
                Fill(so.FindProperty("calmMaterials"), Mat("InspectionDrone/Materials/M_Drone_Lens.mat"), Mat("InspectionDrone/Materials/M_Drone_ScanBeam.mat"));
                Fill(so.FindProperty("alertMaterials"), Mat("InspectionDrone/Materials/M_Drone_Lens_Alert.mat"), Mat("InspectionDrone/Materials/M_Drone_ScanBeam_Alert.mat"));
            });
            return true;
        }

        /// <summary>Each turret in a scene picks its own mount, so the prefab has both models and the link shows the right one in the game.</summary>
        static bool SentryTurret(GameObject root)
        {
            SentryTurretClipSetup.BuildMenu();
            const string controller = "SentryTurret/SentryTurret_Clips.controller";
            GameObject ceiling = AddAnimated<SentryTurretAnimator>("SentryTurret/SentryTurret_Ceiling.fbx", controller, root, ModelName);
            GameObject wall = AddAnimated<SentryTurretAnimator>("SentryTurret/SentryTurret_Wall.fbx", controller, root, WallModelName);
            if (ceiling == null || wall == null)
                return false;
            foreach (GameObject model in new[] { ceiling, wall })
            {
                EnemySetup.Edit(model.GetComponent<SentryTurretAnimator>(), so =>
                {
                    so.FindProperty("warningTime").floatValue = Data(root).TelegraphTime;
                    so.FindProperty("recoverTime").floatValue = Data(root).RecoverTime;
                    so.FindProperty("barrelAlert").objectReferenceValue = Mat("SentryTurret/Materials/M_Turret_Barrel_Alert.mat");
                });
                model.SetActive(false);
            }
            Transform plate = root.transform.Find("Plate"), head = root.transform.Find("Head");
            EnemySetup.Edit(Link(root, ceiling, wall, head.Find("Barrel")), so => Fill(so.FindProperty("hideInGame"),
                plate.GetComponentsInChildren<Renderer>(true).Concat(head.GetComponentsInChildren<Renderer>(true)).ToArray<Object>()));
            return true;
        }

        static bool CargoClaw(GameObject root)
        {
            CargoClawClipSetup.BuildMenu();
            GameObject model = AddAnimated<CargoClawAnimator>("CargoClaw/CargoClaw.fbx", "CargoClaw/CargoClaw_Clips.controller", root, ModelName);
            if (model == null)
                return false;
            model.transform.localPosition = new Vector3(0f, 2.5f, 0f); // its rail; in the game the link hangs it from the real ceiling
            EnemySetup.Edit(model.GetComponent<CargoClawAnimator>(), so => so.FindProperty("warningTime").floatValue = Mathf.Max(0.6f, Data(root).TelegraphTime));
            Hide(root.transform.Find("Visual/Body"), root.transform.Find("Cable"), root.transform.Find("DropMarker")); // the orange glow stays: it also warns before the squeeze
            EnemySetup.Edit(Link(root, model, null, null), so =>
                so.FindProperty("railSection").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(Art + "CargoClaw/CargoClaw_Rail.fbx"));
            return true;
        }

        // ------------------------------------------------------------------ shared steps

        static int On(string enemy, System.Func<GameObject, bool> apply)
        {
            string path = $"{EnemySetup.EnemyDir}/{enemy}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                Debug.LogWarning($"[EnemyModelSetup] {path} not found: skipped.");
                return 0;
            }
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (!apply(root))
                    return 0;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return 1;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>The model as a child, replacing the one from an earlier run.</summary>
        static GameObject Add(string fbx, Transform parent, string name)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Art + fbx);
            if (asset == null)
            {
                Debug.LogWarning($"[EnemyModelSetup] {Art + fbx} not found: import its package first.");
                return null;
            }
            Transform old = parent.Find(name);
            if (old != null)
                Object.DestroyImmediate(old.gameObject);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            model.name = name;
            model.transform.localPosition = Vector3.zero;
            return model;
        }

        static GameObject AddAnimated<T>(string fbx, string controller, GameObject root, string name) where T : Component
        {
            var clips = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Art + controller);
            if (clips == null)
            {
                Debug.LogWarning($"[EnemyModelSetup] {Art + controller} could not be built: {root.name} skipped.");
                return null;
            }
            GameObject model = Add(fbx, root.transform, name);
            if (model == null)
                return null;
            if (!model.TryGetComponent(out Animator animator))
                animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = clips;
            animator.applyRootMotion = false;
            model.AddComponent<T>();
            RestoreBindPose(model);
            return model;
        }

        /// <summary>
        /// The packages' FBX files stand in the middle of a clip (the wall turret's head hangs down 87 degrees), but their scripts take
        /// the pose a model starts in as its neutral pose, so they would aim wrong. Their meshes remember the real neutral pose.
        /// </summary>
        static void RestoreBindPose(GameObject model)
        {
            var bind = new Dictionary<Transform, Matrix4x4>();
            foreach (SkinnedMeshRenderer r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                for (int i = 0; i < r.bones.Length; i++)
                    if (r.bones[i] != null)
                        bind[r.bones[i]] = r.transform.localToWorldMatrix * r.sharedMesh.bindposes[i].inverse;
            foreach ((Transform bone, Matrix4x4 pose) in bind)
            {
                if (bone.name is "Base" or "Mount") // the turrets' mounting: turned on purpose, it makes the ceiling model hang
                    continue;
                if (bone.parent == null || !bind.TryGetValue(bone.parent, out Matrix4x4 parent))
                    continue;
                Matrix4x4 local = parent.inverse * pose;
                bone.SetLocalPositionAndRotation(local.GetColumn(3), local.rotation);
            }
        }

        static EnemyModelLink Link(GameObject root, GameObject model, GameObject wallModel, Transform aim)
        {
            if (!root.TryGetComponent(out EnemyModelLink link))
                link = root.AddComponent<EnemyModelLink>();
            EnemySetup.Edit(link, so =>
            {
                so.FindProperty("model").objectReferenceValue = model;
                so.FindProperty("wallModel").objectReferenceValue = wallModel;
                so.FindProperty("aim").objectReferenceValue = aim;
            });
            return link;
        }

        static void Hide(params Transform[] parts)
        {
            foreach (Transform part in parts)
                if (part != null)
                    foreach (Renderer r in part.GetComponentsInChildren<Renderer>(true))
                        r.enabled = false;
        }

        static void Fill(SerializedProperty list, params Object[] items)
        {
            list.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }

        static EnemyData Data(GameObject root) => root.GetComponent<EnemyBase>().Data;

        static Material Mat(string path) => AssetDatabase.LoadAssetAtPath<Material>(Art + path);
    }
}
