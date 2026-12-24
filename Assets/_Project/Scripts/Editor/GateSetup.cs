using System;
using System.IO;
using Metroidvania.Combat;
using Metroidvania.World;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Gates > Build Gate Prefabs: the GDD's gate objects as ready-to-place prefabs
    /// in Prefabs/Gates, for building rooms: power node, powered door, ability door, cracked floor,
    /// steam vent, slam plate, climbable wall, ability shrine, throwable crate. Every prefab's pivot is at its bottom centre, so it sits on
    /// the floor where it is dropped. Existing prefabs are kept (so edits to them aren't lost).
    /// </summary>
    public static class GateSetup
    {
        public const string GateDir = "Assets/_Project/Prefabs/Gates";
        const float DoorDepth = 5.6f; // a bit less than the 6 m level geometry, so doors hide inside walls

        public const string PowerNode = "Gate_PowerNode";
        public const string PoweredDoor = "Gate_PoweredDoor";
        public const string AbilityDoor = "Gate_AbilityDoor";
        public const string CrackedFloor = "Gate_CrackedFloor";
        public const string SteamVent = "Gate_SteamVent";
        public const string SlamPlate = "Gate_SlamPlate";
        public const string ClimbableWall = "Gate_ClimbableWall";
        public const string AbilityShrine = "Gate_AbilityShrine";
        public const string ThrowableCrate = "Gate_ThrowableCrate";
        public const string SoftMetalPanel = "Gate_SoftMetalPanel";
        public const string CuttableBars = "Gate_CuttableBars";
        public const string CuttableChain = "Gate_CuttableChain";
        public const string HangingLoad = "Gate_HangingLoad";
        public const string LoadBreakableFloor = "Gate_LoadBreakableFloor";
        public const string WeakWall = "Gate_WeakWall";
        public const string HeatZone = "Gate_HeatZone";

        [MenuItem("Tools/Metroidvania/Gates/Build Gate Prefabs")]
        static void BuildAll()
        {
            foreach (string name in new[] { PowerNode, PoweredDoor, AbilityDoor, CrackedFloor, SteamVent, SlamPlate, ClimbableWall, AbilityShrine, ThrowableCrate, SoftMetalPanel,
                         CuttableBars, CuttableChain, HangingLoad, LoadBreakableFloor, WeakWall, HeatZone })
                Get(name);
            AssetDatabase.SaveAssets();
            Debug.Log($"[GateSetup] Gate prefabs ready in {GateDir}.");
        }

        /// <summary>Loads the gate prefab, building it first if it doesn't exist yet.</summary>
        public static GameObject Get(string name)
        {
            string path = $"{GateDir}/{name}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null)
                return existing;

            Action<GameObject> build = name switch
            {
                PowerNode => BuildPowerNode,
                PoweredDoor => BuildPoweredDoor,
                AbilityDoor => BuildAbilityDoor,
                CrackedFloor => BuildCrackedFloor,
                SteamVent => BuildSteamVent,
                SlamPlate => BuildSlamPlate,
                ClimbableWall => BuildClimbableWall,
                AbilityShrine => BuildAbilityShrine,
                ThrowableCrate => BuildThrowableCrate,
                SoftMetalPanel => BuildSoftMetalPanel,
                CuttableBars => BuildCuttableBars,
                CuttableChain => BuildCuttableChain,
                HangingLoad => BuildHangingLoad,
                LoadBreakableFloor => BuildLoadBreakableFloor,
                WeakWall => BuildWeakWall,
                HeatZone => BuildHeatZone,
                _ => throw new ArgumentException($"Unknown gate '{name}'"),
            };

            var root = new GameObject(name);
            try
            {
                build(root);
                Directory.CreateDirectory(GateDir);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------------ gates

        static void BuildPowerNode(GameObject root)
        {
            var mats = TestLevelBuilder.CreateMaterials();
            Cube(root, "Stand", new Vector3(0f, 0.33f, 0f), new Vector3(0.6f, 0.65f, 0.6f), mats.Wall, TestLevelBuilder.GroundLayer, Collision.Solid);
            GameObject socket = Cube(root, "Socket", new Vector3(0f, 1.1f, 0f), new Vector3(0.6f, 0.9f, 0.6f),
                TestPlayerSetup.GetOrCreateMaterial("M_PowerNode", Color.white), 0, Collision.Trigger);
            var node = root.AddComponent<Metroidvania.World.PowerNode>();
            Set(node, "indicator", socket.GetComponent<Renderer>());
        }

        static void BuildPoweredDoor(GameObject root)
        {
            var mats = TestLevelBuilder.CreateMaterials();
            Cube(root, "Door", new Vector3(0f, 2f, 0f), new Vector3(0.8f, 4f, DoorDepth), mats.OneWay, TestLevelBuilder.GroundLayer, Collision.Solid);
            root.AddComponent<SlidingDoor>();
            root.AddComponent<Metroidvania.World.PoweredDoor>(); // assign its switches (Sources) per placement
        }

        static void BuildAbilityDoor(GameObject root)
        {
            GameObject door = Cube(root, "Door", new Vector3(0f, 2f, 0f), new Vector3(0.8f, 4f, DoorDepth),
                TestPlayerSetup.GetOrCreateMaterial("M_GateDoor", Color.white), TestLevelBuilder.GroundLayer, Collision.Solid);

            // Area in front of and behind the door where an approaching character is checked.
            var sensor = root.AddComponent<BoxCollider>();
            sensor.isTrigger = true;
            sensor.center = new Vector3(0f, 2f, 0f);
            sensor.size = new Vector3(3f, 4f, DoorDepth);

            root.AddComponent<SlidingDoor>();
            var gate = root.AddComponent<Metroidvania.World.AbilityDoor>(); // assign Required Ability per placement
            Set(gate, "indicator", door.GetComponent<Renderer>());
        }

        static void BuildCrackedFloor(GameObject root)
        {
            Material cracked = TestLevelBuilder.GetOrCreateMaterial("M_Greybox_Cracked", new Color(0.62f, 0.5f, 0.36f),
                TestLevelBuilder.GetOrCreateGridTexture());
            Cube(root, "Slab", new Vector3(0f, 0.5f, 0f), new Vector3(4f, 1f, 6f), cracked, TestLevelBuilder.GroundLayer, Collision.Solid);
            var floor = root.AddComponent<Metroidvania.World.CrackedFloor>();
            Set(floor, "breakClip", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SFX/Placeholder/sfx_hit_heavy.wav"));
        }

        static void BuildSteamVent(GameObject root)
        {
            var mats = TestLevelBuilder.CreateMaterials();
            Cube(root, "Nozzle", new Vector3(0f, 2.1f, 0f), new Vector3(0.6f, 0.6f, 2f), mats.Wall, 0, Collision.None);
            GameObject strip = Cube(root, "SteamStrip", Vector3.zero, Vector3.one,
                TestPlayerSetup.GetOrCreateMaterial("M_HazardPlate", Color.white), 0, Collision.None);

            var hitbox = root.AddComponent<Hitbox>();
            var so = new SerializedObject(hitbox);
            so.FindProperty("team").enumValueIndex = (int)Team.Neutral; // steam hurts everyone
            so.FindProperty("damage").intValue = 1;
            so.FindProperty("knockback").floatValue = 9f;
            so.ApplyModifiedPropertiesWithoutUndo();

            var periodic = root.AddComponent<PeriodicHitbox>();
            var periodicSo = new SerializedObject(periodic);
            periodicSo.FindProperty("restTime").floatValue = 0.35f;
            periodicSo.FindProperty("telegraphTime").floatValue = 0.25f;
            periodicSo.FindProperty("activeTime").floatValue = 2f;
            periodicSo.FindProperty("indicator").objectReferenceValue = strip.GetComponent<Renderer>();
            periodicSo.ApplyModifiedPropertiesWithoutUndo();

            var vent = root.AddComponent<Metroidvania.World.SteamVent>();
            Set(vent, "steamStrip", strip.transform);
        }

        static void BuildSlamPlate(GameObject root)
        {
            GameObject plate = Cube(root, "Plate", new Vector3(0f, 0.1f, 0f), new Vector3(2f, 0.2f, 2.5f),
                TestPlayerSetup.GetOrCreateMaterial("M_SlamPlate", Color.white), TestLevelBuilder.GroundLayer, Collision.Solid);
            var slamPlate = root.AddComponent<Metroidvania.World.SlamPlate>();
            var so = new SerializedObject(slamPlate);
            so.FindProperty("plate").objectReferenceValue = plate.transform;
            so.FindProperty("indicator").objectReferenceValue = plate.GetComponent<Renderer>();
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void BuildClimbableWall(GameObject root)
        {
            Material climbable = TestLevelBuilder.GetOrCreateMaterial("M_Greybox_Climbable", new Color(0.35f, 0.85f, 0.8f),
                TestLevelBuilder.GetOrCreateGridTexture());
            Cube(root, "Wall", new Vector3(0f, 3f, 0f), new Vector3(1f, 6f, 6f), climbable, TestLevelBuilder.GroundLayer, Collision.Solid);
            root.AddComponent<ClimbableSurface>();
        }

        static void BuildAbilityShrine(GameObject root)
        {
            var mats = TestLevelBuilder.CreateMaterials();
            Cube(root, "Pedestal", new Vector3(0f, 0.5f, 0f), new Vector3(1.2f, 1f, 1.2f), mats.Wall, TestLevelBuilder.GroundLayer, Collision.Solid);
            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "Orb";
            Object.DestroyImmediate(orb.GetComponent<Collider>());
            orb.transform.SetParent(root.transform, false);
            orb.transform.localPosition = new Vector3(0f, 1.7f, 0f);
            orb.transform.localScale = Vector3.one * 0.6f;
            orb.GetComponent<MeshRenderer>().sharedMaterial = UnlitWhite("M_ShrineOrb");

            // Walking into this area collects the ability.
            var sensor = root.AddComponent<BoxCollider>();
            sensor.isTrigger = true;
            sensor.center = new Vector3(0f, 1.5f, 0f);
            sensor.size = new Vector3(2f, 3f, 4f);

            var shrine = root.AddComponent<Metroidvania.World.AbilityShrine>(); // assign Ability per placement
            var so = new SerializedObject(shrine);
            so.FindProperty("orb").objectReferenceValue = orb.transform;
            so.FindProperty("takeClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SFX/Placeholder/sfx_unlock.wav");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>A crate for Forge's Heavy Throw: a physics box players can stand on (Ground layer).</summary>
        static void BuildThrowableCrate(GameObject root)
        {
            var size = new Vector3(1.1f, 1.1f, 1.4f);
            root.layer = TestLevelBuilder.GroundLayer;

            var body = root.AddComponent<Rigidbody>();
            body.mass = 20f;
            body.useGravity = false; // the crate applies its own, stronger gravity
            body.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, size.y * 0.5f, 0f);
            box.size = size;
            var grip = new PhysicsMaterial("PM_Crate") { dynamicFriction = 0.9f, staticFriction = 0.9f, bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Maximum, bounceCombine = PhysicsMaterialCombine.Minimum };
            box.sharedMaterial = GetOrCreateAsset(grip, "Assets/_Project/Art/Materials/Placeholder/PM_Crate.physicMaterial");

            Material wood = TestLevelBuilder.GetOrCreateMaterial("M_Crate", new Color(0.72f, 0.5f, 0.28f), TestLevelBuilder.GetOrCreateGridTexture());
            Cube(root, "Box", box.center, size, wood, TestLevelBuilder.GroundLayer, Collision.None);

            var audio = root.AddComponent<AudioSource>();
            audio.playOnAwake = false;

            var crate = root.AddComponent<Metroidvania.World.ThrowableCrate>();
            var so = new SerializedObject(crate);
            so.FindProperty("throwClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SFX/Placeholder/sfx_swing.wav");
            so.FindProperty("landClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SFX/Placeholder/sfx_hit_heavy.wav");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// A soft metal panel (Spike Throw): a dull copper slab, 3.6 m tall, mounted on a wall face. Spark's spike
        /// sticks only in these. Pivot at its bottom centre; place it flush against the wall.
        /// </summary>
        static void BuildSoftMetalPanel(GameObject root)
        {
            Material softMetal = TestLevelBuilder.GetOrCreateMaterial("M_Greybox_SoftMetal", new Color(0.78f, 0.5f, 0.32f),
                TestLevelBuilder.GetOrCreateGridTexture());
            Cube(root, "Panel", new Vector3(0f, 1.8f, 0f), new Vector3(0.3f, 3.6f, DoorDepth), softMetal, TestLevelBuilder.GroundLayer, Collision.Solid);
            root.AddComponent<Metroidvania.World.SoftMetalPanel>();
        }

        // ------------------------------------------------------------------ Cut Through

        const string CutClipPath = "Assets/_Project/Audio/SFX/Placeholder/sfx_zap.wav";
        const string ThudClipPath = "Assets/_Project/Audio/SFX/Placeholder/sfx_hit_heavy.wav";

        static Material CuttableMaterial() => TestLevelBuilder.GetOrCreateMaterial("M_Greybox_Cuttable", new Color(0.66f, 0.45f, 1f),
            TestLevelBuilder.GetOrCreateGridTexture());

        /// <summary>Violet bars, 1 m wide and 4 m tall, blocking the path until Spark cuts them. Pivot at the bottom centre.</summary>
        static void BuildCuttableBars(GameObject root)
        {
            Material violet = CuttableMaterial();
            var bars = new GameObject("Bars");
            bars.transform.SetParent(root.transform, false);
            for (int i = 0; i < 4; i++)
                Cube(bars, $"Rod{i}", new Vector3(-0.36f + i * 0.24f, 2f, 0f), new Vector3(0.1f, 4f, 0.1f), violet, 0, Collision.None);
            Cube(bars, "RailTop", new Vector3(0f, 3.8f, 0f), new Vector3(0.9f, 0.12f, 0.12f), violet, 0, Collision.None);
            Cube(bars, "RailBottom", new Vector3(0f, 0.2f, 0f), new Vector3(0.9f, 0.12f, 0.12f), violet, 0, Collision.None);

            var blockerObject = new GameObject("Blocker") { layer = TestLevelBuilder.GroundLayer };
            blockerObject.transform.SetParent(root.transform, false);
            var blocker = blockerObject.AddComponent<BoxCollider>();
            blocker.center = new Vector3(0f, 2f, 0f);
            blocker.size = new Vector3(1f, 4f, DoorDepth);

            var cuttable = root.AddComponent<CuttableObject>();
            var so = new SerializedObject(cuttable);
            so.FindProperty("kind").enumValueIndex = (int)CuttableObject.Kind.Bars;
            so.FindProperty("intactVisual").objectReferenceValue = bars;
            so.FindProperty("blocker").objectReferenceValue = blocker;
            so.FindProperty("cutClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(CutClipPath);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// A chain anchor on a short post (violet, at 1.3 m, within Spark's reach). Set its Load per placement; the chain
        /// is drawn from the anchor to the load. Pivot at the bottom of the post.
        /// </summary>
        static void BuildCuttableChain(GameObject root)
        {
            var mats = TestLevelBuilder.CreateMaterials();
            Cube(root, "Post", new Vector3(0f, 0.6f, 0f), new Vector3(0.25f, 1.2f, 0.25f), mats.Wall, TestLevelBuilder.GroundLayer, Collision.None);
            Cube(root, "Anchor", new Vector3(0f, 1.3f, 0f), new Vector3(0.35f, 0.25f, 0.35f), CuttableMaterial(), 0, Collision.None);

            var chain = new GameObject("Chain");
            chain.transform.SetParent(root.transform, false);
            var line = chain.AddComponent<LineRenderer>();
            line.startWidth = line.endWidth = 0.08f;
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.sharedMaterial = UnlitWhite("M_Chain");
            line.startColor = line.endColor = new Color(0.66f, 0.45f, 1f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // What Spark's cutter looks for: a trigger around the anchor (it doesn't block anyone).
            var sensor = root.AddComponent<BoxCollider>();
            sensor.isTrigger = true;
            sensor.center = new Vector3(0f, 1.3f, 0f);
            sensor.size = new Vector3(0.6f, 0.8f, 2f);

            var cuttable = root.AddComponent<CuttableObject>(); // assign Load per placement
            var so = new SerializedObject(cuttable);
            so.FindProperty("kind").enumValueIndex = (int)CuttableObject.Kind.Chain;
            so.FindProperty("intactVisual").objectReferenceValue = chain;
            so.FindProperty("blocker").objectReferenceValue = sensor;
            so.FindProperty("cutClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(CutClipPath);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>A 2 x 1.2 m steel block on the Ground layer that falls when its chain is cut. Pivot at the bottom centre.</summary>
        static void BuildHangingLoad(GameObject root)
        {
            root.layer = TestLevelBuilder.GroundLayer;
            var size = new Vector3(2f, 1.2f, 2f);
            var body = root.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, size.y * 0.5f, 0f);
            body.size = size;
            Material steel = TestLevelBuilder.GetOrCreateMaterial("M_Greybox_Load", new Color(0.38f, 0.42f, 0.48f), TestLevelBuilder.GetOrCreateGridTexture());
            Cube(root, "Block", body.center, size, steel, TestLevelBuilder.GroundLayer, Collision.None);

            var load = root.AddComponent<Metroidvania.World.HangingLoad>();
            var so = new SerializedObject(load);
            so.FindProperty("body").objectReferenceValue = body;
            so.FindProperty("floorLayers").intValue = LayerMask.GetMask("Default", "Ground", "OneWayPlatform");
            so.FindProperty("landClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ThudClipPath);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>A pale plank (4 m) that only a falling load breaks; not a cracked floor. Pivot at its bottom centre.</summary>
        static void BuildLoadBreakableFloor(GameObject root)
        {
            Material plank = TestLevelBuilder.GetOrCreateMaterial("M_Greybox_LoadPlank", new Color(0.86f, 0.78f, 0.6f), TestLevelBuilder.GetOrCreateGridTexture());
            Cube(root, "Plank", new Vector3(0f, 0.15f, 0f), new Vector3(4f, 0.3f, DoorDepth), plank, TestLevelBuilder.GroundLayer, Collision.Solid);
            var floor = root.AddComponent<Metroidvania.World.LoadBreakableFloor>();
            Set(floor, "breakClip", AssetDatabase.LoadAssetAtPath<AudioClip>(ThudClipPath));
        }

        // ------------------------------------------------------------------ Furnace Charge, Heat Shield

        /// <summary>A weak wall (Furnace Charge): dark brick, 1 m wide and 4 m tall, with cracks. Pivot at the bottom centre.</summary>
        static void BuildWeakWall(GameObject root)
        {
            Material brick = TestLevelBuilder.GetOrCreateMaterial("M_Greybox_WeakWall", new Color(0.5f, 0.32f, 0.28f), TestLevelBuilder.GetOrCreateGridTexture());
            Material crack = TestPlayerSetup.GetOrCreateMaterial("M_WeakWallCrack", new Color(0.12f, 0.08f, 0.07f));
            Cube(root, "Wall", new Vector3(0f, 2f, 0f), new Vector3(1f, 4f, DoorDepth), brick, TestLevelBuilder.GroundLayer, Collision.Solid);
            // A few dark cracks on the side facing the camera, so it reads as breakable.
            Cube(root, "Crack1", new Vector3(-0.1f, 2.4f, -DoorDepth * 0.5f - 0.01f), new Vector3(0.08f, 1.6f, 0.02f), crack, 0, Collision.None)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 20f);
            Cube(root, "Crack2", new Vector3(0.15f, 1.3f, -DoorDepth * 0.5f - 0.01f), new Vector3(0.06f, 1.1f, 0.02f), crack, 0, Collision.None)
                .transform.localRotation = Quaternion.Euler(0f, 0f, -25f);
            var wall = root.AddComponent<Metroidvania.World.WeakWall>();
            Set(wall, "breakClip", AssetDatabase.LoadAssetAtPath<AudioClip>(ThudClipPath));
        }

        /// <summary>
        /// A heat zone (Heat Shield): 10 m wide, 5 m tall, a glowing molten floor strip and a see-through heat column.
        /// Pivot at the bottom centre.
        /// </summary>
        static void BuildHeatZone(GameObject root)
        {
            const float width = 10f, height = 5f;
            var area = root.AddComponent<BoxCollider>();
            area.isTrigger = true;
            area.center = new Vector3(0f, height * 0.5f, 0f);
            area.size = new Vector3(width, height, 2f);

            Material molten = UnlitColor("M_HeatMolten", new Color(1f, 0.42f, 0.1f));
            Cube(root, "MoltenFloor", new Vector3(0f, 0.05f, 0f), new Vector3(width, 0.1f, DoorDepth), molten, 0, Collision.None);
            Cube(root, "HeatColumn", new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, 0.2f),
                TransparentColor("M_HeatColumn", new Color(1f, 0.45f, 0.15f, 0.22f)), 0, Collision.None);

            var zone = root.AddComponent<Metroidvania.World.HeatZone>();
            Set(zone, "burnClip", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SFX/Placeholder/sfx_player_hurt.wav"));
        }

        static Material UnlitColor(string name, Color color)
        {
            string path = $"Assets/_Project/Art/Materials/Placeholder/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null)
                return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        /// <summary>A see-through unlit colour (URP Unlit set to transparent, alpha blended).</summary>
        internal static Material TransparentColor(string name, Color color)
        {
            string path = $"Assets/_Project/Art/Materials/Placeholder/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null)
                return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Surface", 1f); // transparent
            mat.SetFloat("_Blend", 0f);   // alpha
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static T GetOrCreateAsset<T>(T fresh, string path) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null)
            {
                Object.DestroyImmediate(fresh);
                return existing;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            AssetDatabase.CreateAsset(fresh, path);
            return fresh;
        }

        static Material UnlitWhite(string name)
        {
            string path = $"Assets/_Project/Art/Materials/Placeholder/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null)
                return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", Color.white);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // ------------------------------------------------------------------ helpers

        enum Collision { None, Solid, Trigger }

        static GameObject Cube(GameObject parent, string name, Vector3 position, Vector3 scale, Material material, int layer, Collision collision)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.layer = layer;
            cube.transform.SetParent(parent.transform, false);
            cube.transform.localPosition = position;
            cube.transform.localScale = scale;
            cube.GetComponent<MeshRenderer>().sharedMaterial = material;
            var box = cube.GetComponent<BoxCollider>();
            if (collision == Collision.None)
                Object.DestroyImmediate(box);
            else
                box.isTrigger = collision == Collision.Trigger;
            return cube;
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
