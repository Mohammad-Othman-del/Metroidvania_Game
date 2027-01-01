using System.Collections.Generic;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Player
{
    /// <summary>
    /// The downed / revive / respawn rules (GDD section 4, "Downed and respawn"):
    /// - At zero health a player is downed if their partner is still up.
    /// - The partner revives them by standing next to them for about 3 seconds.
    /// - If nobody revives them in about 15 seconds, or both players are down, both respawn.
    /// - Playing solo, a player at zero health simply respawns.
    /// Runs only where game decisions are made: the host online, this machine offline.
    /// </summary>
    public class CoopRules : MonoBehaviour
    {
        [Tooltip("Seconds a partner must stand next to a downed player to revive them.")]
        [SerializeField, Min(0.1f)] float reviveTime = 3f;
        [Tooltip("How close the partner must stand, in metres.")]
        [SerializeField, Min(0.1f)] float reviveRadius = 1.8f;
        [Tooltip("Seconds a player can stay downed before both players respawn.")]
        [SerializeField, Min(1f)] float downedTime = 15f;
        [Tooltip("Share of max health a revived player gets back (rounded up, at least 1).")]
        [SerializeField, Range(0.1f, 1f)] float reviveHealthShare = 0.5f;
        [Tooltip("How fast revive progress drains when the partner steps away, relative to filling.")]
        [SerializeField, Min(0f)] float progressDrain = 0.5f;

        static CoopRules instance;
        readonly List<PlayerLife> players = new();

        /// <summary>How close a partner must stand to revive (enemy squads go easy on a player this close to a downed partner).</summary>
        public static float ReviveRadius => instance != null ? instance.reviveRadius : 1.8f;

        /// <summary>Creates a default CoopRules if the scene doesn't have one (normally placed by the setup tool).</summary>
        public static void EnsureExists()
        {
            if (instance != null)
                return;
            instance = FindFirstObjectByType<CoopRules>();
            if (instance == null)
                instance = new GameObject("CoopRules").AddComponent<CoopRules>();
        }

        void Awake()
        {
            if (instance == null)
                instance = this;
        }

        void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        void Update()
        {
            if (!DamageSystem.IsAuthority)
                return; // online clients only display the host's decisions

            players.Clear();
            players.AddRange(FindObjectsByType<PlayerLife>(FindObjectsSortMode.None));

            double now = DamageSystem.SharedTime;

            foreach (PlayerLife player in players)
                if (player.State == LifeState.Alive && player.Health.IsDead)
                    OnHealthReachedZero(player, now);

            foreach (PlayerLife player in players)
            {
                if (player.State != LifeState.Downed)
                    continue;

                if (now >= player.DownedUntil)
                {
                    RespawnEveryone(); // waited too long: both go back to the respawn point
                    return;
                }

                bool helped = PartnerNear(player);
                float rate = Time.deltaTime / reviveTime;
                float progress = player.ReviveProgress + (helped ? rate : -rate * progressDrain);

                if (progress >= 1f)
                    player.Revive(Mathf.Max(1, Mathf.CeilToInt(player.Health.Max * reviveHealthShare)));
                else
                    player.SetReviveProgress(progress);
            }
        }

        void OnHealthReachedZero(PlayerLife player, double now)
        {
            if (AnyPartnerUp(player))
                player.SetDowned(now + downedTime);
            else
                RespawnEveryone(); // solo, or everyone is down
        }

        void RespawnEveryone()
        {
            foreach (PlayerLife player in players)
                player.BeginRespawn();
        }

        bool AnyPartnerUp(PlayerLife player)
        {
            foreach (PlayerLife other in players)
                if (other != player && IsUp(other))
                    return true;
            return false;
        }

        bool PartnerNear(PlayerLife downed)
        {
            foreach (PlayerLife other in players)
            {
                if (other == downed || !IsUp(other))
                    continue;
                Vector2 offset = other.transform.position - downed.transform.position;
                if (offset.magnitude <= reviveRadius)
                    return true;
            }
            return false;
        }

        static bool IsUp(PlayerLife player) => player.State == LifeState.Alive && !player.Health.IsDead;
    }
}
