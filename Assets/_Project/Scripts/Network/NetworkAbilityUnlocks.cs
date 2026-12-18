using System.Collections.Generic;
using Metroidvania.Abilities;
using Unity.Collections;
using Unity.Netcode;

namespace Metroidvania.Network
{
    /// <summary>
    /// Syncs which abilities each character has unlocked, from the host to everyone (the host's save is
    /// the world save, GDD section 6). Clients' unlock requests (a shrine, the debug panel) come here
    /// and the host applies them. Lives on the scene's WorldState network object.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public class NetworkAbilityUnlocks : NetworkBehaviour
    {
        NetworkList<FixedString64Bytes> entries; // "Slot:ability_id"
        AbilityUnlocks unlocks;

        public static NetworkAbilityUnlocks Instance { get; private set; }

        void Awake() => entries = new NetworkList<FixedString64Bytes>();

        public override void OnNetworkSpawn()
        {
            Instance = this;
            unlocks = AbilityUnlocks.Instance;

            if (IsServer)
            {
                unlocks.Changed += OnServerChanged;
                PushAll();
            }
            else
            {
                Apply();
                entries.OnListChanged += OnListChanged;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this)
                Instance = null;
            if (unlocks != null)
                unlocks.Changed -= OnServerChanged;
            entries.OnListChanged -= OnListChanged;
        }

        /// <summary>Clients: ask the host to unlock (or lock, for testing) an ability.</summary>
        public void Request(string abilityId, bool unlock) => RequestRpc(abilityId, unlock);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void RequestRpc(FixedString64Bytes abilityId, bool unlock)
        {
            AbilityDefinition ability = unlocks.Find(abilityId.ToString());
            if (ability == null)
                return;
            if (unlock)
                unlocks.Unlock(ability);
            else
                unlocks.Lock(ability);
        }

        void OnServerChanged(AbilityDefinition ability) => PushAll();

        void PushAll()
        {
            entries.Clear();
            foreach (var (slot, id) in unlocks.AllUnlocked())
                entries.Add(new FixedString64Bytes($"{slot}:{id}"));
        }

        void OnListChanged(NetworkListEvent<FixedString64Bytes> change) => Apply();

        void Apply()
        {
            var list = new List<(CharacterSlot, string)>();
            foreach (FixedString64Bytes entry in entries)
            {
                string text = entry.ToString();
                int colon = text.IndexOf(':');
                if (colon > 0 && System.Enum.TryParse(text.Substring(0, colon), out CharacterSlot slot))
                    list.Add((slot, text.Substring(colon + 1)));
            }
            unlocks.ApplyFromNetwork(list);
        }
    }
}
