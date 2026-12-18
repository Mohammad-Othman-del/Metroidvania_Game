using System.Collections.Generic;
using Metroidvania.Combat;
using Unity.Netcode;
using UnityEngine;

namespace Metroidvania.Network
{
    /// <summary>
    /// Makes a <see cref="Health"/> host-authoritative (GDD: the host validates all damage).
    /// The host owns the value and syncs it to everyone. Clients turn their hits into requests that
    /// the host checks (right attacker, in reach, not impossibly fast) before applying them, then the
    /// host tells every machine about the hit so flash and knockback play everywhere.
    /// Clients' own requests (heal, respawn refill, immunity) go to the host the same way.
    /// </summary>
    [RequireComponent(typeof(Health))]
    [DisallowMultipleComponent]
    public class NetworkHealth : NetworkBehaviour, IHealthAuthority
    {
        // Validation limits for client hit requests. Generous on purpose: positions lag a little online.
        const float MaxHitReach = 4f;       // metres between attacker and target
        const float MinHitInterval = 0.05f; // seconds between hits from one player on one target
        const int MaxDamagePerHit = 5;
        const float MaxKnockback = 20f;

        readonly NetworkVariable<int> current = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<int> max = new(1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        readonly Dictionary<ulong, float> lastHitFromClient = new();
        Health health;
        Hurtbox hurtbox;

        void Awake()
        {
            health = GetComponent<Health>();
            hurtbox = GetComponentInChildren<Hurtbox>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                current.Value = health.Current;
                max.Value = health.Max;
                health.Changed += OnServerHealthChanged;
            }
            else
            {
                health.SetAuthority(this);
                health.SetFromNetwork(current.Value, max.Value);
                current.OnValueChanged += OnNetworkValueChanged;
                max.OnValueChanged += OnNetworkValueChanged;
            }
        }

        public override void OnNetworkDespawn()
        {
            health.Changed -= OnServerHealthChanged;
            current.OnValueChanged -= OnNetworkValueChanged;
            max.OnValueChanged -= OnNetworkValueChanged;
            health.SetAuthority(null);
        }

        void OnServerHealthChanged(int value, int maxValue)
        {
            current.Value = value;
            max.Value = maxValue;
        }

        void OnNetworkValueChanged(int previous, int next) => health.SetFromNetwork(current.Value, max.Value);

        // ------------------------------------------------------------------ hits

        /// <summary>Called by the combat bridge for a hit detected on this machine.</summary>
        internal void SubmitHit(in DamageInfo info)
        {
            NetworkObjectReference attacker = AttackerReference(info.Source);
            if (IsServer)
                ServerApply(info, attacker, raiseFeedbackHere: false); // DamageSystem already raised it
            else
                RequestHitRpc(info.Amount, info.Direction, info.Knockback, info.SourceTeam, attacker);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void RequestHitRpc(int amount, Vector2 direction, float knockback, Team team, NetworkObjectReference attacker,
            RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;

            // A client may only hit with its own character...
            if (!attacker.TryGet(out NetworkObject attackerObject) || attackerObject.OwnerClientId != sender)
                return;
            // ...that is close enough to have reached...
            if (Vector2.Distance(attackerObject.transform.position, transform.position) > MaxHitReach)
                return;
            // ...and not faster than any real attack could.
            if (lastHitFromClient.TryGetValue(sender, out float last) && Time.time - last < MinHitInterval)
                return;
            lastHitFromClient[sender] = Time.time;

            var info = new DamageInfo(
                Mathf.Clamp(amount, 1, MaxDamagePerHit),
                direction.sqrMagnitude > 0f ? direction.normalized : Vector2.zero,
                Mathf.Clamp(knockback, 0f, MaxKnockback),
                team,
                attackerObject.gameObject);
            ServerApply(info, attacker, raiseFeedbackHere: true);
        }

        void ServerApply(DamageInfo info, NetworkObjectReference attacker, bool raiseFeedbackHere)
        {
            if (!health.CanBeDamaged)
                return; // e.g. the target dodged on its owner's machine
            if (info.SourceTeam != Team.Neutral && info.SourceTeam == health.Team)
                return; // no friendly fire

            if (health.WouldBlock(info))
            {
                health.NotifyBlocked(info);
                ShowBlockRpc(info.Amount, info.Direction, info.Knockback, info.SourceTeam, attacker);
                if (raiseFeedbackHere && hurtbox != null)
                    DamageSystem.RaiseBlocked(hurtbox, info);
                return;
            }

            health.TakeDamage(info); // the new value reaches clients through the network variable
            ShowHitRpc(info.Amount, info.Direction, info.Knockback, info.SourceTeam, attacker);

            if (raiseFeedbackHere && hurtbox != null)
                DamageSystem.RaiseApplied(hurtbox, info); // a client's hit: the host didn't predict it
        }

        [Rpc(SendTo.NotServer)]
        void ShowHitRpc(int amount, Vector2 direction, float knockback, Team team, NetworkObjectReference attacker)
        {
            attacker.TryGet(out NetworkObject attackerObject);
            var info = new DamageInfo(amount, direction, knockback, team, attackerObject != null ? attackerObject.gameObject : null);

            health.ShowDamageFromNetwork(info); // flash here, and knockback if this is our own character

            // The attacker's machine already played sparks, sound and hit-stop when it detected the hit.
            bool predictedHere = attackerObject != null && attackerObject.IsOwner;
            if (!predictedHere && hurtbox != null)
                DamageSystem.RaiseApplied(hurtbox, info);
        }

        [Rpc(SendTo.NotServer)]
        void ShowBlockRpc(int amount, Vector2 direction, float knockback, Team team, NetworkObjectReference attacker)
        {
            attacker.TryGet(out NetworkObject attackerObject);
            var info = new DamageInfo(amount, direction, knockback, team, attackerObject != null ? attackerObject.gameObject : null);
            health.NotifyBlocked(info); // the blocker slides back on its owner's machine
            bool predictedHere = attackerObject != null && attackerObject.IsOwner;
            if (!predictedHere && hurtbox != null)
                DamageSystem.RaiseBlocked(hurtbox, info);
        }

        static NetworkObjectReference AttackerReference(GameObject source) =>
            source != null && source.TryGetComponent(out NetworkObject no) && no.IsSpawned
                ? new NetworkObjectReference(no)
                : default;

        // ------------------------------------------------------------------ requests from a mirror

        void IHealthAuthority.RequestHeal(int amount) => HealRpc(amount);
        void IHealthAuthority.RequestRestoreFull() => RestoreFullRpc();
        void IHealthAuthority.RequestKill() => KillRpc();
        void IHealthAuthority.RequestInvulnerability(float seconds) => InvulnerabilityRpc(seconds);

        // Only the owner (the player whose character this is) may ask for these.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void HealRpc(int amount) => health.Heal(Mathf.Clamp(amount, 0, health.Max));

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void RestoreFullRpc() => health.RestoreFull();

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void KillRpc() => health.Kill();

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void InvulnerabilityRpc(float seconds) => health.GrantInvulnerability(Mathf.Clamp(seconds, 0f, 5f));
    }
}
