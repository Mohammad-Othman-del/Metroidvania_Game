using System;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>
    /// An enemy's link to its squad. Every enemy adds one to itself (<see cref="EnemyBase"/>), so no prefab has to list it.
    /// Outside a squad it changes nothing: the enemy fights exactly as before. In a squad it carries the squad's orders (target,
    /// where to stand, where to aim) and asks for an attack turn whenever the enemy is about to start its warning.
    /// Online only the host's copy is used; the others only show the team-move signal.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")] // added by the enemy itself
    public class SquadAgent : MonoBehaviour
    {
        EnemyBase enemy;
        Health health;
        SquadOrder order = SquadOrder.Alone;
        Health target;
        SquadSignal signal;
        bool remoteSquadAim;

        /// <summary>Host: it just gave the team-move signal. NetworkEnemy sends it on to the other players.</summary>
        public event Action Signalled;

        public EnemyBase Enemy => enemy;
        public Health Health => health;
        public int Id { get; private set; }
        public SquadRole Role => enemy != null && enemy.Data != null ? enemy.Data.SquadRole : SquadRole.None;

        /// <summary>The last orders from the squad (<see cref="SquadOrder.Alone"/> outside a squad).</summary>
        public SquadOrder Order => order;

        public bool InSquad => order.Squad > 0;

        /// <summary>The player the squad wants it to fight, or null (its own choice).</summary>
        public Health Target => InSquad ? target : null;

        /// <summary>Has noticed a player and not given up since.</summary>
        public bool Alerted { get; private set; }

        /// <summary>Why its last request for a turn was refused (for the debug view).</summary>
        public AttackTurns.Refusal LastRefusal { get; internal set; }

        public bool HoldsTurn => SquadDirector.Instance != null && SquadDirector.Instance.Brain.Turns.Holds(Id);

        /// <summary>Its squad was just killed down below 3: it stands still and doesn't start attacks for a moment.</summary>
        public bool Hesitating => order.Hesitate;

        /// <summary>In a squad: it should stand near <see cref="GoalX"/> rather than walk at its target (or stand still while hesitating).</summary>
        public bool HasPlace => order.Hesitate || (InSquad && order.HasGoal);

        public float GoalX => order.Hesitate ? transform.position.x : order.GoalX;

        /// <summary>Flyers: the side of the player the squad wants it on (-1 left, 1 right), 0 = its own choice.</summary>
        public int HoverSide => InSquad ? order.HoverSide : 0;

        /// <summary>A turret aiming where its squad tells it to (shows the aim line). On other players' machines the host says so.</summary>
        public bool ShowsSquadAim => (InSquad && order.HasAim) || remoteSquadAim;

        void Awake()
        {
            enemy = GetComponent<EnemyBase>();
            health = GetComponent<Health>();
            Id = gameObject.GetInstanceID();
            signal = gameObject.AddComponent<SquadSignal>();
            if (enemy is TurretBase)
                gameObject.AddComponent<AimLine>();
        }

        void OnEnable()
        {
            if (enemy != null)
                enemy.StateChanged += OnStateChanged;
            SquadDirector.Register(this);
        }

        void OnDisable()
        {
            if (enemy != null)
                enemy.StateChanged -= OnStateChanged;
            SquadDirector.Unregister(this);
            ResetOrders();
            Alerted = false;
        }

        void OnStateChanged(EnemyBase.State previous, EnemyBase.State next)
        {
            if (next is EnemyBase.State.Notice or EnemyBase.State.Chase or EnemyBase.State.Telegraph or EnemyBase.State.Attack)
                Alerted = true;
            else if (next is EnemyBase.State.Patrol or EnemyBase.State.TurnPause or EnemyBase.State.Dead)
                Alerted = false;

            // Recovered, staggered, stunned, dazed, launched or dead: the turn goes back.
            if (next is not (EnemyBase.State.Telegraph or EnemyBase.State.Attack or EnemyBase.State.Recover or EnemyBase.State.Grab))
                SquadDirector.Instance?.ReleaseTurn(this);
        }

        /// <summary>
        /// The enemy is about to start its warning. Outside a squad: always yes. In a squad: only with its role's permission and
        /// a free attack turn (the fairness rules).
        /// </summary>
        public bool AskForTurn()
        {
            if (order.Hesitate)
                return false; // its squad was just killed down: a moment's pause
            if (!InSquad || SquadDirector.Instance == null)
                return true;
            return SquadDirector.Instance.RequestTurn(this);
        }

        /// <summary>Does its squad know where this player is (a friend sees them)? Always false outside a squad.</summary>
        public bool Sees(Health player) =>
            InSquad && player != null && SquadDirector.Instance != null && SquadDirector.Instance.Brain.Knows(order.Squad, player.GetInstanceID());

        internal void Apply(in SquadOrder next, Health chosen, Health alertTo)
        {
            order = next;
            target = chosen;
            if (alertTo != null && enemy != null)
                enemy.Alert(alertTo);
        }

        /// <summary>The squad planned this turret's shot just now (its warning starts this frame, not at the next squad tick).</summary>
        internal void RefreshAim(in SquadOrder fresh)
        {
            order.HasAim = fresh.HasAim;
            order.Aim = fresh.Aim;
            order.AimIsPrediction = fresh.AimIsPrediction;
        }

        /// <summary>Host: the team-move signal (red light blinks twice, one beep), here and on every other player's machine.</summary>
        public void Signal()
        {
            ShowSignal();
            Signalled?.Invoke();
        }

        /// <summary>Shows the signal on this machine only (the host's message arrived).</summary>
        public void ShowSignal()
        {
            if (signal != null)
                signal.Play();
        }

        /// <summary>Other players' machines: whether the host's turret is aiming for its squad.</summary>
        public void ShowRemoteSquadAim(bool on) => remoteSquadAim = on;

        internal void ResetOrders()
        {
            order = SquadOrder.Alone;
            target = null;
        }
    }
}
