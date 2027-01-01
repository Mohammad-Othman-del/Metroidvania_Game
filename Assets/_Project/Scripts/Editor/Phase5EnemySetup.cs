using System.IO;
using Metroidvania.Combat;
using Metroidvania.Enemies;
using Metroidvania.Player;
using Metroidvania.World;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Builds the later Phase 5 enemies (Hauler, Enforcer, Cargo Claw, Furnace Worker, Flame Turret), all host-run online,
    /// with placeholder shapes. Tools > Metroidvania > Combat > Place ... puts one in the open scene. A prefab or data asset
    /// that already exists is reused, so tuning on it is kept; delete it to build it again.
    /// Also makes the scrap piece and gives it to every enemy's data.
    /// </summary>
    public static class Phase5EnemySetup
    {
        const string DataDir = "Assets/_Project/ScriptableObjects/Enemies";
        const string TuningPath = "Assets/_Project/ScriptableObjects/Combat/SO_CombatTuning.asset";
        const string ScrapPath = "Assets/_Project/Prefabs/World/ScrapPiece.prefab";
        const string PuddlePath = EnemySetup.EnemyDir + "/MoltenPuddle.prefab";
        internal const int FloorLayers = EnemySetup.SolidLayers | (1 << TestLevelBuilder.OneWayPlatformLayer);
        static readonly Color Orange = new(1f, 0.55f, 0.1f);

        [MenuItem("Tools/Metroidvania/Combat/Place Hauler")]
        static void PlaceHauler() => PlaceNearSpawn(Hauler(), 0.05f);

        [MenuItem("Tools/Metroidvania/Combat/Place Enforcer")]
        static void PlaceEnforcer() => PlaceNearSpawn(Enforcer(), 0.05f);

        [MenuItem("Tools/Metroidvania/Combat/Place Cargo Claw")]
        static void PlaceClaw() => PlaceNearSpawn(CargoClaw(), 6f);

        [MenuItem("Tools/Metroidvania/Combat/Place Furnace Worker")]
        static void PlaceFurnaceWorker() => PlaceNearSpawn(FurnaceWorker(), 0.05f);

        [MenuItem("Tools/Metroidvania/Combat/Place Flame Turret")]
        static void PlaceFlameTurret() => PlaceNearSpawn(FlameTurret(), 4.5f);

        static void PlaceNearSpawn(GameObject prefab, float height)
        {
            GameObject spawn = GameObject.Find("PlayerSpawn");
            EnemySetup.Place(prefab, (spawn != null ? spawn.transform.position : Vector3.zero) + new Vector3(12f, height, 0f));
            Debug.Log($"[Phase5EnemySetup] Placed a {prefab.name} 12 m right of the spawn. It respawns 3 s after dying (testing).");
        }

        // ------------------------------------------------------------------ one method per enemy

        internal static GameObject Hauler() => GetOrBuild("Hauler", () =>
        {
            const float radius = 0.7f, height = 2f;
            EnemyData data = Data("Hauler", health: 10, patrol: 1.2f, chase: 2.2f, warning: 0.8f, recover: 1f, damage: 2, knockback: 12f,
                launch: false, flinches: false, pushed: 0f, scrap: 8);
            Parts p = GroundBody("Hauler", radius, height, launchable: false);
            Material yellow = TestPlayerSetup.GetOrCreateMaterial("M_Hauler", new Color(0.5f, 0.47f, 0.3f));
            Renderer hull = EnemySetup.Primitive(PrimitiveType.Cube, "Hull", p.Body, new Vector3(0f, 1.15f, 0f), new Vector3(1.35f, 1.35f, 1.4f), yellow);
            EnemySetup.Primitive(PrimitiveType.Cube, "Tracks", p.Body, new Vector3(0f, 0.25f, 0f), new Vector3(1.5f, 0.5f, 1.6f), Dark());
            Renderer ram = EnemySetup.Primitive(PrimitiveType.Cube, "Ram", p.Body, new Vector3(0.78f, 0.85f, 0f), new Vector3(0.2f, 1.1f, 1.6f), Metal());
            EnemySetup.AddChipLight(p.Body, new Vector3(0.2f, 1.55f, -0.75f));
            Renderer glow = Glow(p.Visual, new Vector3(0.75f, 1.6f, 0f), 0.6f);
            Hitbox hitbox = EnemyHitbox(p.Visual, new Vector3(0.45f, 0.95f, 0f), new Vector3(1.4f, 1.7f, 2f), slash: false);
            EnemySetup.AddHurtbox(p.Root, radius, height, new Vector3(0f, height * 0.5f, 0f));
            CombatSetup.AddHitFlash(p.Root, false, hull);
            EnemySetup.Edit(p.Root.AddComponent<Hauler>(), so =>
            {
                Common(so, data, p, hitbox, detect: 10f, vertical: 2.5f, lose: 15f);
                so.FindProperty("floorLayers").intValue = FloorLayers;
                so.FindProperty("attackActiveTime").floatValue = 1.6f; // the longest a charge can last
                so.FindProperty("crashClip").objectReferenceValue = Sfx("sfx_hit_heavy");
            });
            EnemySetup.AddWarning(p.Root, glow, ram, 0.7f);
            return p.Root;
        });

        internal static GameObject Enforcer() => GetOrBuild("Enforcer", () =>
        {
            const float radius = 0.5f, height = 1.9f;
            EnemyData data = Data("Enforcer", health: 7, patrol: 1.5f, chase: 2.4f, warning: 0.55f, recover: 0.8f, damage: 1, knockback: 8f,
                launch: true, flinches: true, pushed: 0.5f, scrap: 6);
            Parts p = GroundBody("Enforcer", radius, height, launchable: true);
            Renderer mesh = EnemySetup.Primitive(PrimitiveType.Capsule, "Mesh", p.Body, new Vector3(0f, height * 0.5f, 0f),
                new Vector3(radius * 2f, height * 0.5f, radius * 2f), TestPlayerSetup.GetOrCreateMaterial("M_Enforcer", new Color(0.24f, 0.28f, 0.4f)));
            EnemySetup.Primitive(PrimitiveType.Cube, "Visor", p.Body, new Vector3(radius * 0.8f, height * 0.78f, 0f), new Vector3(0.25f, 0.14f, 0.6f), Dark());
            Renderer baton = EnemySetup.Primitive(PrimitiveType.Cube, "Baton", p.Body, new Vector3(0.5f, 1.75f, -0.35f), new Vector3(0.12f, 0.8f, 0.12f), Metal());
            baton.transform.localRotation = Quaternion.Euler(0f, 0f, -35f);
            EnemySetup.AddChipLight(p.Body, new Vector3(0.1f, height * 0.6f, -radius));
            Renderer glow = Glow(p.Visual, new Vector3(0.75f, 2.05f, -0.35f), 0.45f);
            Hitbox hitbox = EnemyHitbox(p.Visual, new Vector3(1.05f, 1f, 0f), new Vector3(1.4f, 1.3f, 2f), slash: true);
            EnemySetup.AddHurtbox(p.Root, radius * 0.9f, height * 0.95f, new Vector3(0f, height * 0.5f, 0f));
            CombatSetup.AddHitFlash(p.Root, false, mesh);

            // Beside the mirrored visual, not in it: EnemyShield moves it to the side it covers.
            Renderer slab = EnemySetup.Primitive(PrimitiveType.Cube, "Shield", p.Root.transform, new Vector3(0.7f, 0.95f, 0f), new Vector3(0.14f, 1.6f, 1.3f),
                TestPlayerSetup.GetOrCreateMaterial("M_EnforcerShield", new Color(0.55f, 0.62f, 0.75f)));
            EnemySetup.Edit(p.Root.AddComponent<EnemyShield>(), so =>
            {
                so.FindProperty("slamBreaksIt").boolValue = true;
                so.FindProperty("shieldVisual").objectReferenceValue = slab.transform;
            });
            EnemySetup.Edit(p.Root.AddComponent<Enforcer>(), so =>
            {
                Common(so, data, p, hitbox, detect: 8f, vertical: 2.5f, lose: 12f);
                so.FindProperty("floorLayers").intValue = FloorLayers;
            });
            EnemySetup.AddWarning(p.Root, glow, baton, 0.95f);
            return p.Root;
        });

        internal static GameObject FurnaceWorker() => GetOrBuild("FurnaceWorker", () =>
        {
            const float radius = 0.45f, height = 1.7f;
            EnemyData data = Data("FurnaceWorker", health: 5, patrol: 1.8f, chase: 2.9f, warning: 0.65f, recover: 0.9f, damage: 1, knockback: 7f,
                launch: true, flinches: true, pushed: 1f, scrap: 4);
            MoltenPuddle puddle = Puddle();
            Parts p = GroundBody("FurnaceWorker", radius, height, launchable: true);
            Renderer mesh = EnemySetup.Primitive(PrimitiveType.Capsule, "Mesh", p.Body, new Vector3(0f, height * 0.5f, 0f),
                new Vector3(radius * 2f, height * 0.5f, radius * 2f), TestPlayerSetup.GetOrCreateMaterial("M_FurnaceWorker", new Color(0.42f, 0.24f, 0.24f)));
            EnemySetup.Primitive(PrimitiveType.Cube, "Eye", p.Body, new Vector3(radius * 0.85f, height * 0.75f, 0f), new Vector3(0.18f, 0.12f, 0.4f), Dark());
            Renderer ladle = EnemySetup.Primitive(PrimitiveType.Cylinder, "Ladle", p.Body, new Vector3(0.6f, 0.75f, -0.2f), new Vector3(0.45f, 0.2f, 0.45f), Metal());
            EnemySetup.AddChipLight(p.Body, new Vector3(0.05f, height * 0.62f, -radius));
            Renderer glow = Glow(p.Visual, new Vector3(0.6f, 1f, -0.2f), 0.45f);
            Hitbox hitbox = EnemyHitbox(p.Visual, new Vector3(0.9f, 0.8f, 0f), new Vector3(1.2f, 1.1f, 2f), slash: true);
            EnemySetup.AddHurtbox(p.Root, radius * 0.9f, height * 0.95f, new Vector3(0f, height * 0.5f, 0f));
            CombatSetup.AddHitFlash(p.Root, false, mesh);
            EnemySetup.Edit(p.Root.AddComponent<FurnaceWorker>(), so =>
            {
                Common(so, data, p, hitbox, detect: 7f, vertical: 2.5f, lose: 10f);
                so.FindProperty("floorLayers").intValue = FloorLayers;
                so.FindProperty("puddlePrefab").objectReferenceValue = puddle;
            });
            EnemySetup.AddWarning(p.Root, glow, ladle, 0.9f);
            return p.Root;
        });

        internal static GameObject CargoClaw() => GetOrBuild("CargoClaw", () =>
        {
            EnemyData data = Data("CargoClaw", health: 6, patrol: 1.5f, chase: 4.5f, warning: 0.7f, recover: 1.6f, damage: 1, knockback: 0f,
                launch: false, flinches: false, pushed: 0f, scrap: 6);
            var root = new GameObject("CargoClaw") { layer = CombatLayers.Enemy };
            var p = new Parts { Root = root, Visual = Child(root.transform, "Visual") };
            p.Body = Child(p.Visual, "Body");
            EnemySetup.AddHealth(root);

            Material shell = TestPlayerSetup.GetOrCreateMaterial("M_CargoClaw", new Color(0.4f, 0.42f, 0.36f));
            Renderer mesh = EnemySetup.Primitive(PrimitiveType.Cube, "Mesh", p.Body, new Vector3(0f, 0.15f, 0f), new Vector3(1f, 0.5f, 1f), shell);
            EnemySetup.AddChipLight(p.Body, new Vector3(0f, 0.2f, -0.55f));
            Transform left = Finger(p.Body, "LeftFinger", -0.35f), right = Finger(p.Body, "RightFinger", 0.35f);
            Renderer glow = Glow(p.Visual, new Vector3(0f, -0.2f, 0f), 0.5f);

            Renderer cable = EnemySetup.Primitive(PrimitiveType.Cube, "Cable", root.transform, Vector3.zero, new Vector3(0.1f, 1f, 0.1f), Dark());
            Renderer marker = EnemySetup.Primitive(PrimitiveType.Cube, "DropMarker", root.transform, Vector3.zero, new Vector3(1.4f, 1f, 0.05f),
                GateSetup.TransparentColor("M_DropMarker", new Color(1f, 0.55f, 0.1f, 0.22f))); // orange: an attack is coming down here
            marker.gameObject.SetActive(false);
            Transform grip = Child(root.transform, "GrabPoint");
            grip.localPosition = new Vector3(0f, -1.75f, 0f);

            EnemySetup.AddHurtbox(root, 0.6f, 2f, new Vector3(0f, -0.35f, 0f)); // reaches down to what it holds, so a partner on the ground can hit it
            CombatSetup.AddHitFlash(root, false, mesh);
            EnemySetup.Edit(root.AddComponent<CargoClaw>(), so =>
            {
                Common(so, data, p, null, detect: 11f, vertical: 9f, lose: 14f);
                so.FindProperty("floorLayers").intValue = FloorLayers;
                so.FindProperty("grabPoint").objectReferenceValue = grip;
                so.FindProperty("cable").objectReferenceValue = cable.transform;
                so.FindProperty("dropMarker").objectReferenceValue = marker.transform;
                so.FindProperty("leftFinger").objectReferenceValue = left;
                so.FindProperty("rightFinger").objectReferenceValue = right;
                so.FindProperty("grabClip").objectReferenceValue = Sfx("sfx_block");
            });
            EnemySetup.AddWarning(root, glow, null, 0.8f);
            return root;
        });

        internal static GameObject FlameTurret() => GetOrBuild("FlameTurret", () =>
        {
            EnemyData data = Data("FlameTurret", health: 6, patrol: 0f, chase: 0f, warning: 0.8f, recover: 1.8f, damage: 1, knockback: 6f,
                launch: false, flinches: true, pushed: 0f, scrap: 5);
            var root = new GameObject("FlameTurret") { layer = CombatLayers.Enemy };
            EnemySetup.AddHealth(root);
            Transform plate = Child(root.transform, "Plate");
            EnemySetup.Primitive(PrimitiveType.Cube, "Mesh", plate, new Vector3(0.1f, 0f, 0f), new Vector3(0.2f, 1.3f, 1.2f), Dark());

            // Its own model: a fuel tank with a wide nozzle, so it isn't mistaken for the Sentry Turret.
            Transform head = Child(root.transform, "Head");
            Renderer mesh = EnemySetup.Primitive(PrimitiveType.Cube, "Tank", head, Vector3.zero, new Vector3(0.9f, 0.75f, 0.9f),
                TestPlayerSetup.GetOrCreateMaterial("M_FlameTurret", new Color(0.45f, 0.22f, 0.2f)));
            EnemySetup.Primitive(PrimitiveType.Cylinder, "Fuel", head, new Vector3(0f, 0f, 0.45f), new Vector3(0.45f, 0.5f, 0.45f), Metal());
            EnemySetup.AddChipLight(head, new Vector3(0f, 0.15f, -0.5f));
            Transform barrel = Child(head, "Barrel");
            Renderer nozzle = EnemySetup.Primitive(PrimitiveType.Cube, "Nozzle", barrel, new Vector3(0.55f, 0f, 0f), new Vector3(0.4f, 0.42f, 0.42f),
                TestPlayerSetup.GetOrCreateMaterial("M_TurretBarrel", new Color(0.25f, 0.25f, 0.28f)));
            Renderer glow = Glow(barrel, new Vector3(0.75f, 0f, 0f), 0.4f);
            Transform flame = Child(barrel, "Flame");
            flame.localPosition = new Vector3(0.75f, 0f, 0f);
            Material fire = GateSetup.TransparentColor("M_Flame", new Color(1f, 0.5f, 0.1f, 0.75f)); // orange: it is an attack
            EnemySetup.Primitive(PrimitiveType.Cube, "Fire", flame, new Vector3(0.5f, 0f, 0f), new Vector3(1f, 0.5f, 0.5f), fire);
            EnemySetup.Primitive(PrimitiveType.Cube, "Core", flame, new Vector3(0.4f, 0f, -0.05f), new Vector3(0.8f, 0.2f, 0.5f),
                EnemySetup.UnlitMaterial("M_FlameCore", new Color(1f, 0.85f, 0.45f)));
            flame.gameObject.SetActive(false);

            Transform hurtbox = EnemySetup.AddHurtbox(root, 0.5f, 1f, Vector3.zero);
            CombatSetup.AddHitFlash(root, false, mesh);
            EnemySetup.Edit(root.AddComponent<FlameTurret>(), so =>
            {
                so.FindProperty("data").objectReferenceValue = data;
                so.FindProperty("detectRange").floatValue = 8f;
                so.FindProperty("verticalRange").floatValue = 7f;
                so.FindProperty("visual").objectReferenceValue = head;
                so.FindProperty("plate").objectReferenceValue = plate;
                so.FindProperty("head").objectReferenceValue = head;
                so.FindProperty("hurtbox").objectReferenceValue = hurtbox;
                so.FindProperty("barrel").objectReferenceValue = barrel;
                so.FindProperty("solidLayers").intValue = EnemySetup.SolidLayers;
                so.FindProperty("flame").objectReferenceValue = flame;
                so.FindProperty("flameClip").objectReferenceValue = Sfx("sfx_swing");
            });
            EnemySetup.AddWarning(root, glow, nozzle, 0.75f);
            return root;
        });

        // ------------------------------------------------------------------ scrap and puddle

        /// <summary>The scrap piece, and the enemies' data all pointing at it (the three older enemies too).</summary>
        internal static ScrapPiece SetupScrap()
        {
            var piece = Scrap();
            foreach (string guid in AssetDatabase.FindAssets("t:EnemyData", new[] { DataDir }))
            {
                var data = AssetDatabase.LoadAssetAtPath<EnemyData>(AssetDatabase.GUIDToAssetPath(guid));
                if (data != null && data.ScrapPrefab == null)
                    EnemySetup.Edit(data, so => so.FindProperty("scrapPrefab").objectReferenceValue = piece);
            }
            AssetDatabase.SaveAssets();
            return piece;
        }

        internal static ScrapPiece Scrap() => SimplePrefab<ScrapPiece>(ScrapPath, root =>
        {
            // Silver-blue: never orange.
            Material metal = EnemySetup.UnlitMaterial("M_Scrap", new Color(0.68f, 0.82f, 0.95f));
            Renderer nut = EnemySetup.Primitive(PrimitiveType.Cube, "Mesh", root.transform, Vector3.zero, new Vector3(0.26f, 0.26f, 0.1f), metal);
            nut.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        });

        static MoltenPuddle Puddle() => SimplePrefab<MoltenPuddle>(PuddlePath, root =>
        {
            Renderer surface = EnemySetup.Primitive(PrimitiveType.Cube, "Surface", root.transform, new Vector3(0f, 0.04f, 0f), new Vector3(1.8f, 0.08f, 1.4f),
                EnemySetup.UnlitMaterial("M_MoltenPuddle", Orange));
            EnemySetup.Edit(root.GetComponent<MoltenPuddle>(), so =>
            {
                so.FindProperty("surface").objectReferenceValue = surface.transform;
                so.FindProperty("surfaceRenderer").objectReferenceValue = surface;
            });
        });

        static T SimplePrefab<T>(string path, System.Action<GameObject> build) where T : Component
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                var root = new GameObject(Path.GetFileNameWithoutExtension(path));
                try
                {
                    root.AddComponent<T>();
                    build(root);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally
                {
                    Object.DestroyImmediate(root);
                }
            }
            return prefab.GetComponent<T>();
        }

        /// <summary>The Walker is a controlled robot too: gives it the red chip light. Only its looks change.</summary>
        internal static void AddWalkerChipLight()
        {
            const string path = EnemySetup.EnemyDir + "/Walker.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
                return;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform body = root.transform.Find("Visual/Body");
                if (body == null || body.Find("ChipLight") != null)
                    return;
                EnemySetup.AddChipLight(body, new Vector3(0.05f, 1f, -0.45f));
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ------------------------------------------------------------------ shared parts

        internal struct Parts
        {
            public GameObject Root;
            public Transform Visual; // mirrored to face left or right
            public Transform Body;   // squashed during the warning
        }

        internal static GameObject GetOrBuild(string name, System.Func<GameObject> build)
        {
            string path = $"{EnemySetup.EnemyDir}/{name}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab != null)
                return prefab;
            EnemySetup.EnsureLayers();
            GameObject root = build();
            try
            {
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            NetworkSetup.MakeEnemyNetworked(path);
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        internal static EnemyData Data(string name, int health, float patrol, float chase, float warning, float recover, int damage, float knockback,
            bool launch, bool flinches, float pushed, int scrap) => EnemySetup.GetOrCreateData($"SO_Enemy_{name}", so =>
        {
            so.FindProperty("maxHealth").intValue = health;
            so.FindProperty("patrolSpeed").floatValue = patrol;
            so.FindProperty("chaseSpeed").floatValue = chase;
            so.FindProperty("telegraphTime").floatValue = warning;
            so.FindProperty("recoverTime").floatValue = recover;
            so.FindProperty("attackDamage").intValue = damage;
            so.FindProperty("attackKnockback").floatValue = knockback;
            so.FindProperty("canBeLaunched").boolValue = launch;
            so.FindProperty("flinches").boolValue = flinches;
            so.FindProperty("knockbackTaken").floatValue = pushed;
            so.FindProperty("scrap").intValue = scrap;
            so.FindProperty("scrapPrefab").objectReferenceValue = Scrap();
        });

        internal static Parts GroundBody(string name, float radius, float height, bool launchable)
        {
            var root = new GameObject(name) { layer = CombatLayers.Enemy };
            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.radius = radius;
            capsule.height = height;
            capsule.center = new Vector3(0f, height * 0.5f, 0f);
            var rigidbody = root.AddComponent<Rigidbody>();
            rigidbody.isKinematic = true;
            rigidbody.useGravity = false;
            EnemySetup.Edit(root.AddComponent<CharacterMotor>(), so =>
            {
                so.FindProperty("solidLayers").intValue = EnemySetup.SolidLayers;
                so.FindProperty("oneWayLayers").intValue = 1 << TestLevelBuilder.OneWayPlatformLayer;
            });
            EnemySetup.AddHealth(root);
            if (launchable)
                EnemySetup.Edit(root.AddComponent<AirborneBody>(), so =>
                    so.FindProperty("tuning").objectReferenceValue = AssetDatabase.LoadAssetAtPath<CombatTuning>(TuningPath));
            var parts = new Parts { Root = root, Visual = Child(root.transform, "Visual") };
            parts.Body = Child(parts.Visual, "Body");
            return parts;
        }

        internal static void Common(SerializedObject so, EnemyData data, Parts p, Hitbox hitbox, float detect, float vertical, float lose)
        {
            so.FindProperty("data").objectReferenceValue = data;
            so.FindProperty("detectRange").floatValue = detect;
            so.FindProperty("verticalRange").floatValue = vertical;
            so.FindProperty("loseRange").floatValue = lose;
            so.FindProperty("visual").objectReferenceValue = p.Visual;
            so.FindProperty("body").objectReferenceValue = p.Body;
            so.FindProperty("hitbox").objectReferenceValue = hitbox;
        }

        static Hitbox EnemyHitbox(Transform visual, Vector3 center, Vector3 size, bool slash)
        {
            Transform go = Child(visual, "Hitbox");
            var hitbox = go.gameObject.AddComponent<Hitbox>();
            EnemySetup.Edit(hitbox, so =>
            {
                so.FindProperty("team").enumValueIndex = (int)Team.Enemies;
                so.FindProperty("center").vector3Value = center;
                so.FindProperty("size").vector3Value = size;
            });
            if (!slash)
                return hitbox;
            Renderer mesh = EnemySetup.Primitive(PrimitiveType.Cube, "Slash", go, Vector3.zero, Vector3.one,
                EnemySetup.UnlitMaterial("M_EnemySlash", new Color(1f, 0.3f, 0.2f)));
            mesh.enabled = false;
            EnemySetup.Edit(go.gameObject.AddComponent<HitboxVisual>(), so => so.FindProperty("slash").objectReferenceValue = mesh);
            return hitbox;
        }

        internal static Renderer Glow(Transform parent, Vector3 position, float size)
        {
            Renderer glow = EnemySetup.Primitive(PrimitiveType.Sphere, "WarningGlow", parent, position, Vector3.one * size,
                EnemySetup.UnlitMaterial("M_TelegraphGlow", Orange));
            glow.gameObject.SetActive(false);
            return glow;
        }

        static Transform Finger(Transform parent, string name, float x)
        {
            Transform pivot = Child(parent, name);
            pivot.localPosition = new Vector3(x, -0.05f, 0f);
            EnemySetup.Primitive(PrimitiveType.Cube, "Mesh", pivot, new Vector3(0f, -0.35f, 0f), new Vector3(0.14f, 0.7f, 0.5f), Metal());
            return pivot;
        }

        internal static Transform Child(Transform parent, string name)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        internal static Material Dark() => TestPlayerSetup.GetOrCreateMaterial("M_WalkerEye", new Color(0.1f, 0.1f, 0.12f));
        internal static Material Metal() => TestPlayerSetup.GetOrCreateMaterial("M_EnemyMetal", new Color(0.6f, 0.63f, 0.68f));
        internal static AudioClip Sfx(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{EnemySetup.SfxDir}/{name}.wav");
    }
}
