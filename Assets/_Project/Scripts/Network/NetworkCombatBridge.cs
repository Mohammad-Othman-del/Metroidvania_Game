using Metroidvania.Combat;
using Unity.Netcode;
using UnityEngine;

namespace Metroidvania.Network
{
    /// <summary>
    /// Plugs Netcode into the combat code (see <see cref="ICombatNetwork"/>). Registered by
    /// <see cref="SessionService"/>; while no session is running it behaves exactly like offline.
    /// </summary>
    public sealed class NetworkCombatBridge : ICombatNetwork
    {
        readonly NetworkManager networkManager;

        public NetworkCombatBridge(NetworkManager networkManager) => this.networkManager = networkManager;

        bool Online => networkManager != null && networkManager.IsListening;

        public double SharedTime => Online ? networkManager.ServerTime.Time : Time.time;

        public bool IsAuthority => !Online || networkManager.IsServer;

        public bool SimulatesHitsFor(GameObject attacker)
        {
            if (!Online || attacker == null)
                return true;

            // Networked attackers: players on their owner's machine, enemies (owned by the host) on the host.
            if (attacker.TryGetComponent(out NetworkObject networkObject) && networkObject.IsSpawned)
                return networkObject.IsOwner;

            // Scene hazards and anything else without a network identity: the host decides.
            return networkManager.IsServer;
        }

        public bool IsLocallyControlled(GameObject character)
        {
            if (!Online || character == null)
                return true;
            return !character.TryGetComponent(out NetworkObject networkObject) || !networkObject.IsSpawned || networkObject.IsOwner;
        }

        public bool TryRoute(Hurtbox target, in DamageInfo info)
        {
            if (!Online)
                return false;

            var networkHealth = target.GetComponentInParent<NetworkHealth>();
            if (networkHealth == null || !networkHealth.IsSpawned)
                return false; // not networked: apply locally

            networkHealth.SubmitHit(info);
            return true;
        }
    }
}
