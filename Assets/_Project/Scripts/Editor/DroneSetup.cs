using Metroidvania.Combat;
using Metroidvania.Enemies;
using Metroidvania.Player;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Combat > Place Inspection Drone: builds the InspectionDrone prefab (host-run online) and
    /// its data if needed, and places one 10 m right of the player spawn. The prefab is reused afterwards, so tuning
    /// on it is kept; delete it to build it again.
    /// </summary>
    public static class DroneSetup
    {
        const string PrefabPath = EnemySetup.EnemyDir + "/InspectionDrone.prefab";
        const string TuningPath = "Assets/_Project/ScriptableObjects/Combat/SO_CombatTuning.asset";
        const float Radius = 0.35f;

        [MenuItem("Tools/Metroidvania/Combat/Place Inspection Drone")]
        static void PlaceDrone()
        {
            GameObject spawn = GameObject.Find("PlayerSpawn");
            Vector3 origin = spawn != null ? spawn.transform.position : Vector3.zero;
            EnemySetup.Place(GetOrBuildPrefab(), origin + new Vector3(10f, 2.6f, 0f));
            Debug.Log("[DroneSetup] Placed an Inspection Drone 10 m right of the spawn. It respawns 3 s after dying (testing).");
        }

        internal static GameObject GetOrBuildPrefab()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab != null)
                return prefab;
            EnemySetup.EnsureLayers();
            Build();
            NetworkSetup.MakeEnemyNetworked(PrefabPath);
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        }

        static void Build()
        {
            EnemyData data = EnemySetup.GetOrCreateData("SO_Enemy_InspectionDrone", so =>
            {
                so.FindProperty("maxHealth").intValue = 4;
                so.FindProperty("patrolSpeed").floatValue = 1.8f;
                so.FindProperty("chaseSpeed").floatValue = 5f;
                so.FindProperty("telegraphTime").floatValue = 0.6f;
                so.FindProperty("recoverTime").floatValue = 1f;
                so.FindProperty("canBeLaunched").boolValue = true;
                so.FindProperty("flying").boolValue = true;
            });

            var root = new GameObject("InspectionDrone") { layer = CombatLayers.Enemy };
            try
            {
                var middle = new Vector3(0f, Radius, 0f);
                var capsule = root.AddComponent<CapsuleCollider>();
                capsule.radius = Radius;
                capsule.height = Radius * 2f;
                capsule.center = middle;
                var rigidbody = root.AddComponent<Rigidbody>();
                rigidbody.isKinematic = true;
                rigidbody.useGravity = false;
                EnemySetup.Edit(root.AddComponent<CharacterMotor>(), so =>
                {
                    so.FindProperty("solidLayers").intValue = EnemySetup.SolidLayers;
                    so.FindProperty("oneWayLayers").intValue = 1 << TestLevelBuilder.OneWayPlatformLayer;
                });
                EnemySetup.AddHealth(root);
                EnemySetup.Edit(root.AddComponent<AirborneBody>(), so =>
                    so.FindProperty("tuning").objectReferenceValue = AssetDatabase.LoadAssetAtPath<CombatTuning>(TuningPath));

                // Visual (mirrored for facing) > Body (squashed during the warning) > meshes. The beam is beside the
                // body, so the squash never bends it.
                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);
                var body = new GameObject("Body").transform;
                body.SetParent(visual, false);
                Material shell = TestPlayerSetup.GetOrCreateMaterial("M_InspectionDrone", new Color(0.42f, 0.46f, 0.5f));
                Renderer mesh = EnemySetup.Primitive(PrimitiveType.Sphere, "Mesh", body, middle, new Vector3(0.8f, 0.5f, 0.8f), shell);
                EnemySetup.Primitive(PrimitiveType.Cube, "Rotor", body, middle + Vector3.up * 0.3f, new Vector3(1.1f, 0.05f, 0.2f),
                    TestPlayerSetup.GetOrCreateMaterial("M_WalkerEye", new Color(0.1f, 0.1f, 0.12f)));
                EnemySetup.AddChipLight(body, middle + new Vector3(0f, 0.05f, -0.4f));

                var beam = new GameObject("ScanBeam").transform;
                beam.SetParent(visual, false);
                beam.localPosition = middle;
                Renderer beamMesh = EnemySetup.Primitive(PrimitiveType.Cube, "Beam", beam, new Vector3(0.5f, 0f, 0f), new Vector3(1f, 0.09f, 0.09f),
                    GateSetup.TransparentColor("M_ScanBeam", new Color(0.7f, 0.9f, 1f, 0.35f)));
                Renderer glow = EnemySetup.Primitive(PrimitiveType.Sphere, "WarningGlow", visual, middle + Vector3.down * 0.18f, Vector3.one * 0.45f,
                    EnemySetup.UnlitMaterial("M_TelegraphGlow", new Color(1f, 0.55f, 0.1f)));
                glow.gameObject.SetActive(false);

                // The dive hurts whatever the drone's body touches.
                var hitboxGo = new GameObject("Hitbox");
                hitboxGo.transform.SetParent(visual, false);
                var hitbox = hitboxGo.AddComponent<Hitbox>();
                EnemySetup.Edit(hitbox, so =>
                {
                    so.FindProperty("team").enumValueIndex = (int)Team.Enemies;
                    so.FindProperty("center").vector3Value = middle;
                    so.FindProperty("size").vector3Value = new Vector3(0.9f, 0.8f, 2f);
                });

                EnemySetup.AddHurtbox(root, 0.42f, 0.84f, middle); // a little bigger than the body: it is small and in the air
                CombatSetup.AddHitFlash(root, false, mesh);

                EnemySetup.Edit(root.AddComponent<InspectionDrone>(), so =>
                {
                    so.FindProperty("data").objectReferenceValue = data;
                    so.FindProperty("detectRange").floatValue = 8f;
                    so.FindProperty("verticalRange").floatValue = 5f;
                    so.FindProperty("loseRange").floatValue = 12f;
                    so.FindProperty("attackActiveTime").floatValue = 0.8f; // the longest a dive can last
                    so.FindProperty("hitPopUp").floatValue = 0f;
                    so.FindProperty("visual").objectReferenceValue = visual;
                    so.FindProperty("body").objectReferenceValue = body;
                    so.FindProperty("hitbox").objectReferenceValue = hitbox;
                    so.FindProperty("beam").objectReferenceValue = beam;
                    so.FindProperty("solidLayers").intValue = EnemySetup.SolidLayers;
                });
                EnemySetup.AddWarning(root, glow, beamMesh, 1.15f);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
