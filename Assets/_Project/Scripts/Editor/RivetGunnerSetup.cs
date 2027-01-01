using Metroidvania.Enemies;
using Metroidvania.Enemies.Squads;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// The Rivet Gunner (squads' ranged enemy), built like the Phase 5 enemies with placeholder shapes and host-run online.
    /// Tools > Metroidvania > Combat > Place Rivet Gunner puts one in the open scene; Setup Networked Rivet Gunner makes an
    /// existing prefab host-run again. A prefab or data asset that already exists is reused, so tuning on it is kept.
    /// </summary>
    public static class RivetGunnerSetup
    {
        internal const string PrefabPath = EnemySetup.EnemyDir + "/RivetGunner.prefab";

        [MenuItem("Tools/Metroidvania/Combat/Place Rivet Gunner")]
        static void Place()
        {
            GameObject spawn = GameObject.Find("PlayerSpawn");
            EnemySetup.Place(GetOrBuild(), (spawn != null ? spawn.transform.position : Vector3.zero) + new Vector3(12f, 0.05f, 0f));
            Debug.Log("[RivetGunnerSetup] Placed a Rivet Gunner 12 m right of the spawn. It respawns 3 s after dying (testing).");
        }

        [MenuItem("Tools/Metroidvania/Combat/Setup Networked Rivet Gunner")]
        static void SetupNetworked()
        {
            GetOrBuild();
            NetworkSetup.MakeEnemyNetworked(PrefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[RivetGunnerSetup] The Rivet Gunner is host-run online and in the network prefab list.");
        }

        internal static GameObject GetOrBuild() => Phase5EnemySetup.GetOrBuild("RivetGunner", () =>
        {
            const float radius = 0.45f, height = 1.8f;
            EnemyData data = Phase5EnemySetup.Data("RivetGunner", health: 4, patrol: 2f, chase: 3.2f, warning: 0.8f, recover: 1.6f, damage: 1,
                knockback: 6f, launch: true, flinches: true, pushed: 1f, scrap: 4);
            EnemySetup.Edit(data, so => so.FindProperty("squadRole").enumValueIndex = (int)SquadRole.Ranged);
            Phase5EnemySetup.Parts p = Phase5EnemySetup.GroundBody("RivetGunner", radius, height, launchable: true);
            Renderer mesh = EnemySetup.Primitive(PrimitiveType.Capsule, "Mesh", p.Body, new Vector3(0f, height * 0.5f, 0f),
                new Vector3(radius * 2f, height * 0.5f, radius * 2f), TestPlayerSetup.GetOrCreateMaterial("M_RivetGunner", new Color(0.3f, 0.38f, 0.36f)));
            EnemySetup.Primitive(PrimitiveType.Cube, "Visor", p.Body, new Vector3(radius * 0.85f, height * 0.8f, 0f), new Vector3(0.2f, 0.12f, 0.55f),
                Phase5EnemySetup.Dark());
            EnemySetup.AddChipLight(p.Body, new Vector3(0.05f, height * 0.62f, -radius));

            // The gun: a direct child of the visual, turned by the script. Pivot at the shoulder, muzzle 1.34 m forward, 1.08 m up.
            Transform gun = Phase5EnemySetup.Child(p.Visual, "Gun");
            gun.localPosition = new Vector3(0.25f, 1.08f, -0.3f);
            Renderer barrel = EnemySetup.Primitive(PrimitiveType.Cube, "Barrel", gun, new Vector3(0.55f, 0f, 0f), new Vector3(1.1f, 0.14f, 0.14f),
                Phase5EnemySetup.Metal());
            EnemySetup.Primitive(PrimitiveType.Cube, "Stock", gun, new Vector3(0f, -0.08f, 0f), new Vector3(0.35f, 0.24f, 0.2f), Phase5EnemySetup.Dark());
            Renderer glow = Phase5EnemySetup.Glow(p.Visual, new Vector3(1.34f, 1.08f, -0.3f), 0.35f);

            EnemySetup.AddHurtbox(p.Root, radius * 0.9f, height * 0.95f, new Vector3(0f, height * 0.5f, 0f));
            CombatSetup.AddHitFlash(p.Root, false, mesh);
            EnemySetup.Edit(p.Root.AddComponent<RivetGunner>(), so =>
            {
                Phase5EnemySetup.Common(so, data, p, hitbox: null, detect: 9f, vertical: 2.5f, lose: 13f);
                so.FindProperty("floorLayers").intValue = Phase5EnemySetup.FloorLayers;
                so.FindProperty("gun").objectReferenceValue = gun;
                so.FindProperty("shotPrefab").objectReferenceValue = TurretSetup.GetOrBuildShot();
                so.FindProperty("solidLayers").intValue = EnemySetup.SolidLayers;
                so.FindProperty("shotClip").objectReferenceValue = Phase5EnemySetup.Sfx("sfx_zap");
            });
            EnemySetup.AddWarning(p.Root, glow, barrel, 1.15f);
            return p.Root;
        });
    }
}
