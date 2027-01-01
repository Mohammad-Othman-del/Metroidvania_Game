using System;
using System.Collections.Generic;

namespace Metroidvania.World
{
    /// <summary>
    /// What the save file holds (GDD section 6), written as JSON. Only the host saves: their file is the world.
    /// Abilities belong to the character, not to the player, so either person can host.
    /// </summary>
    [Serializable]
    public class SaveData
    {
        public int version = 1;
        /// <summary>The last bench: its zone, the room it is in and its id in that room.</summary>
        public string zone = "";
        public string room = "";
        public string bench = "";
        public List<string> forgeAbilities = new();
        public List<string> sparkAbilities = new();
        public int scrap;
        /// <summary>Ids of everything that is done for good: opened doors, broken floors, cleared arenas.</summary>
        public List<string> done = new();
        /// <summary>Rooms on the map.</summary>
        public List<string> rooms = new();
    }
}
