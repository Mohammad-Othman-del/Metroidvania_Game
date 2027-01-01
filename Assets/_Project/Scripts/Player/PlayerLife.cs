using System;
using Metroidvania.Combat;
using Metroidvania.World;
using UnityEngine;

namespace Metroidvania.Player
{
    public enum LifeState : byte
    {
        Alive,
        Downed,     // at zero health, waiting for the partner to revive
        Respawning, // fading out before reappearing at the respawn point
    }

    /// <summary>
    /// A player's life state: alive, downed (waiting for a revive) or respawning.
    /// <see cref="CoopRules"/> decides when the state changes (the host online). This component
    /// holds the state and makes the character react: getting up when revived, moving to the
    /// respawn point after respawning. Online, other machines mirror the host's state.
    /// </summary>
    [RequireComponent(typeof(PlayerController), typeof(Health))]
    [DisallowMultipleComponent]
    public class PlayerLife : MonoBehaviour
    {
        [Tooltip("Seconds between starting to respawn and reappearing (the screen fades out near the end).")]
        [SerializeField, Min(0f)] float respawnDelay = 1.5f;
        [Tooltip("Seconds of immunity after respawning or being revived.")]
        [SerializeField, Min(0f)] float immunityAfterReturning = 1.5f;
        [Tooltip("Where to respawn. Empty = the last bench, or the scene's 'PlayerSpawn' object in scenes without rooms.")]
        [SerializeField] Transform respawnPoint;

        PlayerController controller;
        Health health;
        double respawnAt = double.PositiveInfinity;

        public LifeState State { get; private set; } = LifeState.Alive;

        /// <summary>0 to 1 while a partner is reviving this player.</summary>
        public float ReviveProgress { get; private set; }

        /// <summary>Shared time (<see cref="DamageSystem.SharedTime"/>) when the downed timer runs out.</summary>
        public double DownedUntil { get; private set; }

        public Health Health => health;
        public PlayerController Controller => controller;
        public float RespawnDelay => respawnDelay;

        /// <summary>True on machines that only display another machine's decisions.</summary>
        public bool IsMirror { get; set; }

        /// <summary>(previous, next) whenever the life state changes.</summary>
        public event Action<LifeState, LifeState> StateChanged;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            health = GetComponent<Health>();
            CoopRules.EnsureExists();
        }

        void Update()
        {
            if (!IsMirror && State == LifeState.Respawning && DamageSystem.SharedTime >= respawnAt
                && (RoomManager.Instance == null || RoomManager.Instance.CanRespawn)) // the bench may be in another room
                FinishRespawn();
        }

        // ------------------------------------------------------------------ decisions (CoopRules)

        public void SetDowned(double until)
        {
            DownedUntil = until;
            ReviveProgress = 0f;
            SetState(LifeState.Downed);
        }

        public void SetReviveProgress(float progress) => ReviveProgress = Mathf.Clamp01(progress);

        public void Revive(int healthAmount)
        {
            ReviveProgress = 0f;
            health.Revive(healthAmount);
            health.GrantInvulnerability(immunityAfterReturning);
            SetState(LifeState.Alive);
        }

        public void BeginRespawn()
        {
            if (State == LifeState.Respawning)
                return;
            respawnAt = DamageSystem.SharedTime + respawnDelay;
            ReviveProgress = 0f;
            SetState(LifeState.Respawning);
        }

        void FinishRespawn()
        {
            respawnAt = double.PositiveInfinity;
            health.RestoreFull();
            health.GrantInvulnerability(immunityAfterReturning);
            SetState(LifeState.Alive);
        }

        // ------------------------------------------------------------------ mirror (network)

        /// <summary>Shows the host's decisions on this machine.</summary>
        public void ApplyFromNetwork(LifeState state, float progress, double downedUntil)
        {
            ReviveProgress = Mathf.Clamp01(progress);
            DownedUntil = downedUntil;
            SetState(state);
        }

        // ------------------------------------------------------------------ reactions

        void SetState(LifeState next)
        {
            LifeState previous = State;
            if (previous == next)
                return;
            State = next;

            // Only the machine that controls this character moves it.
            if (controller.isActiveAndEnabled && next == LifeState.Alive)
            {
                if (previous == LifeState.Respawning)
                {
                    controller.Teleport(RespawnPosition() + Vector3.up * 0.05f);
                    health.GrantInvulnerability(immunityAfterReturning); // keeps the blink visible here
                }
                else if (previous == LifeState.Downed)
                {
                    controller.StandUp();
                }
            }

            StateChanged?.Invoke(previous, next);
        }

        Vector3 RespawnPosition()
        {
            if (respawnPoint != null)
                return respawnPoint.position;
            if (RoomManager.Instance != null && RoomManager.Instance.Playing)
                return RoomManager.Instance.RespawnPosition;
            GameObject spawn = GameObject.Find("PlayerSpawn");
            return spawn != null ? spawn.transform.position : transform.position;
        }
    }
}
