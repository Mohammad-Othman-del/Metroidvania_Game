using Metroidvania.Enemies;
using Metroidvania.Player;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace Metroidvania.Network
{
    /// <summary>
    /// Runs any enemy's AI on the host only (GDD: enemy AI on the host, clients receive state). Works with every
    /// <see cref="EnemyBase"/>: walker, drone, turret...
    /// The host's NetworkTransform (if it moves) sends the position; this sends the state, the facing, where it aims,
    /// its shots, whether it is shocked or dazed and the player it holds, so clients show the same wind-up glow, attack and death as the host.
    /// Health and hits go through NetworkHealth like every other damageable.
    /// </summary>
    [RequireComponent(typeof(EnemyBase))]
    [DisallowMultipleComponent]
    public class NetworkEnemy : NetworkBehaviour
    {
        const float AimStep = 0.5f;       // degrees the aim must change before it is sent
        const float AimSmoothing = 20f;   // how quickly a client's copy turns to the host's aim

        readonly NetworkVariable<byte> state = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<sbyte> facing = new(1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<float> aim = new(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        readonly NetworkVariable<bool> stunned = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        readonly NetworkVariable<bool> dazed = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<ulong> held = new(Nobody, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        const ulong Nobody = ulong.MaxValue;
        readonly NetworkVariable<bool> squadAim = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server); // squad aim line

        EnemyBase enemy;
        NetworkTransform networkTransform; // null on enemies that never move (turrets)
        float shownAim;

        void Awake()
        {
            enemy = GetComponent<EnemyBase>();
            networkTransform = GetComponent<NetworkTransform>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                enemy.StateChanged += OnServerStateChanged;
                enemy.ShotFired += OnServerShotFired;
                if (enemy.Squad != null)
                    enemy.Squad.Signalled += OnServerSignalled;
                return;
            }

            enemy.enabled = false; // only the host thinks; this copy just shows
            enemy.ShowRemote((EnemyBase.State)state.Value, facing.Value, justEntered: false);
            shownAim = aim.Value;
            enemy.ShowAim(shownAim);
            state.OnValueChanged += OnStateChanged;
            facing.OnValueChanged += OnFacingChanged;
        }

        public override void OnNetworkDespawn()
        {
            enemy.StateChanged -= OnServerStateChanged;
            enemy.ShotFired -= OnServerShotFired;
            if (enemy.Squad != null)
                enemy.Squad.Signalled -= OnServerSignalled;
            state.OnValueChanged -= OnStateChanged;
            facing.OnValueChanged -= OnFacingChanged;
            enemy.ShowStunned(false);
            enemy.ShowDazed(false);
            if (!IsServer)
                enemy.ShowHeld(null);
        }

        void Update()
        {
            if (!IsSpawned)
                return;
            if (!IsServer)
            {
                shownAim = Mathf.LerpAngle(shownAim, aim.Value, 1f - Mathf.Exp(-AimSmoothing * Time.deltaTime));
                enemy.ShowAim(shownAim);
                enemy.ShowStunned(stunned.Value);
                enemy.ShowDazed(dazed.Value);
                enemy.ShowHeld((EnemyBase.State)state.Value == EnemyBase.State.Grab ? HeldPlayer() : null);
                if (enemy.Squad != null)
                    enemy.Squad.ShowRemoteSquadAim(squadAim.Value);
                return;
            }
            stunned.Value = enemy.IsStunned;
            dazed.Value = enemy.IsDazed;
            squadAim.Value = enemy.Squad != null && enemy.Squad.InSquad && enemy.Squad.Order.HasAim;
            held.Value = enemy.Held != null && enemy.Held.TryGetComponent(out NetworkObject player) && player.IsSpawned ? player.NetworkObjectId : Nobody;
            state.Value = (byte)enemy.CurrentState; // only sent when it changes
            facing.Value = (sbyte)enemy.Facing;
            if (Mathf.Abs(Mathf.DeltaAngle(aim.Value, enemy.AimAngle)) >= AimStep)
                aim.Value = enemy.AimAngle;
        }

        PlayerController HeldPlayer() =>
            NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(held.Value, out NetworkObject player) && player != null
            && player.TryGetComponent(out PlayerController controller) ? controller : null;

        void OnServerStateChanged(EnemyBase.State previous, EnemyBase.State next)
        {
            // Respawning moves it across the level: jump there instead of sliding on clients.
            if (previous == EnemyBase.State.Dead && next != EnemyBase.State.Dead && networkTransform != null)
                networkTransform.Teleport(transform.position, transform.rotation, transform.localScale);

            state.Value = (byte)next; // send right away so short states (the attack) are never skipped
        }

        void OnServerShotFired(Vector2 from, float angle) => ShowShotRpc(from, angle);

        /// <summary>Clients: the host's enemy fired. Only a picture of the shot: the host's own one deals the damage.</summary>
        [Rpc(SendTo.NotServer)]
        void ShowShotRpc(Vector2 from, float angle)
        {
            enemy.ShowShot(from, angle);
            if (TryGetComponent(out EnemyModelLink model))
                model.ShowShot(); // recoil and muzzle flash
        }

        void OnServerSignalled() => SignalRpc();

        /// <summary>Clients: a squad enemy gives the team-move signal. Only the blink and beep are sent, never the plan.</summary>
        [Rpc(SendTo.NotServer)]
        void SignalRpc()
        {
            if (enemy.Squad != null)
                enemy.Squad.ShowSignal();
        }

        void OnStateChanged(byte previous, byte next) =>
            enemy.ShowRemote((EnemyBase.State)next, facing.Value, justEntered: true);

        void OnFacingChanged(sbyte previous, sbyte next) =>
            enemy.ShowRemote((EnemyBase.State)state.Value, next, justEntered: false);
    }
}
