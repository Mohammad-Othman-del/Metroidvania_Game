using System;
using System.Collections.Generic;
using Metroidvania.Abilities;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// What the players have done in this world so far: what is done for good, which rooms they found, and the last bench.
    /// It stays in memory while rooms come and go. Resting at a bench writes it to the save file; anything after
    /// the last rest is lost when the game is closed. Online the host owns it; clients only get the found rooms.
    /// </summary>
    public static class WorldProgress
    {
        static readonly HashSet<string> done = new();
        static readonly List<string> found = new();

        /// <summary>The last bench: its room's scene and its id. Empty = a new game.</summary>
        public static string BenchRoom { get; private set; } = "";
        public static string Bench { get; private set; } = "";

        /// <summary>Rooms visited, in the order they were found.</summary>
        public static IReadOnlyList<string> Found => found;

        /// <summary>A room was found, or everything was replaced.</summary>
        public static event Action FoundChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            FoundChanged = null;
            Load(null);
        }

        public static bool IsDone(string id) => done.Contains(id);
        public static void MarkDone(string id) => done.Add(id);

        public static bool IsFound(string room) => found.Contains(room);

        public static void MarkFound(string room)
        {
            if (found.Contains(room))
                return;
            found.Add(room);
            FoundChanged?.Invoke();
        }

        /// <summary>Clients: the host's found rooms.</summary>
        public static void SetFound(IEnumerable<string> rooms)
        {
            found.Clear();
            found.AddRange(rooms);
            FoundChanged?.Invoke();
        }

        public static void SetBench(string room, string bench)
        {
            BenchRoom = room;
            Bench = bench;
        }

        /// <summary>Starts from a save. Null = from nothing.</summary>
        public static void Load(SaveData save)
        {
            done.Clear();
            BenchRoom = save?.room ?? "";
            Bench = save?.bench ?? "";
            if (save != null)
                done.UnionWith(save.done);
            SetFound(save != null ? save.rooms : Array.Empty<string>());
        }

        /// <summary>Everything the save file holds, as it is now.</summary>
        public static SaveData ToSave(string zone) => new()
        {
            zone = zone,
            room = BenchRoom,
            bench = Bench,
            forgeAbilities = new List<string>(AbilityUnlocks.Instance.UnlockedIds(CharacterSlot.Forge)),
            sparkAbilities = new List<string>(AbilityUnlocks.Instance.UnlockedIds(CharacterSlot.Spark)),
            scrap = ScrapField.Total,
            done = new List<string>(done),
            rooms = new List<string>(found),
        };

        /// <summary>The save's abilities the way <see cref="AbilityUnlocks.Restore"/> takes them.</summary>
        public static IEnumerable<(CharacterSlot slot, string id)> AbilitiesOf(SaveData save)
        {
            if (save == null)
                yield break;
            foreach (string id in save.forgeAbilities)
                yield return (CharacterSlot.Forge, id);
            foreach (string id in save.sparkAbilities)
                yield return (CharacterSlot.Spark, id);
        }
    }
}
