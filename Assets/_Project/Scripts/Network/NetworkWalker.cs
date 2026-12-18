using Metroidvania.Enemies;
using Unity.Netcode;
using Unity.Netcode.Components;

namespace Metroidvania.Network
{
    /// <summary>
    /// Runs the walker's AI on the host only (GDD: enemy AI on the host, clients receive state).
    /// The host's NetworkTransform sends the position; this sends the state and facing, so clients
    /// show the same wind-up glow, attack slash and death at the same time as the host.
    /// Health and hits go through NetworkHealth like every other damageable.
    /// </summary>
    [UnityEngine.RequireComponent(typeof(Walker))]
    [UnityEngine.DisallowMultipleComponent]
    public class NetworkWalker : NetworkBehaviour
    {
        readonly NetworkVariable<byte> state = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<sbyte> facing = new(1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        Walker walker;
        NetworkTransform networkTransform;

        void Awake()
        {
            walker = GetComponent<Walker>();
            networkTransform = GetComponent<NetworkTransform>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                walker.StateChanged += OnServerStateChanged;
                return;
            }

            walker.enabled = false; // only the host thinks; this copy just shows
            walker.ShowRemote((Walker.State)state.Value, facing.Value, justEntered: false);
            state.OnValueChanged += OnStateChanged;
            facing.OnValueChanged += OnFacingChanged;
        }

        public override void OnNetworkDespawn()
        {
            walker.StateChanged -= OnServerStateChanged;
            state.OnValueChanged -= OnStateChanged;
            facing.OnValueChanged -= OnFacingChanged;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer)
                return;
            state.Value = (byte)walker.CurrentState; // only sent when it changes
            facing.Value = (sbyte)walker.Facing;
        }

        void OnServerStateChanged(Walker.State previous, Walker.State next)
        {
            // Respawning moves it across the level: jump there instead of sliding on clients.
            if (previous == Walker.State.Dead && next != Walker.State.Dead && networkTransform != null)
                networkTransform.Teleport(transform.position, transform.rotation, transform.localScale);

            state.Value = (byte)next; // send right away so short states (the attack) are never skipped
        }

        void OnStateChanged(byte previous, byte next) =>
            walker.ShowRemote((Walker.State)next, facing.Value, justEntered: true);

        void OnFacingChanged(sbyte previous, sbyte next) =>
            walker.ShowRemote((Walker.State)state.Value, next, justEntered: false);
    }
}
