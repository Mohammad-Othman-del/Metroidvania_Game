using Metroidvania.Combat;
using Metroidvania.Player;
using Unity.Netcode;
using UnityEngine;

namespace Metroidvania.Network
{
    /// <summary>
    /// Online, the host owns an enemy's <see cref="AirborneBody"/> (GDD: the host runs all enemies). Its state is
    /// synced to everyone (the position goes through the enemy's NetworkTransform). A client's launch, hold,
    /// knock-away or slam is predicted on that client and sent here as a request; the host checks it (the
    /// client's own character, close enough, and its current combo step really is that kind of attack), applies
    /// it with numbers from its own data, and answers yes or no so the client can keep or undo its prediction.
    /// </summary>
    [RequireComponent(typeof(AirborneBody))]
    [DisallowMultipleComponent]
    public class NetworkAirborneBody : NetworkBehaviour
    {
        const float MaxRequestReach = 6f; // metres between attacker and enemy, generous for lag
        const float MaxSideShift = 3f;    // a launch may move the enemy at most this far sideways
        const float MaxHoldTime = 2f;
        const float MaxKnockSpeed = 20f;
        const float MaxKnockUp = 10f;
        const float MaxPinTime = 1.5f;
        const float SpikeReach = 12f;     // the thrown spike flies up to 8 m from Spark

        readonly NetworkVariable<byte> state = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        AirborneBody body;
        int nextRequest;

        void Awake() => body = GetComponent<AirborneBody>();

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                body.StateChanged += OnServerStateChanged;
                state.Value = (byte)body.State;
            }
            else
            {
                body.HostState = (AirborneBody.AirState)state.Value;
                state.OnValueChanged += OnStateChanged;
            }
        }

        public override void OnNetworkDespawn()
        {
            body.StateChanged -= OnServerStateChanged;
            state.OnValueChanged -= OnStateChanged;
            body.HostState = null;
        }

        void OnServerStateChanged(AirborneBody.AirState previous, AirborneBody.AirState next) => state.Value = (byte)next;
        void OnStateChanged(byte previous, byte next) => body.HostState = (AirborneBody.AirState)next;

        // ------------------------------------------------------------------ client → host

        /// <summary>Client: ask the host for this action. Returns the request id, or -1 if it can't be sent.</summary>
        internal int Send(AirAction action, Vector4 values, GameObject attacker)
        {
            if (!IsSpawned || IsServer || attacker == null || !attacker.TryGetComponent(out NetworkObject attackerObject) || !attackerObject.IsSpawned)
                return -1;
            int request = ++nextRequest;
            RequestRpc((byte)action, values, request, new NetworkObjectReference(attackerObject));
            return request;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void RequestRpc(byte action, Vector4 values, int request, NetworkObjectReference attacker, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            var airAction = (AirAction)action;
            bool accepted = Check(airAction, ref values, attacker, sender, out IAirHolder holder)
                            && body.ApplyFromNetwork(airAction, values, holder);
            AnswerRpc(request, accepted, RpcTarget.Single(sender, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void AnswerRpc(int request, bool accepted, RpcParams rpcParams = default) => body.OnHostAnswer(request, accepted);

        /// <summary>
        /// Host: is this request believable? The sender's own character, close enough, in the matching combo step.
        /// The numbers that matter are replaced with the host's own (rise height and time, hang time, slam speed)
        /// or clamped (hold time, knock-away speed, sideways shift).
        /// </summary>
        bool Check(AirAction action, ref Vector4 values, NetworkObjectReference attacker, ulong sender, out IAirHolder holder)
        {
            holder = null;
            if (!attacker.TryGet(out NetworkObject attackerObject) || attackerObject.OwnerClientId != sender)
                return false;
            Vector3 attackerPosition = attackerObject.transform.position;
            float reach = action == AirAction.Pin ? SpikeReach : MaxRequestReach;
            if (Vector2.Distance(attackerPosition, transform.position) > reach)
                return false;
            if (!attackerObject.TryGetComponent(out NetworkPlayer networkPlayer)
                || !attackerObject.TryGetComponent(out PlayerCombat combat)
                || !attackerObject.TryGetComponent(out PlayerController player)
                || combat.Tuning == null)
                return false;

            CombatTuning tuning = combat.Tuning;
            holder = player; // on the host it doesn't control the hold, so the body uses the time in the request
            switch (action)
            {
                case AirAction.Launch:
                    if (!networkPlayer.CurrentStepIs(AttackKind.Launcher))
                        return false;
                    float height = Mathf.Min(tuning.launchHeight, player.Settings != null ? player.Settings.jumpHeight : tuning.launchHeight);
                    float sideX = Mathf.Clamp(values.z, transform.position.x - MaxSideShift, transform.position.x + MaxSideShift);
                    values = new Vector4(height, tuning.launchRiseTime, sideX, tuning.comboResetDelay + tuning.hostHoldExtra);
                    return true;

                case AirAction.Hold:
                    if (!networkPlayer.CurrentStepIs(AttackKind.AirHold))
                        return false;
                    values.x = Mathf.Clamp(values.x, 0f, MaxHoldTime); // the client's window, plus the host's extra
                    return true;

                case AirAction.KnockAway:
                    if (!networkPlayer.CurrentStepIs(AttackKind.AirKnockAway))
                        return false;
                    values.y = Mathf.Clamp(values.y, 0f, MaxKnockSpeed);
                    values.z = Mathf.Clamp(values.z, 0f, MaxKnockUp);
                    return true;

                case AirAction.Slam:
                    if (!networkPlayer.CurrentStepIs(AttackKind.AirSlam))
                        return false;
                    values.x = tuning.airSlamSpeed;
                    return true;

                case AirAction.Pin:
                    // Spark's thrown spike: it flies up to 8 m, so allow the longer reach; the pin lasts at most 1.5 s.
                    if (!attackerObject.TryGetComponent(out Metroidvania.Abilities.SpikeThrowAbility _))
                        return false;
                    holder = null;
                    values.x = Mathf.Clamp(values.x, 0f, MaxPinTime);
                    return true;
            }
            return false;
        }
    }
}
