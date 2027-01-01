using Metroidvania.Combat;
using Metroidvania.Enemies;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Combat > Place Sentry Turret: builds the SentryTurret prefab (host-run online), its shot and
    /// its data if needed, and fixes one to the ceiling 10 m right of the player spawn, or to the next wall if there is no
    /// ceiling. The prefabs are reused afterwards, so tuning on them is kept; delete them to build them again.
    /// </summary>
    public static class TurretSetup
    {
        const string PrefabPath = EnemySetup.EnemyDir + "/SentryTurret.prefab";
        const string ShotPath = EnemySetup.EnemyDir + "/TurretShot.prefab";

        [MenuItem("Tools/Metroidvania/Combat/Place Sentry Turret")]
        static void PlaceTurret()
        {
            GameObject spawn = GameObject.Find("PlayerSpawn");
            Vector3 origin = (spawn != null ? spawn.transform.position : Vector3.zero) + new Vector3(0f, 1.3f, 0f);
            Physics.SyncTransforms();
            if (Physics.Raycast(origin + Vector3.right * 10f, Vector3.up, out RaycastHit hit, 6f, EnemySetup.SolidLayers, QueryTriggerInteraction.Ignore))
                Place(hit.point, SentryTurret.MountSide.Ceiling);
            else if (Physics.Raycast(origin, Vector3.right, out hit, 100f, EnemySetup.SolidLayers, QueryTriggerInteraction.Ignore))
                Place(hit.point, SentryTurret.MountSide.RightWall);
            else
            {
                Place(origin + Vector3.right * 10f, SentryTurret.MountSide.RightWall);
                Debug.LogWarning("[TurretSetup] No ceiling or wall found: move the turret onto one and set its Mount.");
                return;
            }
            Debug.Log("[TurretSetup] Placed a Sentry Turret. Move it along a wall or ceiling and set Mount to match.");
        }

        internal static GameObject Place(Vector3 position, SentryTurret.MountSide mount)
        {
            GameObject turret = EnemySetup.Place(GetOrBuildPrefab(), position);
            EnemySetup.Edit(turret.GetComponent<SentryTurret>(), so => so.FindProperty("mount").enumValueIndex = (int)mount);
            return turret;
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

        internal static EnemyShot GetOrBuildShot()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShotPath);
            if (prefab == null)
            {
                var root = new GameObject("TurretShot");
                try
                {
                    EnemySetup.Primitive(PrimitiveType.Sphere, "Mesh", root.transform, Vector3.zero, Vector3.one * 0.28f,
                        EnemySetup.UnlitMaterial("M_TelegraphGlow", new Color(1f, 0.55f, 0.1f))); // orange: it is an attack
                    root.AddComponent<EnemyShot>();
                    prefab = PrefabUtility.SaveAsPrefabAsset(root, ShotPath);
                }
                finally
                {
                    Object.DestroyImmediate(root);
                }
            }
            return prefab.GetComponent<EnemyShot>();
        }

        static void Build()
        {
            EnemyData data = EnemySetup.GetOrCreateData("SO_Enemy_SentryTurret", so =>
            {
                so.FindProperty("maxHealth").intValue = 5;
                so.FindProperty("patrolSpeed").floatValue = 0f;
                so.FindProperty("chaseSpeed").floatValue = 0f;
                so.FindProperty("telegraphTime").floatValue = 0.6f;
                so.FindProperty("recoverTime").floatValue = 1.4f; // the rest between bursts
                so.FindProperty("attackKnockback").floatValue = 4f;
                so.FindProperty("canBeLaunched").boolValue = false;
            });
            EnemyShot shot = GetOrBuildShot();

            var root = new GameObject("SentryTurret") { layer = CombatLayers.Enemy };
            try
            {
                EnemySetup.AddHealth(root);
                Material dark = TestPlayerSetup.GetOrCreateMaterial("M_WalkerEye", new Color(0.1f, 0.1f, 0.12f));

                // The plate stays when the turret is destroyed; the head (its "visual") disappears.
                var plate = new GameObject("Plate").transform;
                plate.SetParent(root.transform, false);
                EnemySetup.Primitive(PrimitiveType.Cube, "Mesh", plate, new Vector3(0.1f, 0f, 0f), new Vector3(0.2f, 1f, 1f), dark);

                var head = new GameObject("Head").transform;
                head.SetParent(root.transform, false);
                Renderer mesh = EnemySetup.Primitive(PrimitiveType.Sphere, "Mesh", head, Vector3.zero, Vector3.one * 0.8f,
                    TestPlayerSetup.GetOrCreateMaterial("M_SentryTurret", new Color(0.45f, 0.42f, 0.38f)));
                EnemySetup.AddChipLight(head, new Vector3(0f, 0f, -0.42f));

                var barrel = new GameObject("Barrel").transform;
                barrel.SetParent(head, false);
                Renderer barrelMesh = EnemySetup.Primitive(PrimitiveType.Cube, "Mesh", barrel, new Vector3(0.45f, 0f, 0f), new Vector3(0.6f, 0.2f, 0.2f),
                    TestPlayerSetup.GetOrCreateMaterial("M_TurretBarrel", new Color(0.25f, 0.25f, 0.28f)));
                Renderer glow = EnemySetup.Primitive(PrimitiveType.Sphere, "WarningGlow", barrel, new Vector3(0.75f, 0f, 0f), Vector3.one * 0.35f,
                    EnemySetup.UnlitMaterial("M_TelegraphGlow", new Color(1f, 0.55f, 0.1f)));
                glow.gameObject.SetActive(false);

                Transform hurtbox = EnemySetup.AddHurtbox(root, 0.45f, 0.9f, Vector3.zero);
                CombatSetup.AddHitFlash(root, false, mesh);

                EnemySetup.Edit(root.AddComponent<SentryTurret>(), so =>
                {
                    so.FindProperty("data").objectReferenceValue = data;
                    so.FindProperty("detectRange").floatValue = 10f;
                    so.FindProperty("verticalRange").floatValue = 7f;
                    so.FindProperty("visual").objectReferenceValue = head;
                    so.FindProperty("plate").objectReferenceValue = plate;
                    so.FindProperty("head").objectReferenceValue = head;
                    so.FindProperty("hurtbox").objectReferenceValue = hurtbox;
                    so.FindProperty("barrel").objectReferenceValue = barrel;
                    so.FindProperty("solidLayers").intValue = EnemySetup.SolidLayers;
                    so.FindProperty("shotPrefab").objectReferenceValue = shot;
                    so.FindProperty("shotClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>($"{EnemySetup.SfxDir}/sfx_zap.wav");
                });
                EnemySetup.AddWarning(root, glow, barrelMesh, 0.85f);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
