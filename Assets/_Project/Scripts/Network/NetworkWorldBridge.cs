using Metroidvania.Abilities;
using Metroidvania.World;
using Unity.Netcode;
using UnityEngine;

namespace Metroidvania.Network
{
    /// <summary>
    /// While a session runs, sends clients' world and ability requests to the host: gate actions
    /// (<see cref="GateNetwork"/>) and ability unlocks (<see cref="AbilityUnlocks.RequestFromHost"/>).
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
        }

        public static void Unregister(NetworkManager manager)
        {
            if (networkManager != manager)
                return;
            networkManager = null;
            GateNetwork.ForwardToHost = null;
            AbilityUnlocks.RequestFromHost = null;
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
