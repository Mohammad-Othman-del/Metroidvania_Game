using System.IO;
using Metroidvania.Enemies;
using Metroidvania.Enemies.Squads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > Combat > Build Squad Test Room: a long room behind the Rest Stop's upper-left door (climb the two
    /// ledges left of the bench) with the five squad test areas in a row, right to left. Each area is a <see cref="SquadZone"/>
    /// with its name and what to look for, shown by the squad view (F1 panel). Walls hang between the areas, so enemies of one area
    /// don't see into the next; curbs keep the walkers in their own area. Enemies killed here stay dead until you leave the room.
    /// Also part of Build Phase 6 World, so rebuilding the world keeps the room.
    /// </summary>
    public static class SquadTestRoomBuilder
    {
        internal const string SceneName = "Yard_SquadTest";
        /// <summary>Height of the door's floor in the Rest Stop's left wall.</summary>
        internal const float DoorY = 4.5f;

        const string PersistentPath = "Assets/_Project/Scenes/Persistent.unity";
        const float Left = -151f, Right = -10f, Top = 9f, Ceiling = 7f; // Shell: the ceiling is 2 m under the top
        const float FirstAreaRight = -25f, AreaWidth = 24f, WallWidth = 1f;
        const float Opening = 3.5f; // under the hanging walls between areas: players walk through
        const float Walk = 0.05f;

        [MenuItem("Tools/Metroidvania/Combat/Build Squad Test Room")]
        static void BuildFromMenu()
        {
            if (Application.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (!File.Exists(PersistentPath))
            {
                EditorUtility.DisplayDialog("Build the world first", "There is no Persistent scene yet. Run Tools > Metroidvania > World > " +
                                                                     "Build Phase 6 World (it builds the squad test room too).", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Build the Squad Test room?",
                    "Builds Yard_SquadTest and rebuilds Yard_RestStop for its new door. Hand edits in those two scenes are lost; " +
                    "Persistent and the other rooms stay as they are.", "Build", "Cancel"))
                return;

            WorldBuilder.MakeMap();
            WorldBuilder.BuildRestStop();
            BuildRoom();
            int problems = SaveIdTool.Run();
            EditorSceneManager.OpenScene(PersistentPath, OpenSceneMode.Single);
            AssetDatabase.SaveAssets();
            Debug.Log(problems == 0
                ? "[SquadTestRoom] Built. Press Play, sit at the bench in the Rest Stop, climb the ledges on the left, take the upper-left door."
                : $"[SquadTestRoom] Built, but the room check found {problems} mistakes (see the red messages above).");
        }

        /// <summary>Builds and saves the room scene. Its door leads back to the Rest Stop's "squad" door.</summary>
        internal static void BuildRoom()
        {
            // Everything it places, made first (building a prefab needs the open scene for a moment).
            SquadSetup.Run();
            GameObject gunner = RivetGunnerSetup.GetOrBuild();
            GameObject claw = Phase5EnemySetup.CargoClaw();
            GameObject drone = DroneSetup.GetOrBuildPrefab();
            TurretSetup.GetOrBuildPrefab();

            Transform level = WorldBuilder.Shell(SceneName, Left, Right, 0f, Top, new Vector2(-16f, 0f), leash: 0f, // testers may split up
                new WorldBuilder.Way("right", true, 0f, "Yard_RestStop", "squad"));
            GameObject walker = WorldBuilder.Enemy("Walker"); // the Line Worker

            (string name, string lookFor)[] areas =
            {
                ("Area 1: 3 Line Workers",
                 "One walks in at a time; the others wait about 3.5 m away on their own sides and sway. Two hits never reach you " +
                 "closer together than your dash + cooldown. Kill one: the other two stop for 0.6 s, then fight alone. No team moves here."),
                ("Area 2: 2 Line Workers + Rivet Gunner",
                 "The gunner keeps 6-9 m back. Cover fire: red blink + beep, then the front goes in behind the gunner's shot. " +
                 "Jump for 0.8 s: Catch the landing. Stand still to heal: Heal shot."),
                ("Area 3: Line Worker + Rivet Gunner + Sentry Turret",
                 "Orange line = the turret aims for the squad: at where you are going, or at where your usual dash lands (X). " +
                 "Dash trap: after the front's blow, the turret covers your landing. At most 1 close and 1 ranged attack on you at a time."),
                ("Area 4: 2 Line Workers + Cargo Claw",
                 "The claw waits 2-3 m past you. Push to the claw: the front drives you towards it, the rest hold off. Nobody hits a " +
                 "held player. Online: while one player is held, the others go for the partner one at a time (Stop the rescue)."),
                ("Area 5: Line Worker + Inspection Drone + Sentry Turret",
                 "The drone hovers on the side you are not facing. Look up: after the front's blow the drone dives from behind you. " +
                 "Dash trap and Catch the landing with the turret."),
            };

            for (int i = 0; i < areas.Length; i++)
            {
                float right = FirstAreaRight - i * (AreaWidth + WallWidth), left = right - AreaWidth;
                WorldBuilder.Wall(level, $"AreaWall_{i + 1}", right, right + WallWidth, Opening, Ceiling);
                WorldBuilder.Curb(level, left + 0.8f);
                WorldBuilder.Curb(level, right - 1.3f);
                Zone(i + 1, left, right, areas[i].name, areas[i].lookFor);
            }

            // Area 1: [-49, -25]
            Place(walker, -34f, Walk);
            Place(walker, -37.5f, Walk);
            Place(walker, -41f, Walk);
            // Area 2: [-74, -50]
            Place(walker, -57f, Walk);
            Place(walker, -60.5f, Walk);
            Place(gunner, -67f, Walk);
            // Area 3: [-99, -75]
            Place(walker, -82f, Walk);
            TurretSetup.Place(new Vector3(-87f, Ceiling, 0f), SentryTurret.MountSide.Ceiling);
            Place(gunner, -92f, Walk);
            // Area 4: [-124, -100]
            Place(walker, -106f, Walk);
            Place(walker, -109.5f, Walk);
            Place(claw, -116f, 6f);
            // Area 5: [-149, -125]
            Place(walker, -132f, Walk);
            Place(drone, -137f, 4.5f);
            TurretSetup.Place(new Vector3(-141f, Ceiling, 0f), SentryTurret.MountSide.Ceiling);

            WorldBuilder.Save(SceneName);
        }

        static void Place(GameObject prefab, float x, float y) => EnemySetup.Place(prefab, new Vector3(x, y, 0f));

        static void Zone(int number, float left, float right, string shown, string lookFor)
        {
            var go = new GameObject($"SquadZone_{number}");
            go.transform.position = new Vector3((left + right) * 0.5f, 0f, 0f);
            EnemySetup.Edit(go.AddComponent<SquadZone>(), so =>
            {
                so.FindProperty("size").vector3Value = new Vector3(right - left, Top + 1f, 6f); // floor to above the ceiling turrets
                so.FindProperty("offset").vector3Value = new Vector3(0f, Top * 0.5f - 0.5f, 0f);
                so.FindProperty("displayName").stringValue = shown;
                so.FindProperty("lookFor").stringValue = lookFor;
            });
        }
    }
}
