using Metroidvania.World;
using Unity.Netcode;

namespace Metroidvania.Network
{
    /// <summary>
    /// Syncs one gate (power node, slam plate, cracked floor, ability door, shrine) from the host to
    /// everyone, and carries clients' requests ("my bolt hit you", "my character reached you") to the
    /// host, which applies them. The gate logic itself lives in its <see cref="INetworkedGate"/> component.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public class NetworkGate : NetworkBehaviour
    {
        readonly NetworkVariable<int> state = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<double> time = new(0d, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        INetworkedGate gate;

        void Awake() => gate = GetComponent<INetworkedGate>();

        public override void OnNetworkSpawn()
        {
            if (gate == null)
            {
                UnityEngine.Debug.LogWarning($"NetworkGate on '{name}' has no gate component (INetworkedGate) to sync.", this);
                return;
            }

            if (IsServer)
            {
                gate.NetworkStateChanged += Push;
                Push();
            }
            else
            {
                Metroidvania.Combat.CombatFeedback.Silently(Apply); // how it is now, not something that just happened
                state.OnValueChanged += OnStateChanged;
                time.OnValueChanged += OnTimeChanged;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (gate == null)
                return;
            gate.NetworkStateChanged -= Push;
            state.OnValueChanged -= OnStateChanged;
            time.OnValueChanged -= OnTimeChanged;
        }

        /// <summary>Clients: ask the host to perform this action on the gate.</summary>
        public void RequestAction(int action) => ActionRpc(action);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void ActionRpc(int action) => gate?.PerformNetworkAction(action);

        void Push()
        {
            state.Value = gate.NetworkState;
            time.Value = gate.NetworkTime;
        }

        void OnStateChanged(int previous, int next) => Apply();
        void OnTimeChanged(double previous, double next) => Apply();
        void Apply() => gate.ApplyNetworkState(state.Value, time.Value);
    }
}
