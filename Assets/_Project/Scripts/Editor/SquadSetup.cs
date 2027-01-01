using System.IO;
using Metroidvania.Enemies;
using Metroidvania.Enemies.Squads;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Combat > Set Up Squads: makes SO_SquadTuning (every squad number) in a Resources folder, where the
    /// game finds it, and gives each enemy type its squad role in its EnemyData. Safe to run again: the tuning keeps its values,
    /// roles are set again.
    /// </summary>
    public static class SquadSetup
    {
        internal const string TuningPath = "Assets/_Project/Resources/SO_SquadTuning.asset";
        const string DataDir = "Assets/_Project/ScriptableObjects/Enemies";

        /// <summary>(EnemyData asset name, role, hurt time override or -1).</summary>
        static readonly (string data, SquadRole role, float hurtTime)[] Roles =
        {
            ("SO_Enemy_LineWorker", SquadRole.Front, -1f),
            ("SO_Enemy_FurnaceWorker", SquadRole.Front, -1f),
            ("SO_Enemy_Enforcer", SquadRole.Front, -1f),
            ("SO_Enemy_RivetGunner", SquadRole.Ranged, -1f),
            ("SO_Enemy_SentryTurret", SquadRole.Turret, -1f),
            ("SO_Enemy_FlameTurret", SquadRole.Turret, 1.6f), // the sweep lasts 1.5 s
            ("SO_Enemy_InspectionDrone", SquadRole.Flyer, -1f),
            ("SO_Enemy_CargoClaw", SquadRole.Trapper, -1f),
            ("SO_Enemy_Hauler", SquadRole.Charger, -1f),
        };

        [MenuItem("Tools/Metroidvania/Combat/Set Up Squads")]
        static void RunFromMenu()
        {
            if (Application.isPlaying)
                return;
            Run();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<SquadTuning>(TuningPath);
        }

        internal static void Run()
        {
            GetOrCreateTuning();
            int set = 0;
            foreach ((string name, SquadRole role, float hurtTime) in Roles)
            {
                var data = AssetDatabase.LoadAssetAtPath<EnemyData>($"{DataDir}/{name}.asset");
                if (data == null)
                    continue; // not made yet (the Rivet Gunner's comes with its prefab)
                EnemySetup.Edit(data, so =>
                {
                    so.FindProperty("squadRole").enumValueIndex = (int)role;
                    so.FindProperty("squadHurtTime").floatValue = hurtTime;
                });
                set++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[SquadSetup] Squad roles set on {set} enemy types. Numbers: {TuningPath}");
        }

        internal static SquadTuning GetOrCreateTuning()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<SquadTuning>(TuningPath);
            if (tuning != null)
                return tuning;
            Directory.CreateDirectory(Path.GetDirectoryName(TuningPath));
            tuning = ScriptableObject.CreateInstance<SquadTuning>();
            AssetDatabase.CreateAsset(tuning, TuningPath);
            return tuning;
        }
    }
}
