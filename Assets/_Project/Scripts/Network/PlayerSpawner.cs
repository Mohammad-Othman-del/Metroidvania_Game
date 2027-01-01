using System.Collections;
using Metroidvania.World;
using Unity.Netcode;
using UnityEngine;

namespace Metroidvania.Network
{
    /// <summary>
    /// Server-side: spawns a character for every player that connects. Slots follow the GDD:
    /// the host plays Forge, the client plays Spark (a choice screen comes later).
    /// In the world of rooms they appear at the last bench, or next to a partner who is already playing.
    /// The NetworkManager's own "Player Prefab" must stay empty so it doesn't spawn a second one.
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    public class PlayerSpawner : MonoBehaviour
    {
        [Tooltip("Character for the host (Forge).")]
        [SerializeField] NetworkObject hostCharacter;
        [Tooltip("Character for the joining player (Spark).")]
        [SerializeField] NetworkObject clientCharacter;
        [Tooltip("Players spawn this far apart along X so they don't overlap.")]
        [SerializeField] float spacing = 2f;

        NetworkManager networkManager;

        void Awake() => networkManager = GetComponent<NetworkManager>();

        void OnEnable() => networkManager.OnClientConnectedCallback += OnClientConnected;

        void OnDisable()
        {
            if (networkManager != null)
                networkManager.OnClientConnectedCallback -= OnClientConnected;
        }

        void OnClientConnected(ulong clientId)
        {
            if (networkManager.IsServer)
                StartCoroutine(Spawn(clientId));
        }

        IEnumerator Spawn(ulong clientId)
        {
            RoomManager rooms = RoomManager.Instance;
            while (rooms != null && !rooms.ReadyForPlayers)
                yield return null; // the first room is still loading, or the partner is between two rooms
            if (!networkManager.IsServer || !networkManager.ConnectedClients.ContainsKey(clientId))
                yield break; // gone again in the meantime
            if (networkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) && client.PlayerObject != null)
                yield break;

            bool isHost = clientId == NetworkManager.ServerClientId;
            NetworkObject prefab = isHost ? hostCharacter : clientCharacter;
            if (prefab == null)
            {
                Debug.LogError($"[PlayerSpawner] No character assigned for the {(isHost ? "host" : "client")}.", this);
                yield break;
            }

            Vector3 position;
            if (rooms != null)
                position = rooms.JoinPosition + new Vector3(0f, 0.05f, 0f);
            else
            {
                GameObject spawn = GameObject.Find("PlayerSpawn");
                Vector3 origin = spawn != null ? spawn.transform.position : Vector3.zero;
                position = origin + new Vector3(isHost ? 0f : spacing, 0.05f, 0f);
            }

            NetworkObject instance = Instantiate(prefab, position, Quaternion.identity);
            instance.SpawnAsPlayerObject(clientId, destroyWithScene: true);
        }
    }
}
