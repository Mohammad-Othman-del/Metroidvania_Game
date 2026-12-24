using Metroidvania.Abilities;
using Unity.Netcode;
using UnityEngine;

namespace Metroidvania.Network
{
    /// <summary>
    /// Online, the host owns Spark's thrown spike (GDD: "the host owns the thrown spike, so both players see the same
    /// step"). The thrower's machine throws and recalls at once, as a prediction, and tells the host; the host runs the
    /// real spike and syncs its state (flying from where, stuck where, coming back). Every other machine shows the
    /// host's spike, and the thrower's machine agrees with it once its latest action has had time to reach the host.
    /// </summary>
    [RequireComponent(typeof(SpikeThrowAbility))]
    [DisallowMultipleComponent]
    public class NetworkSpikeThrow : NetworkBehaviour, ISpikeSync
    {
        const float MaxOriginOffset = 3f; // the throw may start at most this far from Spark (host's view, lag)
        const float OwnerGrace = 0.6f;    // the thrower trusts its own prediction this long after acting

        readonly NetworkVariable<byte> state = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<byte> throwCount = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<Vector4> flight = new(Vector4.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<Vector3> stuck = new(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        SpikeThrowAbility ability;
        float graceUntil;
        byte shownThrow;

        void Awake() => ability = GetComponent<SpikeThrowAbility>();

        public override void OnNetworkSpawn()
        {
            if (IsServer && ability.Spike != null)
                ability.Spike.StateChanged += OnServerSpikeChanged;
            shownThrow = throwCount.Value;
        }

        public override void OnNetworkDespawn()
        {
            if (ability.Spike != null)
                ability.Spike.StateChanged -= OnServerSpikeChanged;
        }

        // ------------------------------------------------------------------ the thrower's machine

        public void SendThrow(Vector2 origin, Vector2 direction)
        {
            if (!IsSpawned)
                return;
            graceUntil = Time.time + OwnerGrace;
            if (IsServer)
                ServerThrew(origin, direction); // the host threw its own spike: it already flies here
            else
            {
                shownThrow = (byte)(throwCount.Value + 1); // the host will count this throw next
                ThrowRpc(origin, direction);
            }
        }

        public void SendRecall()
        {
            if (!IsSpawned)
                return;
            graceUntil = Time.time + OwnerGrace;
            if (!IsServer)
                RecallRpc();
        }

        // ------------------------------------------------------------------ host

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ThrowRpc(Vector2 origin, Vector2 direction)
        {
            ThrownSpike spike = ability.Spike;
            if (spike == null || spike.State is ThrownSpike.SpikeState.Flying or ThrownSpike.SpikeState.Stuck)
                return; // it isn't back in his hand yet here: refused (his machine catches up through the synced state)
            if (Vector2.Distance(origin, transform.position) > MaxOriginOffset)
                origin = ability.HandPosition;
            direction = direction.sqrMagnitude > 0f ? direction.normalized : Vector2.right;
            spike.Throw(origin, direction, ability.Speed, ability.Range);
            ServerThrew(origin, direction);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void RecallRpc()
        {
            if (ability.Spike != null)
                ability.Spike.Recall();
        }

        void ServerThrew(Vector2 origin, Vector2 direction)
        {
            throwCount.Value++;
            flight.Value = new Vector4(origin.x, origin.y, direction.x, direction.y);
            state.Value = (byte)ThrownSpike.SpikeState.Flying;
        }

        void OnServerSpikeChanged(ThrownSpike.SpikeState next)
        {
            if (next == ThrownSpike.SpikeState.Stuck)
                stuck.Value = new Vector3(ability.Spike.StuckPoint.x, ability.Spike.StuckPoint.y, ability.Spike.StuckSide);
            state.Value = (byte)next;
        }

        // ------------------------------------------------------------------ everyone else

        void Update()
        {
            if (!IsSpawned || IsServer)
                return;
            if (IsOwner && Time.time < graceUntil)
                return; // the host hasn't answered our latest throw or recall yet
            ability.ApplyHostState((ThrownSpike.SpikeState)state.Value, flight.Value, stuck.Value, throwCount.Value, ref shownThrow);
        }
    }
}
