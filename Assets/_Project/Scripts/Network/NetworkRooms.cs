using System.Collections;
using System.Collections.Generic;
using Metroidvania.Player;
using Metroidvania.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Metroidvania.Network
{
    /// <summary>
    /// Rooms online (see <see cref="RoomManager"/>): the host loads and unloads them for everyone, a client asks the host when
    /// it walks into a door, and the host tells each machine when to move its own player. Also shares where players come
    /// back and which rooms were found. Lives on the WorldState network object in the Persistent scene; the host's session
    /// starting is what starts the world.
    /// </summary>
    [DisallowMultipleComponent]
    public class NetworkRooms : NetworkBehaviour, IRoomNetwork
    {
        const float MaxDoorDistance = 6f; // a client's position lags a little

        readonly NetworkVariable<Vector3> respawnPosition = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        NetworkList<byte> found; // room numbers on the map

        RoomManager rooms;
        string finishedScene; // the last scene everyone finished loading or unloading

        bool IRoomNetwork.IsHost => IsServer;

        void Awake() => found = new NetworkList<byte>();

        public override void OnNetworkSpawn()
        {
            rooms = RoomManager.Instance;
            RoomManager.Network = this;
            if (IsServer)
            {
                NetworkManager.SceneManager.OnLoadEventCompleted += OnSceneEventDone;
                NetworkManager.SceneManager.OnUnloadEventCompleted += OnSceneEventDone;
                WorldProgress.FoundChanged += PushFound;
                rooms.Begin();
                PushFound();
                return;
            }
            rooms.BeginAsClient();
            rooms.RespawnPosition = respawnPosition.Value;
            respawnPosition.OnValueChanged += OnRespawnChanged;
            found.OnListChanged += OnFoundChanged;
            ApplyFound();
        }

        public override void OnNetworkDespawn()
        {
            WorldProgress.FoundChanged -= PushFound;
            respawnPosition.OnValueChanged -= OnRespawnChanged;
            found.OnListChanged -= OnFoundChanged;
            if (IsServer && NetworkManager.SceneManager != null)
            {
                NetworkManager.SceneManager.OnLoadEventCompleted -= OnSceneEventDone;
                NetworkManager.SceneManager.OnUnloadEventCompleted -= OnSceneEventDone;
            }
            if (ReferenceEquals(RoomManager.Network, this))
                RoomManager.Network = null;
            if (rooms != null)
                rooms.Stop(); // the session ended: back to the title
        }

        void Update()
        {
            if (IsSpawned && IsServer)
                respawnPosition.Value = rooms.RespawnPosition; // only sent when it changes
        }

        // ------------------------------------------------------------------ loading (host)

        public IEnumerator Load(string sceneName)
        {
            finishedScene = null;
            SceneEventProgressStatus status;
            while ((status = NetworkManager.SceneManager.LoadScene(sceneName, LoadSceneMode.Additive)) == SceneEventProgressStatus.SceneEventInProgress)
                yield return null; // one at a time
            yield return WaitFor(sceneName, status);
        }

        public IEnumerator Unload(string sceneName)
        {
            finishedScene = null;
            SceneEventProgressStatus status;
            while ((status = NetworkManager.SceneManager.UnloadScene(SceneManager.GetSceneByName(sceneName))) == SceneEventProgressStatus.SceneEventInProgress)
                yield return null;
            yield return WaitFor(sceneName, status);
        }

        IEnumerator WaitFor(string sceneName, SceneEventProgressStatus status)
        {
            if (status != SceneEventProgressStatus.Started)
            {
                Debug.LogError($"[NetworkRooms] Netcode can't change '{sceneName}': {status}.", this);
                yield break;
            }
            while (finishedScene != sceneName)
                yield return null;
        }

        void OnSceneEventDone(string sceneName, LoadSceneMode mode, List<ulong> completed, List<ulong> timedOut) => finishedScene = sceneName;

        // ------------------------------------------------------------------ doors

        public void AskToCross(RoomDoor door)
        {
            Room room = Room.At(door.Arrival);
            if (room != null)
                CrossRpc((byte)rooms.Map.IndexOf(room.Definition), door.Id);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void CrossRpc(byte roomNumber, FixedString32Bytes doorId, RpcParams rpcParams = default)
        {
            NetworkObject character = NetworkManager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId, out NetworkClient client)
                ? client.PlayerObject : null;
            if (character == null || !character.TryGetComponent(out PlayerController player))
                return;
            Room room = Room.Find(rooms.Map.At(roomNumber));
            RoomDoor door = room != null ? room.Door(doorId.ToString()) : null;
            if (door == null || Vector2.Distance(player.transform.position, door.transform.position) > MaxDoorDistance)
                TurnAway(player); // that door isn't there, or they aren't at it
            else
                rooms.Cross(door, player);
        }

        public void TurnAway(PlayerController player)
        {
            if (player.TryGetComponent(out NetworkObject character) && character.IsSpawned)
                TurnAwayRpc(RpcTarget.Single(character.OwnerClientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void TurnAwayRpc(RpcParams target) => rooms.LeaveDark();

        public void Darken(PlayerController player)
        {
            if (player.TryGetComponent(out NetworkObject character) && character.IsSpawned)
                DarkenRpc(RpcTarget.Single(character.OwnerClientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void DarkenRpc(RpcParams target) => rooms.GoDark();

        public void Move(PlayerController player, Vector3 position, string notice)
        {
            if (player.TryGetComponent(out NetworkObject character) && character.IsSpawned)
                MoveRpc(position, notice, RpcTarget.Single(character.OwnerClientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void MoveRpc(Vector3 position, FixedString64Bytes notice, RpcParams target) => rooms.MoveHere(position, notice.ToString());

        // ------------------------------------------------------------------ what everyone knows

        void OnRespawnChanged(Vector3 previous, Vector3 next) => rooms.RespawnPosition = next;

        void PushFound()
        {
            var numbers = new List<byte>();
            foreach (string scene in WorldProgress.Found)
            {
                int number = rooms.Map.IndexOf(rooms.Map.Find(scene));
                if (number >= 0) // a room from an old save may be gone
                    numbers.Add((byte)number);
            }
            for (int i = 0; i < numbers.Count; i++)
                if (i >= found.Count)
                    found.Add(numbers[i]);
                else if (found[i] != numbers[i])
                    found[i] = numbers[i];
            while (found.Count > numbers.Count)
                found.RemoveAt(found.Count - 1);
        }

        void OnFoundChanged(NetworkListEvent<byte> change) => ApplyFound();

        void ApplyFound()
        {
            var scenes = new List<string>();
            foreach (byte number in found)
                if (rooms.Map.At(number) != null)
                    scenes.Add(rooms.Map.At(number).SceneName);
            WorldProgress.SetFound(scenes);
        }
    }
}
