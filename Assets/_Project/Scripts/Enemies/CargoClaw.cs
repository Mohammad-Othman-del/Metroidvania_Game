using Metroidvania.Combat;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Cargo Claw: rides a rail under the ceiling and follows a player from above. It stops, glows orange and shows a line
    /// where it will drop, then drops. If it catches someone it lifts them and holds them: any hit on the claw, or a shock,
    /// frees them, so the partner has a moment to help. If nobody does, it squeezes (glowing orange first) and drops them.
    /// If it misses it stays on the floor for a while, the best moment to hit it.
    /// Its origin is the claw itself. The host decides who is caught; NetworkEnemy sends who it holds, so the caught
    /// player's own machine can stop their controls and carry them along.
    /// </summary>
    public class CargoClaw : EnemyBase
    {
        const float SquashGap = 0.45f; // the claw stops this far above the floor

        [Header("Rail")]
        [Tooltip("Length of the rail it rides on, with its start position in the middle.")]
        [SerializeField, Min(0f)] float railLength = 12f;
        [Tooltip("Seconds it stays above a player before it warns.")]
        [SerializeField, Min(0f)] float settleTime = 0.3f;

        [Header("Drop")]
        [SerializeField, Min(1f)] float dropSpeed = 14f;
        [SerializeField, Min(0.5f)] float riseSpeed = 5f;
        [Tooltip("Catches a player this close to its middle, sideways.")]
        [SerializeField, Min(0.1f)] float catchWidth = 0.7f;
        [Tooltip("What the drop stops on.")]
        [SerializeField] LayerMask floorLayers;

        [Header("Holding a player")]
        [Tooltip("How high the held player's feet are lifted off the floor.")]
        [SerializeField, Min(0f)] float liftHeight = 0.8f;
        [Tooltip("Seconds it holds on before it squeezes: the partner's time to help.")]
        [SerializeField, Min(0.5f)] float holdTime = 3f;
        [Tooltip("Seconds it glows orange before it squeezes.")]
        [SerializeField, Min(AttackWarning.MinSeconds)] float squeezeWarning = 0.7f;
        [Tooltip("Seconds it is dazed when it is made to let go.")]
        [SerializeField, Min(0f)] float letGoDaze = 1.2f;
        [Tooltip("The held player's feet are here. Child of the claw.")]
        [SerializeField] Transform grabPoint;

        [Header("Looks")]
        [Tooltip("1 m tall, hangs between the rail and the claw.")]
        [SerializeField] Transform cable;
        [Tooltip("Shown on the floor below it during the warning.")]
        [SerializeField] Transform dropMarker;
        [SerializeField] Transform leftFinger;
        [SerializeField] Transform rightFinger;
        [SerializeField] AudioClip grabClip;

        Vector3 home;
        float floorY;
        PlayerController held;
        float shownGrabAt;
        State shown;

        public override PlayerController Held => held;

        public override bool IsWarning => base.IsWarning || (shown == State.Grab && Time.time - shownGrabAt >= holdTime - squeezeWarning);

        protected override bool HuntsInWave => false; // it can't leave its rail

        /// <summary>For the 3D model, which draws the rail.</summary>
        public float RailLength => railLength;

        void Reset() => floorLayers = LayerMask.GetMask("Default", "Ground", "OneWayPlatform");

        protected override void Awake()
        {
            home = transform.position;
            base.Awake();
            ShowAim(0f);
        }

        // ------------------------------------------------------------------ deciding (host only)

        protected override void Think()
        {
            switch (state)
            {
                case State.Patrol:
                    if (AtRail && CanReach(target))
                        Enter(State.Notice);
                    break;

                case State.Chase: // riding along above the player
                    if (!CanReach(target))
                        Enter(State.Patrol);
                    else if (!AtRail || Mathf.Abs(target.transform.position.x - transform.position.x) > catchWidth * 0.6f)
                        stateTime = 0f;
                    else if (stateTime >= settleTime)
                        Enter(State.Telegraph); // stops here: walk out from under it
                    break;

                case State.Attack:
                    if (transform.position.y <= floorY + SquashGap + 0.01f)
                        Enter(State.Recover); // missed: it stays down there for a moment
                    break;

                case State.Grab:
                    HoldOrSqueeze();
                    break;

                default:
                    base.Think();
                    break;
            }
        }

        bool AtRail => transform.position.y >= home.y - 0.05f;

        /// <summary>Above the player, or in a squad where the player is being pushed to.</summary>
        float ChaseX => Squad != null && Squad.HasPlace ? Squad.GoalX : target.transform.position.x;

        bool CanReach(Health player) =>
            CanSee(player) && player.transform.position.y < transform.position.y
            && Mathf.Abs(player.transform.position.x - home.x) <= railLength * 0.5f + catchWidth;

        protected override void Act(float dt)
        {
            velocity = Vector2.zero; // it hangs on its rail: hits don't push it
            Vector3 p = transform.position;
            switch (state)
            {
                case State.Patrol:
                case State.Notice:
                case State.Chase:
                    if (!AtRail)
                        p.y = Mathf.MoveTowards(p.y, home.y, riseSpeed * dt);
                    else if (state == State.Patrol)
                    {
                        p.x = Mathf.MoveTowards(p.x, home.x + facing * railLength * 0.5f, data.PatrolSpeed * dt);
                        if (Mathf.Approximately(p.x, home.x + facing * railLength * 0.5f))
                            facing = -facing;
                    }
                    else if (state == State.Chase && target != null)
                        p.x = Mathf.Clamp(Mathf.MoveTowards(p.x, ChaseX, data.ChaseSpeed * dt),
                            home.x - railLength * 0.5f, home.x + railLength * 0.5f);
                    break;

                case State.Telegraph:
                    floorY = FloorBelow(p);
                    break;

                case State.Attack:
                    p.y = Mathf.Max(p.y - dropSpeed * dt, floorY + SquashGap);
                    transform.position = p;
                    TryCatch();
                    return;

                case State.Grab:
                    p.y = Mathf.MoveTowards(p.y, Mathf.Min(home.y, floorY + liftHeight - GripOffset), riseSpeed * dt);
                    break;
            }
            transform.position = p;
            ShowAim(0f);
        }

        /// <summary>How far below the claw the held player's feet are (a negative number).</summary>
        float GripOffset => grabPoint != null ? grabPoint.localPosition.y : -1.7f;

        float FloorBelow(Vector3 from) =>
            Physics.Raycast(from, Vector3.down, out RaycastHit hit, 30f, floorLayers, QueryTriggerInteraction.Ignore) ? hit.point.y : from.y - 10f;

        /// <summary>Catches a player in its way. A dodge, or the pause after being hurt, slips through its fingers.</summary>
        void TryCatch()
        {
            foreach (Health candidate in Health.Active)
            {
                if (candidate.Team != Team.Players || !candidate.CanBeDamaged || !candidate.TryGetComponent(out PlayerController player)
                    || player.ObservedState == Player.States.PlayerStateId.Grabbed)
                    continue;
                Vector2 feet = candidate.transform.position;
                float claw = transform.position.y;
                if (Mathf.Abs(feet.x - transform.position.x) > catchWidth || claw < feet.y || claw > feet.y + 2f)
                    continue;
                Enter(State.Grab);
                Hold(player);
                return;
            }
        }

        void HoldOrSqueeze()
        {
            // Fell, respawned, or their machine never got the message: let go.
            if (held == null || !held.TryGetComponent(out Health health) || health.IsDead
                || (stateTime > 1f && Vector2.Distance(held.transform.position, transform.position) > 4f))
            {
                Enter(State.Recover);
                return;
            }
            if (stateTime < holdTime)
                return;
            // No side: a grip can't be blocked.
            DamageSystem.Apply(held.GetComponentInChildren<Hurtbox>(),
                new DamageInfo(data.AttackDamage, Vector2.zero, 0f, Team.Enemies, gameObject));
            Enter(State.Recover);
        }

        protected override void OnHitTaken(in DamageInfo info)
        {
            if (state == State.Grab)
                Daze(letGoDaze); // the partner hit it: it lets go (see ShowState)
        }

        // ------------------------------------------------------------------ holding (every machine)

        /// <summary>Clients: the host says who is held.</summary>
        public override void ShowHeld(PlayerController player) => Hold(player);

        void Hold(PlayerController player)
        {
            if (held == player)
                return;
            if (held != null)
                held.LeaveGrab();
            held = player;
            if (held == null)
                return;
            held.EnterGrab(grabPoint != null ? grabPoint : transform); // only does something on the machine that controls them
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null && grabClip != null && AttackWarning.IsNearCamera(transform.position, 20f))
                feedback.PlaySfx(grabClip, 0.8f, 0.7f);
        }

        void OnDestroy() => Hold(null);

        protected override void ShowState(State s)
        {
            if (s == State.Grab && shown != State.Grab)
                shownGrabAt = Time.time;
            shown = s;
            if (s != State.Grab)
                Hold(null); // whatever ended the grip, the player is free
            if (cable != null)
                cable.gameObject.SetActive(s != State.Dead);
            if (dropMarker != null)
                dropMarker.gameObject.SetActive(s == State.Telegraph);
            SetFingers(s switch
            {
                State.Grab => 8f,
                State.Telegraph or State.Attack => 48f, // wide open: it is about to grab
                _ => 25f,
            });
        }

        void SetFingers(float angle)
        {
            if (leftFinger != null)
                leftFinger.localRotation = Quaternion.Euler(0f, 0f, -angle);
            if (rightFinger != null)
                rightFinger.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        /// <summary>Doesn't aim, but this runs every frame on every machine: keeps the cable and the marker in place.</summary>
        public override void ShowAim(float angle)
        {
            Vector3 p = transform.position;
            if (cable != null)
            {
                float length = Mathf.Max(0.05f, home.y + 0.5f - p.y); // the rail is half a metre above its resting place
                cable.localScale = new Vector3(cable.localScale.x, length, cable.localScale.z);
                cable.localPosition = new Vector3(0f, length * 0.5f, 0f);
            }
            if (dropMarker != null && dropMarker.gameObject.activeSelf)
            {
                float drop = p.y - FloorBelow(p);
                dropMarker.localScale = new Vector3(dropMarker.localScale.x, drop, dropMarker.localScale.z);
                dropMarker.localPosition = new Vector3(0f, -drop * 0.5f, 0f);
            }
        }
    }
}
