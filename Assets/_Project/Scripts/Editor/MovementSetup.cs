using Metroidvania.Player;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Movement > Set Up Backward Dash: the values the turning and backward dash clips are made for
    /// (Forge_timing_table.md, Spark_timing_table.md), in SO_Movement_Forge and SO_Movement_Spark. Nothing else in them changes.
    /// Apply Forge Model and Apply Spark Model set the same values.
    /// </summary>
    public static class MovementSetup
    {
        internal const string ForgePath = "Assets/_Project/ScriptableObjects/Movement/SO_Movement_Forge.asset";
        internal const string SparkPath = "Assets/_Project/ScriptableObjects/Movement/SO_Movement_Spark.asset";

        [MenuItem("Tools/Metroidvania/Movement/Set Up Backward Dash")]
        static void SetUpBackwardDash()
        {
            foreach ((string character, string path) in new[] { ("Forge", ForgePath), ("Spark", SparkPath) })
            {
                var settings = AssetDatabase.LoadAssetAtPath<MovementSettings>(path);
                if (settings == null)
                {
                    Debug.LogError($"[MovementSetup] {path} not found.");
                    continue;
                }
                ApplyBackwardDash(settings, character);
                EditorUtility.SetDirty(settings);
                Debug.Log($"[MovementSetup] {character}: backDash {settings.backDash}, turnTime {settings.turnTime}, " +
                          $"groundTurnBrake {settings.groundTurnBrake}.", settings);
            }
            AssetDatabase.SaveAssets();
        }

        internal static void ApplyBackwardDash(MovementSettings settings, string character)
        {
            bool forge = character == "Forge";
            settings.backDash = true;
            settings.turnTime = forge ? 0.15f : 0.28f;     // how long the body still faces the old way after turning in a run
            settings.groundTurnBrake = forge ? 22f : 0f;   // Forge slides round; Spark hops and doesn't slide
        }
    }
}
