using System.Collections;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// How rooms work online, without this code knowing the network. NetworkRooms registers itself in
    /// <see cref="RoomManager.Network"/> while a session runs; playing alone it is null and rooms load only here.
    /// </summary>
    public interface IRoomNetwork
    {
        bool IsHost { get; }

        /// <summary>Host: loads a room's scene for everyone. Done when every machine has it.</summary>
        IEnumerator Load(string sceneName);

        /// <summary>Host: unloads a room's scene for everyone.</summary>
        IEnumerator Unload(string sceneName);

        /// <summary>Client: my character walked into this door.</summary>
        void AskToCross(RoomDoor door);

        /// <summary>Host: has the machine that controls this player move them (see <see cref="RoomManager.MoveHere"/>).</summary>
        void Move(PlayerController player, Vector3 position, string notice);

        /// <summary>Host: this player's door didn't work; their screen comes back.</summary>
        void TurnAway(PlayerController player);

        /// <summary>Host: this player's screen goes black until they are moved (the level is being reset).</summary>
        void Darken(PlayerController player);
    }
}
