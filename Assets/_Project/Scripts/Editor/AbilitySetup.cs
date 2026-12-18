using System.IO;
using Metroidvania.Abilities;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Abilities > Setup Ability Assets: creates the four slice abilities
    /// (GDD section 4) and gives each character its own: Forge = Shield Brace + Ground Slam,
    /// Spark = Wall Cling + Power Surge. Existing assets are kept, so tuning isn't overwritten.
    /// </summary>
    public static class AbilitySetup
    {
        const string AbilityDir = "Assets/_Project/ScriptableObjects/Abilities";
        const string ForgePath = "Assets/_Project/Prefabs/Player/Forge.prefab";
        const string SparkPath = "Assets/_Project/Prefabs/Player/Spark.prefab";

        [MenuItem("Tools/Metroidvania/Abilities/Setup Ability Assets")]
        static void Setup()
        {
            // Costs are 0 for now: these abilities open gates and solve puzzles, so they must never be
            // blocked by an empty charge meter (that could soft-lock a player). Tune in playtests.
            AbilityDefinition shieldBrace = GetOrCreate("ShieldBrace", "shield_brace", "Shield Brace", CharacterSlot.Forge, true, 0.3f,
                "Blocks frontal hits and steam. Hold to brace. Co-op: hold a crusher up so Spark can pass.");
            AbilityDefinition groundSlam = GetOrCreate("GroundSlam", "ground_slam", "Ground Slam", CharacterSlot.Forge, false, 0.6f,
                "Heavy downward hit that breaks cracked floors and presses plates. Co-op: break a floor to drop Spark to a hidden route.");
            AbilityDefinition wallCling = GetOrCreate("WallCling", "wall_cling", "Wall Cling", CharacterSlot.Spark, true, 0f,
                "Sticks to marked walls and wall-jumps. Co-op: climb up and drop a rope or lift for Forge.");
            AbilityDefinition powerSurge = GetOrCreate("PowerSurge", "power_surge", "Power Surge", CharacterSlot.Spark, false, 0.8f,
                "Electric bolt that powers circuits at range: doors, lifts, conveyors. Co-op: power a machine while Forge pushes the load.");

            ConfigureCharacter(TestPlayerSetup.PrefabPath, CharacterSlot.None);
            ConfigureCharacter(ForgePath, CharacterSlot.Forge, shieldBrace, groundSlam);
            ConfigureCharacter(SparkPath, CharacterSlot.Spark, wallCling, powerSurge);

            AssetDatabase.SaveAssets();
            Debug.Log("[AbilitySetup] Abilities created. Forge: Shield Brace, Ground Slam. Spark: Wall Cling, Power Surge.");
        }

        static AbilityDefinition GetOrCreate(string assetName, string id, string displayName, CharacterSlot owner,
            bool startsUnlocked, float cooldown, string description)
        {
            string path = $"{AbilityDir}/SO_Ability_{assetName}.asset";
            var ability = AssetDatabase.LoadAssetAtPath<AbilityDefinition>(path);
            if (ability != null)
                return ability;

            Directory.CreateDirectory(AbilityDir);
            ability = ScriptableObject.CreateInstance<AbilityDefinition>();
            ability.id = id;
            ability.displayName = displayName;
            ability.owner = owner;
            ability.startsUnlocked = startsUnlocked;
            ability.cooldown = cooldown;
            ability.chargeCost = 0;
            ability.description = description;
            AssetDatabase.CreateAsset(ability, path);
            return ability;
        }

        static void ConfigureCharacter(string path, CharacterSlot slot, params AbilityDefinition[] abilities)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                Debug.LogWarning($"[AbilitySetup] {path} not found; skipped.");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (!root.TryGetComponent(out AbilityController controller))
                    controller = root.AddComponent<AbilityController>();

                var so = new SerializedObject(controller);
                so.FindProperty("slot").enumValueIndex = (int)slot;
                SerializedProperty list = so.FindProperty("abilities");
                list.arraySize = abilities.Length;
                for (int i = 0; i < abilities.Length; i++)
                    list.GetArrayElementAtIndex(i).objectReferenceValue = abilities[i];
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
