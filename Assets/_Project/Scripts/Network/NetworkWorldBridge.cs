using Metroidvania.Abilities;
using Metroidvania.Combat;
using Metroidvania.World;
using Unity.Netcode;
using UnityEngine;

namespace Metroidvania.Network
{
    /// <summary>
    /// While a session runs, sends clients' world and ability requests to the host: gate actions
    /// (<see cref="GateNetwork"/>), ability unlocks (<see cref="AbilityUnlocks.RequestFromHost"/>) and combo hits on
    /// enemies' bodies (<see cref="AirborneNetwork"/>). On the host it shows spawned enemies to the clients
    /// (<see cref="EnemySpawner"/>).
    /// Registered by <see cref="SessionService"/>; with no session running, nothing is forwarded.
    /// </summary>
    public static class NetworkWorldBridge
    {
        static NetworkManager networkManager;

        static bool IsClientOnly => networkManager != null && networkManager.IsListening && !networkManager.IsServer;

        public static void Register(NetworkManager manager)
        {
            networkManager = manager;
            GateNetwork.ForwardToHost = ForwardGateAction;
            AbilityUnlocks.RequestFromHost = ForwardUnlock;
            AirborneNetwork.SendToHost = ForwardAirAction;
            EnemySpawner.SpawnOnline = SpawnForEveryone;
            EnemySpawner.DespawnOnline = DespawnForEveryone;
        }

        public static void Unregister(NetworkManager manager)
        {
            if (networkManager != manager)
                return;
            networkManager = null;
            GateNetwork.ForwardToHost = null;
            AbilityUnlocks.RequestFromHost = null;
            AirborneNetwork.SendToHost = null;
            EnemySpawner.SpawnOnline = null;
            EnemySpawner.DespawnOnline = null;
        }

        static void SpawnForEveryone(GameObject enemy)
        {
            if (networkManager != null && networkManager.IsServer && enemy.TryGetComponent(out NetworkObject networkObject))
                networkObject.Spawn(destroyWithScene: true);
        }

        static bool DespawnForEveryone(GameObject enemy)
        {
            if (networkManager == null || !networkManager.IsServer || !enemy.TryGetComponent(out NetworkObject networkObject) || !networkObject.IsSpawned)
                return false;
            networkObject.Despawn();
            return true;
        }

        static int ForwardAirAction(AirborneBody body, AirAction action, Vector4 values, GameObject attacker)
        {
            if (!IsClientOnly)
                return -1; // offline or the host: bodies apply it themselves
            var networkBody = body.GetComponent<NetworkAirborneBody>();
            return networkBody != null && networkBody.IsSpawned ? networkBody.Send(action, values, attacker) : -1;
        }

        static bool ForwardGateAction(MonoBehaviour gate, int action)
        {
            if (!IsClientOnly)
                return false; // offline, or we are the host: apply it here
            var networkGate = gate.GetComponentInParent<NetworkGate>();
            if (networkGate == null || !networkGate.IsSpawned)
                return false; // not a networked gate: apply locally
            networkGate.RequestAction(action);
            return true;
        }

        static bool ForwardUnlock(string abilityId, bool unlock)
        {
            if (!IsClientOnly || NetworkAbilityUnlocks.Instance == null || !NetworkAbilityUnlocks.Instance.IsSpawned)
                return false;
            NetworkAbilityUnlocks.Instance.Request(abilityId, unlock);
            return true;
        }
    }
}
