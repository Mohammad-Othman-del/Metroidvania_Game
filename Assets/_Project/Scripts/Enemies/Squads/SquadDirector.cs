using System.Collections.Generic;
using Metroidvania.Abilities;
using Metroidvania.Combat;
using Metroidvania.Player;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>
    /// Runs the squads: about 8 times a second it looks at every enemy and player, lets <see cref="SquadBrain"/> decide, and hands
    /// each enemy its orders through its <see cref="SquadAgent"/>. Every frame it watches the players the way a person would
    /// (positions and animations only; never button presses) to measure their speed and notice dashes.
    /// Host only online; offline it runs on this machine. Made by the first enemy that appears, so no scene has to contain it.
    /// </summary>
    [DefaultExecutionOrder(-40)] // before the enemies, so a tick's orders are used in the same frame
    public class SquadDirector : MonoBehaviour
    {
        const string TuningPath = "SO_SquadTuning"; // in a Resources folder, made by Tools > Metroidvania > Combat > Set Up Squads
        const int Samples = 32;

        static SquadDirector instance;
        static readonly List<SquadAgent> agents = new();
        static bool teamwork = true;

        SquadTuning tuning;
        SquadBrain brain;
        float nextThink;
        bool thinking; // squads exist, so switching off must clear them

        readonly List<SquadAgent> listed = new();
        readonly List<SquadMemberView> memberViews = new();
        readonly List<SquadPlayerView> playerViews = new();
        readonly Dictionary<int, Health> healthOf = new();
        readonly Dictionary<Health, PlayerTrack> tracks = new();
        readonly List<Health> gone = new();

        /// <summary>One player, watched every frame.</summary>
        sealed class PlayerTrack
        {
            public Health Health;
            public PlayerController Controller;
            public PlayerLife Life;
            public AirDashAbility AirDash; // Spark only
            public Vector2 DashStart;
            public int DashMove, DashDirection;
            public readonly Vector2[] Positions = new Vector2[Samples];
            public readonly float[] Times = new float[Samples];
            public int Head, Count;
            public Vector2 Velocity;
            public float AirTime, HealTime, AttackTime, LastDashEnd = -100f;
            public bool WasDashing;
        }

        public static SquadDirector Instance => instance;
        public static IReadOnlyList<SquadAgent> Agents => agents;

        /// <summary>Teamwork on/off (debug panel). Off: no squads, every enemy fights on its own, as before.</summary>
        public static bool Teamwork
        {
            get => teamwork;
            set
            {
                if (teamwork == value)
                    return;
                teamwork = value;
                if (!value && instance != null)
                    instance.StopAll();
            }
        }

        public SquadBrain Brain => brain;
        public SquadTuning Tuning => tuning;

        /// <summary>The enemies of the last tick, in the order of <see cref="SquadBrain.Orders"/> (debug view).</summary>
        public IReadOnlyList<SquadAgent> Listed => listed;

        /// <summary>Counts the ticks, so the debug view only rebuilds its text when something new was decided.</summary>
        public int Ticks { get; private set; }

        /// <summary>A player's health by id (debug view names).</summary>
        public Health PlayerById(int playerId) => HealthOf(playerId);

        /// <summary>The squads are being run on this machine (host or offline, teamwork on).</summary>
        public bool IsRunning => teamwork && DamageSystem.IsAuthority;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            agents.Clear();
            teamwork = true;
        }

        internal static void Register(SquadAgent agent)
        {
            if (!agents.Contains(agent))
                agents.Add(agent);
            if (instance == null && Application.isPlaying)
            {
                var go = new GameObject("[SquadDirector]");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<SquadDirector>();
            }
        }

        internal static void Unregister(SquadAgent agent)
        {
            agents.Remove(agent);
            if (instance != null && instance.brain != null)
                instance.brain.ReleaseTurn(agent.Id, Time.time); // never keep a removed enemy's turn
        }

        void Awake()
        {
            tuning = Resources.Load<SquadTuning>(TuningPath);
            if (tuning == null)
            {
                Debug.LogWarning("[Squads] No SO_SquadTuning in a Resources folder: using the default numbers. " +
                                 "Run Tools > Metroidvania > Combat > Set Up Squads to make it.");
                tuning = ScriptableObject.CreateInstance<SquadTuning>();
            }
            brain = new SquadBrain(tuning, System.Environment.TickCount) { Probe = new PhysicsProbe() };
        }

        void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        void Update()
        {
            if (!IsRunning)
            {
                if (thinking)
                    StopAll();
                return;
            }
            WatchPlayers();
            if (Time.time < nextThink)
                return;
            nextThink = Time.time + 1f / tuning.thinkRate;
            Think();
        }

        // ------------------------------------------------------------------ deciding

        void Think()
        {
            thinking = true;
            listed.Clear();
            memberViews.Clear();
            foreach (SquadAgent agent in agents)
            {
                if (agent == null || agent.Enemy == null || !agent.isActiveAndEnabled)
                    continue;
                listed.Add(agent);
                memberViews.Add(Look(agent));
            }

            playerViews.Clear();
            healthOf.Clear();
            foreach (PlayerTrack track in tracks.Values)
            {
                playerViews.Add(Look(track));
                healthOf[track.Health.GetInstanceID()] = track.Health;
            }

            brain.Think(Time.time, memberViews, playerViews);

            for (int i = 0; i < listed.Count; i++)
            {
                SquadOrder order = brain.Orders[i];
                listed[i].Apply(order, HealthOf(order.Target), HealthOf(order.AlertTo));
            }

            // Team-move signals: the leader blinks and beeps (online the host sends only that, never the plan).
            IReadOnlyList<int> signals = brain.Moves.Signals;
            for (int s = 0; s < signals.Count; s++)
                for (int i = 0; i < listed.Count; i++)
                    if (listed[i].Id == signals[s])
                        listed[i].Signal();
            Ticks++;
        }

        Health HealthOf(int playerId) => playerId >= 0 && healthOf.TryGetValue(playerId, out Health h) && h != null ? h : null;

        static SquadMemberView Look(SquadAgent agent)
        {
            EnemyBase enemy = agent.Enemy;
            EnemyBase.State state = enemy.CurrentState;
            Health health = agent.Health;
            Vector3 position = enemy.transform.position;
            Health sensed = enemy.SensedPlayer;
            int holding = -1;
            if (enemy.Held != null && enemy.Held.TryGetComponent(out Health held))
                holding = held.GetInstanceID();
            EnemyData data = enemy.Data;
            return new SquadMemberView
            {
                Id = agent.Id,
                Role = agent.Role,
                Position = position,
                Zone = SquadZone.IdAt(position),
                Alive = state != EnemyBase.State.Dead && !health.IsDead,
                Alerted = agent.Alerted,
                Busy = enemy.IsBusy || state is EnemyBase.State.Airborne or EnemyBase.State.Stunned or EnemyBase.State.Dazed or EnemyBase.State.Grab,
                Disabled = enemy.IsBusy || state is EnemyBase.State.Airborne or EnemyBase.State.Stunned or EnemyBase.State.Dazed,
                Warning = state == EnemyBase.State.Telegraph,
                Attacking = state == EnemyBase.State.Attack,
                HealthShare = health.Max > 0 ? (float)health.Current / health.Max : 0f,
                Facing = enemy.Facing,
                Sensed = sensed != null ? sensed.GetInstanceID() : -1,
                WarningTime = data != null ? data.TelegraphTime : 0.5f,
                HurtTime = data != null ? data.SquadHurtTime : -1f,
                Holding = holding,
            };
        }

        SquadPlayerView Look(PlayerTrack track)
        {
            PlayerController player = track.Controller;
            PlayerStateId state = player.ObservedState;
            MovementSettings settings = player.Settings;
            bool down = track.Health.IsDead || (track.Life != null && track.Life.State != LifeState.Alive);
            float dash = settings != null ? settings.dodgeSpeed * settings.dodgeDuration : 3f;
            return new SquadPlayerView
            {
                Id = track.Health.GetInstanceID(),
                Position = player.transform.position,
                Velocity = track.Velocity,
                Facing = player.Facing,
                Grounded = IsGrounded(state),
                Down = down,
                Held = state == PlayerStateId.Grabbed,
                Reviving = !down && IsReviving(track),
                Dashing = IsDashing(state),
                Attacking = state == PlayerStateId.Attack,
                AttackTime = track.AttackTime,
                AirTime = track.AirTime,
                HealTime = track.HealTime,
                SinceDash = Time.time - track.LastDashEnd,
                Gap = settings != null ? AttackTurns.GapFor(settings.dodgeDuration, settings.dodgeCooldown, tuning.gapMargin) : 0.7f,
                DashDistance = dash,
                AirDashDistance = AirDashDistance(track, dash),
                Gravity = settings != null ? settings.Gravity * settings.fallGravityMultiplier : 40f,
            };
        }

        /// <summary>Spark's Air Dash once unlocked; otherwise the air dodge, which is as long as the dodge.</summary>
        static float AirDashDistance(PlayerTrack track, float dodge)
        {
            AirDashAbility airDash = track.AirDash;
            AbilityUnlocks unlocks = AbilityUnlocks.Instance;
            return airDash != null && airDash.Definition != null && unlocks != null && unlocks.IsUnlocked(airDash.Definition) ? airDash.Distance : dodge;
        }

        bool IsReviving(PlayerTrack track)
        {
            float radius = CoopRules.ReviveRadius;
            foreach (PlayerTrack other in tracks.Values)
                if (other != track && other.Life != null && other.Life.State == LifeState.Downed
                    && Vector2.Distance(other.Controller.transform.position, track.Controller.transform.position) <= radius)
                    return true;
            return false;
        }

        static bool IsGrounded(PlayerStateId state) =>
            state is not (PlayerStateId.Jump or PlayerStateId.Fall or PlayerStateId.AirDash or PlayerStateId.WallCling or PlayerStateId.Grabbed);

        static bool IsDashing(PlayerStateId state) => state is PlayerStateId.Dodge or PlayerStateId.AirDash;

        // ------------------------------------------------------------------ turns

        internal bool RequestTurn(SquadAgent agent)
        {
            if (!IsRunning)
                return true;
            bool given = brain.RequestTurn(agent.Id, Time.time, out AttackTurns.Refusal refusal);
            agent.LastRefusal = refusal;
            int i = brain.IndexOfMember(agent.Id);
            if (given && i >= 0)
                agent.RefreshAim(brain.Orders[i]); // a turret's shot is planned now, at the start of its warning
            return given;
        }

        internal void ReleaseTurn(SquadAgent agent) => brain?.ReleaseTurn(agent.Id, Time.time);

        void StopAll()
        {
            thinking = false;
            brain.Clear();
            listed.Clear();
            foreach (SquadAgent agent in agents)
                if (agent != null)
                    agent.ResetOrders();
        }

        // ------------------------------------------------------------------ watching the players (every frame)

        void WatchPlayers()
        {
            float now = Time.time;
            foreach (Health health in Health.Active)
            {
                if (health.Team != Team.Players || tracks.ContainsKey(health) || !health.TryGetComponent(out PlayerController controller))
                    continue;
                tracks[health] = new PlayerTrack
                {
                    Health = health, Controller = controller, Life = health.GetComponent<PlayerLife>(),
                    AirDash = health.GetComponentInChildren<AirDashAbility>(true),
                };
            }

            gone.Clear();
            foreach (PlayerTrack track in tracks.Values)
            {
                if (track.Health == null || track.Controller == null || !track.Health.isActiveAndEnabled)
                {
                    gone.Add(track.Health);
                    continue;
                }
                Watch(track, now);
            }
            foreach (Health health in gone)
                tracks.Remove(health);
        }

        void Watch(PlayerTrack track, float now)
        {
            Vector2 position = track.Controller.transform.position;
            track.Head = (track.Head + 1) % Samples;
            track.Positions[track.Head] = position;
            track.Times[track.Head] = now;
            track.Count = Mathf.Min(track.Count + 1, Samples);

            // Speed over the last moment, from positions: the partner's controller is switched off on the host.
            int oldest = track.Head;
            for (int k = 1; k < track.Count; k++)
            {
                int i = (track.Head - k + Samples) % Samples;
                oldest = i;
                if (now - track.Times[i] >= tuning.velocityWindow)
                    break;
            }
            float dt = now - track.Times[oldest];
            track.Velocity = dt > 0.01f ? (position - track.Positions[oldest]) / dt : Vector2.zero;

            PlayerStateId state = track.Controller.ObservedState;
            track.AirTime = IsGrounded(state) ? 0f : track.AirTime + Time.deltaTime;
            track.HealTime = state == PlayerStateId.Heal ? track.HealTime + Time.deltaTime : 0f;
            track.AttackTime = state == PlayerStateId.Attack ? track.AttackTime + Time.deltaTime : 0f;
            bool dashing = IsDashing(state);
            if (dashing && !track.WasDashing)
            {
                track.DashStart = position;
                track.DashDirection = track.Controller.IsDodgingBack ? -track.Controller.Facing : track.Controller.Facing;
                track.DashMove = Mathf.Abs(track.Velocity.x) > 0.5f ? (track.Velocity.x > 0f ? 1 : -1) : 0; // mostly before the dash
            }
            else if (track.WasDashing && !dashing)
            {
                track.LastDashEnd = now;
                float moved = position.x - track.DashStart.x;
                int direction = Mathf.Abs(moved) > 0.3f ? (moved > 0f ? 1 : -1) : track.DashDirection;
                brain.NoteDash(track.Health.GetInstanceID(), direction, track.DashMove);
            }
            track.WasDashing = dashing;
        }
    }
}
