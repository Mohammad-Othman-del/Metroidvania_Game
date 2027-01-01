using System;
using Metroidvania.Combat;
using Metroidvania.Enemies.Squads;
using Metroidvania.Player;
using Metroidvania.World;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// What every enemy shares (GDD section 5, "Enemy state machine"): idle or patrol, notice, telegraph, attack,
    /// recover; being hit, dying and coming back; choosing the nearest player; and waiting while a combo has it.
    /// An enemy type overrides <see cref="Think"/> for how it patrols and approaches, and <see cref="Act"/> for
    /// how it moves. Its numbers come from its <see cref="EnemyData"/>.
    /// Online, only the host runs this AI; other machines turn it off and show the host's state
    /// through <see cref="ShowRemote"/>.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public abstract class EnemyBase : MonoBehaviour
    {
        // Keep new states at the end: the number is what gets sent over the network.
        public enum State : byte { Patrol, TurnPause, Notice, Chase, Telegraph, Attack, Recover, Stagger, Dead, Airborne, Stunned, Dazed, Grab }

        const float MaxStep = 1f / 30f;
        const float TargetSearchInterval = 0.25f;

        [Tooltip("Health, speeds, wind-up, damage and launch rules for this enemy type.")]
        [SerializeField] protected EnemyData data;

        [Header("Senses")]
        [Tooltip("Horizontal distance at which it notices a player.")]
        [SerializeField, Min(0f)] float detectRange = 7f;
        [Tooltip("Players further above or below than this are ignored.")]
        [SerializeField, Min(0f)] protected float verticalRange = 2.5f;
        [Tooltip("Gives up the chase beyond this distance.")]
        [SerializeField, Min(0f)] protected float loseRange = 10f;
        [Tooltip("Delay between noticing a player and reacting (GDD: short reaction delay).")]
        [SerializeField, Min(0f)] float reactionTime = 0.3f;

        [Header("Attack")]
        [SerializeField, Min(0.01f)] float attackActiveTime = 0.15f;

        [Header("Getting hit")]
        [SerializeField, Min(0f)] float staggerTime = 0.25f;
        [SerializeField, Min(0f)] float hitPopUp = 3f;
        [Tooltip("Seconds after dying before respawning where it started. 0 = stays dead.")]
        [SerializeField, Min(0f)] float respawnDelay = 3f;

        [Header("Parts")]
        [Tooltip("Mirrored to face left/right. The hitbox lives under it.")]
        [SerializeField] Transform visual;
        [Tooltip("Squashed during the wind-up so the telegraph reads as a pose, not just a colour.")]
        [SerializeField] Transform body;
        [SerializeField] Hitbox hitbox;
        [Tooltip("Shown only during the wind-up.")]
        [SerializeField] GameObject telegraphGlow;

        protected Health health;
        protected Vector2 velocity;
        protected int facing = 1;
        protected State state;
        protected float stateTime;
        protected Health target;

        AirborneBody airborne;
        SquadAgent squad;
        Health sensed; // the nearest player, found by its own senses; in a squad, target may be someone else
        float stunnedUntil;
        float stunAllowedAt;
        bool shownStunned; // clients: what the host says
        float dazedUntil;
        bool shownDazed; // clients: what the host says
        bool inWave;
        float nextTargetSearch;
        Vector3 spawnPosition;
        Vector3 bodyRestScale = Vector3.one;

        public State CurrentState => state;
        public int Facing => facing;
        public EnemyData Data => data;

        /// <summary>Its link to a squad (it adds one itself). Outside a squad it changes nothing.</summary>
        public SquadAgent Squad => squad;

        /// <summary>The player it has noticed with its own senses and not lost, or null. Squads only share what their members see.</summary>
        public Health SensedPlayer =>
            sensed != null && state is not (State.Patrol or State.TurnPause or State.Dead) && !LostBySenses(sensed) ? sensed : null;

        /// <summary>A combo has it, or it is shocked or dazed: squads plan around it.</summary>
        public bool IsBusy => (airborne != null && airborne.IsBusy) || IsStunned || IsDazed;

        /// <summary>
        /// Shocked by Spark: frozen, and it can't attack. Also true while a combo has it in the air. The host decides;
        /// clients show the host's answer.
        /// </summary>
        public bool IsStunned => shownStunned || (state != State.Dead && Time.time < stunnedUntil);

        /// <summary>
        /// Knocked silly by its own mistake or a broken guard (the Hauler hit a wall, the Enforcer's shield was slammed):
        /// it can't act for a while. Not the same as <see cref="IsStunned"/>, which is Spark's Shock.
        /// </summary>
        public bool IsDazed => shownDazed || (state != State.Dead && Time.time < dazedUntil);

        /// <summary>An attack is coming: glow orange and sound the warning (see <see cref="AttackWarning"/>).</summary>
        public virtual bool IsWarning => state == State.Telegraph;

        /// <summary>The player it is holding right now (Cargo Claw), or null. Synced online.</summary>
        public virtual PlayerController Held => null;

        /// <summary>Clients only: shows the player the host's enemy is holding (null = nobody).</summary>
        public virtual void ShowHeld(PlayerController player) { }

        /// <summary>Where its beam or barrel points, in degrees (0 = right, 90 = up). Synced online; enemies that don't aim leave it at 0.</summary>
        public float AimAngle { get; protected set; }

        /// <summary>(from, angle) whenever it fires a projectile. Used to show the shot on the partner's screen.</summary>
        public event Action<Vector2, float> ShotFired;

        /// <summary>(previous, next) whenever the state changes. Used to sync it online.</summary>
        public event Action<State, State> StateChanged;

        protected virtual void Awake()
        {
            health = GetComponent<Health>();
            airborne = GetComponent<AirborneBody>();
            spawnPosition = transform.position;
            ApplyData();
            if (body != null)
                bodyRestScale = body.localScale;
            if (!TryGetComponent(out StunSparks _))
                gameObject.AddComponent<StunSparks>(); // every enemy can be shocked, so no prefab has to list it
            if (!TryGetComponent(out squad))
                squad = gameObject.AddComponent<SquadAgent>(); // every enemy can join a squad, so no prefab has to list it
            Enter(State.Patrol);
        }

        void ApplyData()
        {
            if (data == null)
            {
                Debug.LogWarning($"[Enemy] {name} has no EnemyData assigned; using the defaults.", this);
                data = ScriptableObject.CreateInstance<EnemyData>();
            }
            health.SetMax(data.MaxHealth, refill: true); // on clients the host's value arrives instead
            if (airborne != null)
                airborne.SetLaunchRules(data.CanBeLaunched, data.Flying);
        }

        void OnEnable()
        {
            health.Damaged += OnDamaged;
            health.Died += OnDied;
        }

        void OnDisable()
        {
            health.Damaged -= OnDamaged;
            health.Died -= OnDied;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, MaxStep);
            if (dt <= 0f || state == State.Dead || HitStop.IsPaused(gameObject)) // hit-stop: it waits with its attacker
                return;

            // A combo has it (launched, held, slammed, getting up): its body moves it, its attack is cancelled.
            if (airborne != null && airborne.IsBusy)
            {
                if (state != State.Airborne)
                    Enter(State.Airborne);
                velocity = Vector2.zero;
                return;
            }
            if (state == State.Airborne)
                Enter(IsStunned ? State.Stunned : IsDazed ? State.Dazed : AlertOrCalm()); // back on its feet

            stateTime += dt;
            if (Time.time >= nextTargetSearch)
            {
                nextTargetSearch = Time.time + TargetSearchInterval;
                sensed = FindNearestPlayer();
            }
            Health chosen = squad != null ? squad.Target : null; // in a squad, the squad decides whom it fights
            target = chosen != null ? chosen : sensed;

            Think();
            Act(dt);
            ApplyFacing();
        }

        // ------------------------------------------------------------------ what each enemy type adds

        /// <summary>
        /// Picks the next state. This handles the steps every enemy shares; an enemy type overrides it for
        /// Patrol and Chase (and any step it does differently) and calls this for the rest.
        /// </summary>
        protected virtual void Think()
        {
            switch (state)
            {
                case State.Notice:
                    FaceTarget();
                    if (stateTime >= reactionTime)
                        Enter(State.Chase);
                    break;

                case State.Telegraph:
                    if (stateTime >= data.TelegraphTime)
                        Enter(State.Attack);
                    break;

                case State.Attack:
                    if (stateTime >= attackActiveTime)
                        Enter(State.Recover);
                    break;

                case State.Recover:
                    if (stateTime >= data.RecoverTime)
                        Enter(AlertOrCalm());
                    break;

                case State.Stagger:
                    if (stateTime >= staggerTime)
                        Enter(AlertOrCalm());
                    break;

                case State.Stunned:
                    if (!IsStunned)
                        Enter(IsDazed ? State.Dazed : AlertOrCalm()); // never straight into an attack: it has to warn again first
                    break;

                case State.Dazed:
                    if (!IsDazed)
                        Enter(AlertOrCalm());
                    break;
            }
        }

        /// <summary>Moves it for this frame. Enemies fixed in place leave it empty. While Stunned it must stand still and not aim.</summary>
        protected virtual void Act(float dt) { }

        /// <summary>A hit just landed on it (host only), before it is pushed, flinches or is shocked.</summary>
        protected virtual void OnHitTaken(in DamageInfo info) { }

        /// <summary>Does it spin round to whoever hits it? Off for enemies you are meant to get behind.</summary>
        protected virtual bool TurnsWhenHit => true;

        /// <summary>In an arena wave, does it go after the players wherever they are? Off for enemies fixed in place.</summary>
        protected virtual bool HuntsInWave => true;

        /// <summary>Extra looks for a state (e.g. beam off while diving). Runs on every machine.</summary>
        protected virtual void ShowState(State s) { }

        /// <summary>Turns its beam or barrel to this angle. Runs on every machine: clients get the host's angle.</summary>
        public virtual void ShowAim(float angle) { }

        /// <summary>Clients only: shows a shot the host's enemy fired. The copy must never deal damage.</summary>
        public virtual void ShowShot(Vector2 from, float angle) { }

        protected void RaiseShotFired(Vector2 from, float angle) => ShotFired?.Invoke(from, angle);

        // ------------------------------------------------------------------ states and looks

        protected void Enter(State next)
        {
            // In a squad it needs an attack turn before it warns (the squad's fairness rules). Alone the answer is always yes.
            if (next == State.Telegraph && state != State.Telegraph && squad != null && !squad.AskForTurn())
                return;

            State previous = state;
            state = next;
            stateTime = 0f;

            if (previous == State.Attack && hitbox != null)
                hitbox.Deactivate();

            ApplyVisuals(next);

            if (next == State.Attack && hitbox != null)
                hitbox.Activate(attackActiveTime, data.AttackDamage, data.AttackKnockback);

            if (previous != next)
                StateChanged?.Invoke(previous, next);
        }

        /// <summary>
        /// Clients only (AI turned off): shows the host's state and facing. When the host's enemy has
        /// just started attacking, the slash plays here too (this machine's hitbox never deals damage).
        /// </summary>
        public void ShowRemote(State remoteState, int remoteFacing, bool justEntered)
        {
            facing = remoteFacing >= 0 ? 1 : -1;
            ApplyFacing();
            if (justEntered && state == State.Attack && hitbox != null)
                hitbox.Deactivate();
            state = remoteState;
            ApplyVisuals(remoteState);
            if (justEntered && remoteState == State.Attack && hitbox != null)
                hitbox.Activate(attackActiveTime, data.AttackDamage, data.AttackKnockback);
        }

        /// <summary>Clients only: whether the host's enemy is shocked right now.</summary>
        public void ShowStunned(bool on) => shownStunned = on;

        /// <summary>Clients only: whether the host's enemy is dazed right now.</summary>
        public void ShowDazed(bool on) => shownDazed = on;

        /// <summary>Knocks it silly for a while: whatever it was doing ends, and hits don't wake it early.</summary>
        protected void Daze(float seconds)
        {
            dazedUntil = Mathf.Max(dazedUntil, Time.time + seconds);
            velocity = Vector2.zero;
            if (!IsStunned && (airborne == null || !airborne.IsBusy)) // otherwise it starts when that is over
                Enter(State.Dazed);
        }

        /// <summary>It was spawned for an arena wave: it knows where the players are, and stays dead.</summary>
        public void JoinWave()
        {
            inWave = true;
            StayDead();
        }

        /// <summary>Doesn't come back by itself. In a room, enemies come back when the players do.</summary>
        public void StayDead() => respawnDelay = 0f;

        void ApplyFacing()
        {
            if (visual == null)
                return;
            Vector3 scale = visual.localScale;
            scale.x = Mathf.Abs(scale.x) * facing;
            visual.localScale = scale;
        }

        /// <summary>The look of each state: wind-up pose and glow, hidden while dead.</summary>
        void ApplyVisuals(State s)
        {
            bool winding = s == State.Telegraph;
            if (telegraphGlow != null)
                telegraphGlow.SetActive(winding);
            if (body != null)
            {
                body.localScale = winding ? Vector3.Scale(bodyRestScale, new Vector3(1.12f, 0.88f, 1.12f)) : bodyRestScale;
                body.localRotation = Quaternion.Euler(0f, 0f, s == State.Dazed ? -14f : 0f); // slumps forward
            }
            if (visual != null)
                visual.gameObject.SetActive(s != State.Dead);
            ShowState(s);
        }

        // ------------------------------------------------------------------ getting hit

        void OnDamaged(DamageInfo info)
        {
            if (state == State.Dead)
                return;
            OnHitTaken(info);
            bool justStunned = info.Stuns && TryStun();
            if (airborne != null && airborne.IsBusy)
                return; // in the air or getting up: the combo moves it, not knockback
            if (justStunned)
            {
                velocity = Vector2.zero;
                Enter(State.Stunned); // cancels a warning or an attack already under way
                return;
            }

            float side = Mathf.Abs(info.Direction.x) > 0.01f ? Mathf.Sign(info.Direction.x) : -facing;
            velocity = new Vector2(side * info.Knockback, info.Knockback > 0f ? hitPopUp : 0f) * data.KnockbackTaken;
            if (state is State.Stunned or State.Dazed)
                return; // still pushed, but frozen: it doesn't turn or wake up early
            if (TurnsWhenHit)
                facing = (int)-side; // turn towards whoever hit it

            // Hits push it back but don't cancel a wind-up or an attack already under way:
            // the telegraph is a promise, so the player still has to respect it.
            if (data.Flinches && state != State.Telegraph && state != State.Attack && !health.IsDead)
                Enter(State.Stagger);
        }

        /// <summary>Starts the stun, unless it is stunned already or still immune from the last one.</summary>
        bool TryStun()
        {
            if (health.IsDead || data.StunTime <= 0f || Time.time < stunAllowedAt)
                return false;
            stunnedUntil = Time.time + data.StunTime;
            stunAllowedAt = stunnedUntil + data.StunImmunity;
            return true;
        }

        void OnDied(DamageInfo info)
        {
            Enter(State.Dead); // hides the visual
            velocity = Vector2.zero;
            ScrapField.Drop(Middle(), data.Scrap, data.ScrapPrefab);
            if (respawnDelay > 0f)
                Invoke(nameof(Respawn), respawnDelay);
        }

        /// <summary>The middle of its body. Not a fixed height above its origin: a turret hangs below its ceiling.</summary>
        Vector3 Middle()
        {
            Hurtbox hurtbox = GetComponentInChildren<Hurtbox>();
            return hurtbox != null && hurtbox.TryGetComponent(out Collider area) ? area.bounds.center : transform.position + Vector3.up * 0.8f;
        }

        void Respawn()
        {
            transform.position = spawnPosition;
            velocity = Vector2.zero;
            stunnedUntil = stunAllowedAt = dazedUntil = 0f;
            health.RestoreFull();
            Enter(State.Patrol); // shows the visual again
        }

        // ------------------------------------------------------------------ senses

        Health FindNearestPlayer()
        {
            Health best = null;
            float bestDistance = float.MaxValue;
            foreach (Health candidate in Health.Active)
            {
                if (candidate.Team != Team.Players || candidate.IsDead)
                    continue;
                float d = Distance(candidate);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = candidate;
                }
            }
            return best;
        }

        protected bool CanSee(Health player)
        {
            if (player == null || player.IsDead)
                return false;
            if ((inWave && HuntsInWave) || (squad != null && squad.Sees(player)))
                return true; // in a squad it knows what its friends see
            Vector2 offset = player.transform.position - transform.position;
            return Mathf.Abs(offset.x) <= detectRange && Mathf.Abs(offset.y) <= verticalRange;
        }

        /// <summary>Has the player got away? Never in an arena wave, nor while a friend in its squad still sees them.</summary>
        protected bool HasLost(Health player) => LostBySenses(player) && (squad == null || !squad.Sees(player));

        bool LostBySenses(Health player) =>
            player == null || player.IsDead || (!(inWave && HuntsInWave) && Distance(player) > loseRange);

        static int sightBlockers = -1;

        /// <summary>
        /// Squads: a friend saw this player, so it notices them too (the squad has already waited the alert delay).
        /// Enemies fixed in place (turrets, the claw) still need a clear line to them.
        /// </summary>
        public void Alert(Health player)
        {
            if (player == null || player.IsDead || state is not (State.Patrol or State.TurnPause) || IsBusy)
                return;
            if (sightBlockers < 0)
                sightBlockers = LayerMask.GetMask("Default", "Ground");
            if (squad != null && SquadRoles.IsFixed(squad.Role) && !IsClear(Middle(), CenterOf(player), sightBlockers))
                return;
            target = sensed = player;
            FaceTarget();
            Enter(State.Notice);
        }

        /// <summary>Roughly the middle of a player's body: what beams and barrels aim at.</summary>
        protected static Vector3 CenterOf(Health player) => player.transform.position + Vector3.up;

        /// <summary>No wall between the two points?</summary>
        protected static bool IsClear(Vector3 from, Vector3 to, LayerMask walls) =>
            !Physics.Linecast(from, to, walls, QueryTriggerInteraction.Ignore);

        protected static float AngleTo(Vector3 from, Vector3 to) => Mathf.Atan2(to.y - from.y, to.x - from.x) * Mathf.Rad2Deg;

        protected static Vector2 DirectionOf(float angle) =>
            new(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));

        /// <summary>Turns a direct child of the visual so its +X points along a world angle, even while the visual is mirrored.</summary>
        protected void PointAt(Transform child, float angle)
        {
            Vector2 d = DirectionOf(angle);
            child.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x * facing) * Mathf.Rad2Deg);
        }

        protected State AlertOrCalm() => CanSee(target) ? State.Chase : State.Patrol;

        protected float Distance(Health other) => Vector2.Distance(other.transform.position, transform.position);

        protected float AttackActiveTime => attackActiveTime;

        /// <summary>Alone: always true. In a squad: it has an attack turn (ask before preparing an attack, not only in Enter).</summary>
        protected bool MayStartWarning() => squad == null || squad.AskForTurn();

        protected virtual void FaceTarget()
        {
            if (target == null)
                return;
            float dx = target.transform.position.x - transform.position.x;
            if (Mathf.Abs(dx) > 0.1f)
                facing = dx > 0f ? 1 : -1;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        GUIStyle labelStyle;

        // Health and state above its head while testing.
        void OnGUI()
        {
            Camera cam = Camera.main;
            if (cam == null || state == State.Dead)
                return;
            Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * 2.3f);
            if (screen.z < 0f)
                return;
            labelStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(16 * Screen.height / 1080f),
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
            };
            GUI.Label(new Rect(screen.x - 120f, Screen.height - screen.y - 15f, 240f, 30f),
                $"{health.Current}/{health.Max}  {state}", labelStyle);
        }
#endif
    }
}
