using System;
using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.Enemies;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A room that locks its doors and sends waves of enemies (GDD Phase 5). It starts once every standing player is inside,
    /// sends the next wave when the last one is beaten, and opens the exit after the final wave. If nobody inside is left
    /// standing it resets: the enemies go, the entrance opens, and the players can try again.
    /// Once won it stays won: the save file remembers it. Online the host runs it; doors and banner follow the state
    /// NetworkGate sends (<see cref="INetworkedGate"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public class CombatArena : MonoBehaviour, ISaveable
    {
        public enum Phase { Waiting, Countdown, Fighting, Cleared }

        [Serializable]
        public struct Entry
        {
            [Tooltip("The enemy's prefab.")]
            public GameObject enemy;
            [Tooltip("Where it appears.")]
            public Transform point;
        }

        [Serializable]
        public class Wave
        {
            public Entry[] enemies;
        }

        const float RemoveDeadAfter = 1f;   // seconds, so clients see the end of it
        const float EmptyBeforeReset = 0.5f;
        const float OutsideBeforeReturn = 1f;
        const float ClearedBannerTime = 5f;
        static readonly Color ArrivalColor = new(0.75f, 0.85f, 1f);

        [SerializeField] Wave[] waves;
        [Tooltip("The fight starts when every standing player is in here. Keep it clear of the doors.")]
        [SerializeField] Bounds startArea = new(Vector3.zero, new Vector3(20f, 10f, 4f));
        [Tooltip("Everything between the doors. The arena resets when no standing player is left in here.")]
        [SerializeField] Bounds room = new(Vector3.zero, new Vector3(26f, 12f, 4f));
        [Tooltip("Open until the fight starts, and again when it is won or lost.")]
        [SerializeField] SlidingDoor entrance;
        [Tooltip("Opens when the last wave is beaten.")]
        [SerializeField] SlidingDoor exit;
        [Tooltip("Seconds between the banner and the enemies.")]
        [SerializeField, Min(0.5f)] float countdown = 2f;

        readonly List<EnemyBase> alive = new();
        readonly List<(GameObject enemy, float at)> dead = new();
        readonly Dictionary<PlayerController, float> outsideSince = new();
        Phase phase;
        int wave;
        float phaseTime;
        float emptyTime;
        float nextSparks;

        /// <summary>The arena in this scene, for the HUD. Null if there is none.</summary>
        public static CombatArena Current { get; private set; }

        public Phase CurrentPhase => phase;

        /// <summary>The wave being announced or fought, starting at 1.</summary>
        public int WaveNumber => wave + 1;
        public int WaveCount => waves != null ? waves.Length : 0;

        /// <summary>Host: enemies of this wave still standing.</summary>
        public int EnemiesLeft => alive.Count;

        /// <summary>What the HUD shows at the top of the screen. Empty = nothing.</summary>
        public string Banner => phase switch
        {
            Phase.Countdown => $"GET READY: WAVE {WaveNumber} / {WaveCount}",
            Phase.Fighting => $"WAVE {WaveNumber} / {WaveCount}",
            Phase.Cleared when phaseTime < ClearedBannerTime => "ARENA CLEARED",
            _ => "",
        };

        void Awake()
        {
            Current = this;
            ShowDoors();
        }

        void OnDestroy()
        {
            if (Current == this)
                Current = null;
            if (DamageSystem.IsAuthority) // its room is unloaded: the enemies it made go with it
                RemoveEnemies();
        }

        void Update()
        {
            phaseTime += Time.deltaTime;
            if (phase == Phase.Countdown)
                ShowArrivals();
            if (!DamageSystem.IsAuthority || WaveCount == 0)
                return; // online the host runs the fight

            CountPlayers(out int standing, out int ready, out int inside);
            RemoveDead();
            switch (phase)
            {
                case Phase.Waiting:
                    if (standing > 0 && ready == standing)
                        Go(Phase.Countdown, 0);
                    break;

                case Phase.Countdown:
                    if (!ResetIfEmpty(inside) && phaseTime >= countdown)
                    {
                        SpawnWave();
                        Go(Phase.Fighting, wave);
                    }
                    break;

                case Phase.Fighting:
                    if (ResetIfEmpty(inside) || alive.Count > 0)
                        break;
                    if (wave + 1 < WaveCount)
                        Go(Phase.Countdown, wave + 1);
                    else
                        Go(Phase.Cleared, wave);
                    break;
            }
        }

        // ------------------------------------------------------------------ players (host)

        void CountPlayers(out int standing, out int ready, out int inside)
        {
            standing = ready = inside = 0;
            foreach (Health health in Health.Active)
            {
                if (health.Team != Team.Players || health.IsDead || !health.TryGetComponent(out PlayerController player))
                    continue;
                standing++;
                Vector3 middle = player.transform.position + Vector3.up;
                if (startArea.Contains(middle))
                    ready++;
                bool isInside = room.Contains(middle);
                if (isInside)
                    inside++;
                BringBack(player, isInside);
            }
        }

        /// <summary>Someone who joined during the fight, or got out, would be locked out: they are put inside.</summary>
        void BringBack(PlayerController player, bool isInside)
        {
            if (isInside || phase is Phase.Waiting or Phase.Cleared)
                outsideSince.Remove(player);
            else if (!outsideSince.TryGetValue(player, out float since))
                outsideSince[player] = Time.time;
            else if (Time.time - since >= OutsideBeforeReturn)
            {
                outsideSince.Remove(player);
                player.RequestReturnTo(new Vector3(startArea.center.x, room.min.y + 0.05f, 0f));
            }
        }

        bool ResetIfEmpty(int inside)
        {
            emptyTime = inside > 0 ? 0f : emptyTime + Time.deltaTime;
            if (emptyTime < EmptyBeforeReset)
                return false;
            RemoveEnemies();
            Go(Phase.Waiting, 0);
            return true;
        }

        void RemoveEnemies()
        {
            foreach (EnemyBase enemy in alive)
                if (enemy != null)
                    EnemySpawner.Despawn(enemy.gameObject);
            foreach ((GameObject enemy, _) in dead)
                EnemySpawner.Despawn(enemy);
            alive.Clear();
            dead.Clear();
        }

        // ------------------------------------------------------------------ enemies (host)

        void SpawnWave()
        {
            foreach (Entry entry in waves[wave].enemies)
            {
                if (entry.enemy == null || entry.point == null)
                {
                    Debug.LogWarning($"[CombatArena] Wave {WaveNumber} has an empty entry; skipped.", this);
                    continue;
                }
                var enemy = EnemySpawner.Spawn(entry.enemy, entry.point.position).GetComponent<EnemyBase>();
                enemy.JoinWave();
                alive.Add(enemy);
            }
        }

        void RemoveDead()
        {
            for (int i = alive.Count - 1; i >= 0; i--)
            {
                if (alive[i] != null && alive[i].CurrentState != EnemyBase.State.Dead)
                    continue;
                if (alive[i] != null)
                    dead.Add((alive[i].gameObject, Time.time + RemoveDeadAfter));
                alive.RemoveAt(i);
            }
            for (int i = dead.Count - 1; i >= 0; i--)
            {
                if (Time.time < dead[i].at)
                    continue;
                EnemySpawner.Despawn(dead[i].enemy);
                dead.RemoveAt(i);
            }
        }

        // ------------------------------------------------------------------ state, doors, sparks

        void Go(Phase next, int nextWave)
        {
            Show(next, nextWave);
            NetworkStateChanged?.Invoke();
        }

        void Show(Phase next, int nextWave)
        {
            if (next != phase)
                phaseTime = phase == Phase.Waiting && next == Phase.Cleared ? ClearedBannerTime : 0f; // won on an earlier visit: no banner
            emptyTime = 0f;
            phase = next;
            wave = nextWave;
            ShowDoors();
        }

        void ShowDoors()
        {
            if (entrance != null)
                entrance.SetOpen(phase is Phase.Waiting or Phase.Cleared);
            if (exit != null)
                exit.SetOpen(phase == Phase.Cleared);
        }

        /// <summary>Pale sparks where the next enemies will appear, so nobody stands there. Every machine shows them.</summary>
        void ShowArrivals()
        {
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback == null || Time.time < nextSparks || wave >= WaveCount)
                return;
            nextSparks = Time.time + 0.15f;
            foreach (Entry entry in waves[wave].enemies)
                if (entry.point != null)
                    feedback.PlayImpact(entry.point.position + Vector3.up * 0.4f, Vector2.up, ArrivalColor, 3);
        }

        // ------------------------------------------------------------------ online

        public int NetworkState => (int)phase | (wave << 4);
        public double NetworkTime => 0d;
        public event Action NetworkStateChanged;

        public void ApplyNetworkState(int state, double time) => Show((Phase)(state & 15), state >> 4);

        public void PerformNetworkAction(int action) { } // clients don't act on the arena

        public bool IsDone => phase == Phase.Cleared;
        public void RestoreDone() => Show(Phase.Cleared, WaveCount - 1);

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(startArea.center, startArea.size);
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(room.center, room.size);
        }
    }
}
