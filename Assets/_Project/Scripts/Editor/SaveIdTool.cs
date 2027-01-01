using System.Collections.Generic;
using System.IO;
using Metroidvania.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Metroidvania.EditorTools
{
    /// <summary>
    /// Tools > Metroidvania > World > Give Save Ids: run it after building or changing a room. It goes through every room on
    /// the world map and
    /// 1. gives everything that can be saved (<see cref="ISaveable"/>) a unique id, which it then keeps;
    /// 2. makes gates and benches work online (NetworkObject and NetworkGate, at the top level of the scene);
    /// 3. fills in the room's place, doors and bench on the map, and adds its scene to the Build Settings;
    /// 4. reports mistakes: doors that lead nowhere, rooms that overlap, names used twice.
    /// </summary>
    public static class SaveIdTool
    {
        /// <summary>A room reaches this far beyond its camera bounds on every side.</summary>
        internal const float BoundsInset = 1.5f;

        [MenuItem("Tools/Metroidvania/World/Give Save Ids")]
        static void RunFromMenu()
        {
            if (Application.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            SceneSetup[] open = EditorSceneManager.GetSceneManagerSetup();
            Run();
            if (open.Length > 0 && System.Array.TrueForAll(open, s => !string.IsNullOrEmpty(s.path)))
                EditorSceneManager.RestoreSceneManagerSetup(open); // back to what was open before
        }

        /// <summary>Goes through all rooms. Returns how many mistakes it found.</summary>
        internal static int Run()
        {
            var work = new Work();
            foreach (string guid in AssetDatabase.FindAssets("t:WorldMap"))
                work.Go(AssetDatabase.GUIDToAssetPath(guid));
            AssetDatabase.SaveAssets();
            Debug.Log($"[SaveIdTool] {work.Rooms} rooms, {work.Ids.Count} things that are saved, {work.NewIds} new ids, {work.Problems} mistakes.");
            return work.Problems;
        }

        /// <summary>An id nobody uses yet, readable in the save file: "Yard_Shaft/PowerNode", then "Yard_Shaft/PowerNode_2".</summary>
        public static string UniqueId(string scene, string objectName, ICollection<string> used)
        {
            string id = $"{scene}/{objectName.Replace(' ', '_')}";
            string unique = id;
            for (int n = 2; used.Contains(unique); n++)
                unique = $"{id}_{n}";
            return unique;
        }

        /// <summary>Remembers names and paths, not assets: opening another scene unloads the assets.</summary>
        sealed class Work
        {
            public readonly HashSet<string> Ids = new();
            public int Rooms, NewIds, Problems;
            readonly Dictionary<string, HashSet<string>> doorsOf = new();
            readonly List<(string room, string door, string target, string targetDoor)> ways = new();
            readonly Dictionary<string, Rect> areas = new();

            public void Go(string mapPath)
            {
                var map = AssetDatabase.LoadAssetAtPath<WorldMap>(mapPath);
                if (map.StartRoom == null || map.IndexOf(map.StartRoom) < 0)
                    Problem($"{mapPath} has no start room, or the start room isn't in its list.");
                var definitions = new List<string>();
                foreach (RoomDefinition room in map.Rooms)
                    if (room == null || definitions.Contains(AssetDatabase.GetAssetPath(room)))
                        Problem($"{mapPath} has an empty entry or the same room twice.");
                    else
                        definitions.Add(AssetDatabase.GetAssetPath(room));
                foreach (string definition in definitions)
                    GoThrough(definition);

                foreach ((string room, string door, string target, string targetDoor) in ways)
                    if (!doorsOf.TryGetValue(target, out HashSet<string> doors) || !doors.Contains(targetDoor))
                        Problem($"Door '{door}' in {room} leads to door '{targetDoor}' in '{target}', which doesn't exist.");
                foreach (KeyValuePair<string, Rect> a in areas)
                    foreach (KeyValuePair<string, Rect> b in areas)
                        if (string.CompareOrdinal(a.Key, b.Key) < 0 && a.Value.Overlaps(b.Value))
                            Problem($"{a.Key} and {b.Key} overlap. Every room needs its own place in the world.");
            }

            void GoThrough(string definitionPath)
            {
                string sceneName = AssetDatabase.LoadAssetAtPath<RoomDefinition>(definitionPath).SceneName;
                if (!doorsOf.TryAdd(sceneName, new HashSet<string>()))
                {
                    Problem($"Two rooms on the map use the scene '{sceneName}'.");
                    return;
                }
                string path = FindScene(sceneName);
                if (path == null)
                {
                    Problem($"{definitionPath}: there is no scene called '{sceneName}'.");
                    return;
                }
                Rooms++;
                NetworkSetup.AddToBuildSettings(path); // before opening it: Netcode only gives ids in scenes that are in the list
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

                var definition = AssetDatabase.LoadAssetAtPath<RoomDefinition>(definitionPath);
                List<Room> rooms = All<Room>(scene);
                if (rooms.Count != 1 || rooms[0].Definition != definition || rooms[0].CameraBounds == null)
                    Problem($"{sceneName} needs exactly one Room component, with {definitionPath} and its camera bounds set.");
                else
                    FillIn(definition, rooms[0], scene);

                foreach (INetworkedGate gate in All<INetworkedGate>(scene))
                    NetworkSetup.MakeGateNetworked((MonoBehaviour)gate);
                foreach (ISaveable saveable in All<ISaveable>(scene))
                    GiveId(((Component)saveable).gameObject, sceneName);

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                // Netcode makes an object's network id from its place in the saved file, when the scene is opened.
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }

            void GiveId(GameObject go, string sceneName)
            {
                if (!go.TryGetComponent(out SaveId saveId))
                    saveId = go.AddComponent<SaveId>();
                if (!string.IsNullOrEmpty(saveId.Id) && Ids.Add(saveId.Id))
                    return; // keeps the one it has; a copy of it comes later and gets a new one
                string id = UniqueId(sceneName, go.name, Ids);
                EnemySetup.Edit(saveId, so => so.FindProperty("id").stringValue = id);
                Ids.Add(id);
                NewIds++;
            }

            void FillIn(RoomDefinition definition, Room room, Scene scene)
            {
                Physics2D.SyncTransforms();
                Bounds bounds = room.CameraBounds.bounds;
                var area = new Rect(bounds.min.x - BoundsInset, bounds.min.y - BoundsInset, bounds.size.x + 2f * BoundsInset, bounds.size.y + 2f * BoundsInset);
                string name = definition.SceneName;
                areas[name] = area;
                if (!area.Contains(room.StartPoint))
                    Problem($"{name}: the start point is outside the room.");

                List<RoomDoor> doors = All<RoomDoor>(scene);
                foreach (RoomDoor door in doors)
                {
                    if (!doorsOf[name].Add(door.Id))
                        Problem($"{name} has two doors called '{door.Id}'.");
                    if (!area.Contains(door.transform.position) || !area.Contains(door.Arrival))
                        Problem($"{name}: door '{door.Id}' or its arrival point is outside the room.");
                    if (door.GetComponent<Collider>().bounds.Contains(door.Arrival + Vector3.up))
                        Problem($"{name}: the arrival point of door '{door.Id}' is inside its own trigger; players would go straight back.");
                    ways.Add((name, door.Id, door.Target != null ? door.Target.SceneName : "", door.TargetDoor));
                }
                var benches = new HashSet<string>();
                foreach (Bench bench in All<Bench>(scene))
                    if (!benches.Add(bench.Id))
                        Problem($"{name} has two benches called '{bench.Id}'.");

                EnemySetup.Edit(definition, so =>
                {
                    so.FindProperty("area").rectValue = area;
                    so.FindProperty("hasBench").boolValue = benches.Count > 0;
                    SerializedProperty exits = so.FindProperty("exits");
                    exits.arraySize = doors.Count;
                    for (int i = 0; i < doors.Count; i++)
                        exits.GetArrayElementAtIndex(i).vector2Value = doors[i].transform.position;
                });
            }

            void Problem(string message)
            {
                Problems++;
                Debug.LogError($"[SaveIdTool] {message}");
            }
        }

        static List<T> All<T>(Scene scene)
        {
            var all = new List<T>();
            foreach (GameObject root in scene.GetRootGameObjects())
                all.AddRange(root.GetComponentsInChildren<T>(true));
            return all;
        }

        static string FindScene(string sceneName)
        {
            foreach (string guid in AssetDatabase.FindAssets($"t:Scene {sceneName}"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == sceneName)
                    return path;
            }
            return null;
        }
    }
}
