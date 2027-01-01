using System;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>Every room in the game, and the one a new game starts in. New rooms are added at the end.</summary>
    [CreateAssetMenu(menuName = "Metroidvania/World Map", fileName = "SO_WorldMap")]
    public class WorldMap : ScriptableObject
    {
        [SerializeField] RoomDefinition startRoom;
        [SerializeField] RoomDefinition[] rooms = Array.Empty<RoomDefinition>();

        public RoomDefinition StartRoom => startRoom;
        public RoomDefinition[] Rooms => rooms;

        public RoomDefinition Find(string sceneName)
        {
            foreach (RoomDefinition room in rooms)
                if (room != null && room.SceneName == sceneName)
                    return room;
            return null;
        }

        /// <summary>The room's number, for network messages. -1 if it isn't on the map.</summary>
        public int IndexOf(RoomDefinition room) => Array.IndexOf(rooms, room);

        public RoomDefinition At(int index) => index >= 0 && index < rooms.Length ? rooms[index] : null;
    }
}
