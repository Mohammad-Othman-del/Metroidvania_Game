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
        PlayerCombat combat;
        ComboValidator validator; // host only: checks this client's combo steps and hits
        byte stepSerial;          // owner: counts combo steps, so each swing's hits can be told apart

        /// <summary>Owner: the counter of the combo step playing now (sent with each hit).</summary>
        public byte CurrentStepSerial => stepSerial;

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
            combat = GetComponent<PlayerCombat>();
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
            if (local && controller.ComboRunner != null)
                controller.ComboRunner.StepStarted += OnComboStepStarted;
            if (local && combat != null)
                combat.SlamLanded += OnSlamLanded;
            if (IsServer && !local && combat != null && combat.HasCombos)
                validator = new ComboValidator(combat.Combo, combat.Tuning);
            if (!local)
                controller.LaunchRequested += OnLaunchRequested;
        }

        public override void OnNetworkDespawn()
        {
            if (abilities != null)
                abilities.Used -= OnAbilityUsed;
            controller.LaunchRequested -= OnLaunchRequested;
            if (controller.ComboRunner != null)
                controller.ComboRunner.StepStarted -= OnComboStepStarted;
            if (combat != null)
                combat.SlamLanded -= OnSlamLanded;
            validator = null;
        }

        // ------------------------------------------------------------------ combos

        // Each combo step goes to everyone else: the partner sees the right attack, and the host checks the sequence.
        void OnComboStepStarted(ComboStep step)
        {
            stepSerial++;
            ComboStepRpc((short)combat.Combo.IndexOf(step), stepSerial);
        }

        [Rpc(SendTo.NotMe)]
        void ComboStepRpc(short index, byte serial)
        {
            if (validator != null)
                validator.OnStepStarted(index, serial, Time.timeAsDouble);
            if (combat != null)
                combat.PlayRemoteStep(index);
        }

        void OnSlamLanded() => SlamLandedRpc();

        [Rpc(SendTo.NotMe)]
        void SlamLandedRpc()
        {
            if (combat != null)
                combat.PlayRemoteSlamLanding();
        }

        /// <summary>
        /// Host: could this client's character have landed combo step <paramref name="index"/> (announced as
        /// <paramref name="serial"/>) on a target at <paramref name="targetPosition"/> now? Gives the host's own attack.
        /// </summary>
        internal bool CheckComboHit(int index, byte serial, Vector3 targetPosition, out AttackDefinition attack)
        {
            attack = null;
            return validator != null
                   && validator.CheckHit(index, serial, Time.timeAsDouble, targetPosition - transform.position, out attack);
        }

        /// <summary>Host: is this client's current combo step (accepted, recent) this kind of attack?</summary>
        internal bool CurrentStepIs(AttackKind kind) => validator != null && validator.CurrentStepIs(kind, Time.timeAsDouble);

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
