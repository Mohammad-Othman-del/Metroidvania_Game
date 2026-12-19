using Metroidvania.Abilities;
using Metroidvania.Combat;
using Metroidvania.Input;
using Metroidvania.Player;
using Metroidvania.Player.States;
using Unity.Cinemachine;
using Unity.Netcode;
using UnityEngine;

namespace Metroidvania.Network
{
    /// <summary>
    /// Connects a player character to Netcode. Movement is owner-authoritative (GDD section 7):
    /// the owning machine runs the controller with its own input, and its NetworkTransform
    /// (Authority Mode: Owner) sends the position to everyone else. Remote copies only display it.
    /// Outside a network session this component does nothing, so the same prefab still works offline.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    [DisallowMultipleComponent]
    public class NetworkPlayer : NetworkBehaviour, IInvulnerabilitySource
    {
        // Owner writes, everyone reads. Sent only when the value changes.
        readonly NetworkVariable<sbyte> facing = new(1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<byte> state = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        PlayerController controller;
        HumanInputProvider humanInput;
        CameraFollowTarget cameraTarget;
        AbilityController abilities;

        /// <summary>Movement state as seen by everyone (for animation and UI later).</summary>
        public PlayerStateId State => (PlayerStateId)state.Value;

        /// <summary>
        /// On machines that don't control this character (e.g. the host judging a client's dodge),
        /// the synced state decides. The owner's own controller covers its machine.
        /// </summary>
        public bool IsInvulnerable => IsSpawned && !IsOwner && State == PlayerStateId.Dodge;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            humanInput = GetComponent<HumanInputProvider>();
            cameraTarget = GetComponent<CameraFollowTarget>();
            abilities = GetComponent<AbilityController>();
        }

        public override void OnNetworkSpawn()
        {
            bool local = IsOwner;

            // Only the owner simulates and reads input; remote copies just follow the network.
            controller.enabled = local;
            if (humanInput != null)
                humanInput.enabled = local;
            if (cameraTarget != null)
                cameraTarget.enabled = local;

            name = $"{name.Replace("(Clone)", "")} [{(local ? "local" : "remote")} {OwnerClientId}]";

            if (local)
                PointCameraAtMe();
            if (local && abilities != null)
                abilities.Used += OnAbilityUsed;
            if (!local)
                controller.LaunchRequested += OnLaunchRequested;
        }

        public override void OnNetworkDespawn()
        {
            if (abilities != null)
                abilities.Used -= OnAbilityUsed;
            controller.LaunchRequested -= OnLaunchRequested;
        }

        // Forge launched this character on a machine that only displays it: the owner applies the launch.
        void OnLaunchRequested(float height) => LaunchRpc(height);

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Everyone)]
        void LaunchRpc(float height) => controller.Launch(height);

        // Show the partner what ability we just used (e.g. Spark's bolt flying). Effects stay on this machine.
        void OnAbilityUsed(AbilityDefinition ability) => AbilityUsedRpc((byte)abilities.IndexOf(ability));

        [Rpc(SendTo.NotMe)]
        void AbilityUsedRpc(byte index)
        {
            if (abilities != null)
                abilities.PlayRemote(index);
        }

        void Update()
        {
            if (!IsSpawned)
                return;

            if (IsOwner)
            {
                facing.Value = (sbyte)controller.Facing;
                state.Value = (byte)controller.State;
            }
            else
            {
                controller.ShowFacing(facing.Value);
                controller.ShowRemoteState(State); // e.g. lets the host judge a remote Forge's Shield Brace
                controller.SetCollapsed(State == PlayerStateId.Dead);
            }
        }

        void PointCameraAtMe()
        {
            var vcam = FindFirstObjectByType<CinemachineCamera>();
            if (vcam == null)
                return;

            vcam.Follow = cameraTarget != null && cameraTarget.Target != null ? cameraTarget.Target : transform;
            vcam.PreviousStateIsValid = false; // snap to the player instead of panning from the spawn view
        }
    }
}
