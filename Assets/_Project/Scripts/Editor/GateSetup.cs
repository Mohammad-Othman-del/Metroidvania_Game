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

        [MenuItem("Tools/Metroidvania/Gates/Build Gate Prefabs")]
        static void BuildAll()
        {
            foreach (string name in new[] { PowerNode, PoweredDoor, AbilityDoor, CrackedFloor, SteamVent, SlamPlate, ClimbableWall, AbilityShrine, ThrowableCrate, SoftMetalPanel })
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
