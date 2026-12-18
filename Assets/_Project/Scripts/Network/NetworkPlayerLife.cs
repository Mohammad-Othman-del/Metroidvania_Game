using Metroidvania.Player;
using Unity.Netcode;

namespace Metroidvania.Network
{
    /// <summary>
    /// Syncs a player's life state (alive / downed / respawning), revive progress and downed timer
    /// from the host to everyone. The host's CoopRules makes the decisions; other machines show them,
    /// and the owner's machine reacts (gets up when revived, moves to the respawn point).
    /// </summary>
    [UnityEngine.RequireComponent(typeof(PlayerLife))]
    [UnityEngine.DisallowMultipleComponent]
    public class NetworkPlayerLife : NetworkBehaviour
    {
        readonly NetworkVariable<byte> state = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<float> reviveProgress = new(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<double> downedUntil = new(0d, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        PlayerLife life;

        void Awake() => life = GetComponent<PlayerLife>();

        public override void OnNetworkSpawn()
        {
            if (IsServer)
                return; // the host writes in Update

            life.IsMirror = true;
            Apply();
            state.OnValueChanged += OnChanged;
            reviveProgress.OnValueChanged += OnProgressChanged;
            downedUntil.OnValueChanged += OnTimeChanged;
        }

        public override void OnNetworkDespawn()
        {
            state.OnValueChanged -= OnChanged;
            reviveProgress.OnValueChanged -= OnProgressChanged;
            downedUntil.OnValueChanged -= OnTimeChanged;
            life.IsMirror = false;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer)
                return;

            // Network variables only send when the value actually changes.
            state.Value = (byte)life.State;
            downedUntil.Value = life.DownedUntil;
            // Round progress so a slowly filling bar doesn't send an update every single frame.
            reviveProgress.Value = UnityEngine.Mathf.Round(life.ReviveProgress * 50f) / 50f;
        }

        void OnChanged(byte previous, byte next) => Apply();
        void OnProgressChanged(float previous, float next) => Apply();
        void OnTimeChanged(double previous, double next) => Apply();

        void Apply() => life.ApplyFromNetwork((LifeState)state.Value, reviveProgress.Value, downedUntil.Value);
    }
}
