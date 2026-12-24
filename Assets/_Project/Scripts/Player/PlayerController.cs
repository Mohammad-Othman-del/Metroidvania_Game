using System;
using Metroidvania.Abilities;
using Metroidvania.Combat;
using Metroidvania.Core;
using Metroidvania.Input;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Player
{
    /// <summary>The three ability buttons: Q / RT, R / RB, F / R3 (the same for both characters).</summary>
    public enum AbilityButton : byte { Ability, Ability2, Ability3 }

    /// <summary>
    /// Runs the movement state machine (Idle, Run, Jump, Fall, Dodge) and owns everything the states
    /// share: velocity, timers (coyote, jump buffer, dodge cooldown) and the movement helpers.
    /// Collisions are left to <see cref="CharacterMotor"/>, and input comes from whatever
    /// <see cref="IInputProvider"/> sits on the same object.
    /// </summary>
    [RequireComponent(typeof(CharacterMotor))]
    [DisallowMultipleComponent]
    public class PlayerController : MonoBehaviour, IInvulnerabilitySource, IAirHolder
    {
        const float MaxStep = 1f / 30f;          // a hitch never simulates more than this in one go
        const float MoveDeadzone = 0.1f;
        const float StoppedSpeed = 0.05f;        // below this horizontal speed we count as standing still
        const float DropThroughInputY = -0.5f;   // how far down the stick must be to drop through
        const float DodgeBufferTime = 0.1f;      // a dodge pressed this long before it's allowed still happens
        const float AttackBufferTime = 0.15f;    // an attack pressed during a swing queues the next one

        [SerializeField] MovementSettings settings;
        [Tooltip("Child holding the visuals. It is mirrored on X to face the movement direction.")]
        [SerializeField] Transform visual;
        [Tooltip("For 3D character models: turn the visuals around (180° on Y) instead of mirroring them, so the model's left and right hands stay the same.")]
        [SerializeField] bool turnToFace;
        [Tooltip("The model turns itself (e.g. SparkAnimator): leave the visuals' facing alone.")]
        [SerializeField] bool modelTurnsItself;

        CharacterMotor motor;
        IInputProvider input;
        PlayerCombat combat;
        ChargeMeter charge;
        AbilityController abilities;
        PlayerStateId remoteState;
        float braceMoveShare = 0.3f;
        int wallClingDirection;      // +1 wall on the right, -1 on the left
        float wallSlideSpeed = 2f;
        float wallJumpPush = 7f;
        float wallJumpSteerLock = 0.15f;
        int pendingWallJump;         // set just before Jump starts from a wall
        float steerLockTimer;        // ignores steering briefly after a wall jump
        float slamWindup = 0.12f;
        float slamSpeed = 30f;
        float slamRecovery = 0.3f;
        bool slamPlunging;           // invulnerable while diving down
        bool airDashAvailable = true; // one Air Dash per airtime; refreshed on landing or grabbing a wall
        int airDashDirection = 1;
        float airDashSpeed = 24f;
        float airDashDuration = 0.3f;
        Health health;
        bool hurtPending;
        bool deathPending;
        float visualRestHeight = 1f;
        DamageInfo pendingHit;
        PlayerStateMachine stateMachine;
        Vector2 velocity;
        float coyoteTimer;
        float jumpBufferTimer;
        float dodgeBufferTimer;
        float dodgeCooldownTimer;
        float attackBufferTimer;
        int airDodgesUsed;
        bool isJumping; // rising from our own jump, so releasing the button may cut it short
        ComboRunner comboRunner;

        // ------------------------------------------------------------------ public API

        public MovementSettings Settings
        {
            get => settings;
            set
            {
                settings = value;
                ApplySettingsToMotor();
            }
        }

        public CharacterMotor Motor => motor;
        public bool IsGrounded => motor.IsGrounded;

        public Vector2 Velocity
        {
            get => velocity;
            internal set => velocity = value;
        }

        /// <summary>1 facing right, -1 facing left.</summary>
        public int Facing { get; private set; } = 1;

        public PlayerInputFrame LastInput { get; private set; }

        public PlayerStateId State => stateMachine.CurrentId;
        public PlayerStateId PreviousState => stateMachine.PreviousId;

        /// <summary>Out of health and waiting to respawn (or, later, to be revived).</summary>
        public bool IsDead => stateMachine != null && State == PlayerStateId.Dead;

        /// <summary>
        /// True during the dodge's invulnerability window (settings: dodgeInvulnerableStart / Time).
        /// Health checks this, so hits are ignored while it is true.
        /// </summary>
        public bool IsInvulnerable
        {
            get
            {
                if (stateMachine == null)
                    return false;
                if (State == PlayerStateId.Slam)
                    return slamPlunging; // can't be hit while diving down
                if (State != PlayerStateId.Dodge)
                    return false;
                float t = stateMachine.Current.TimeInState;
                return t >= settings.dodgeInvulnerableStart
                       && t < settings.dodgeInvulnerableStart + settings.dodgeInvulnerableTime;
            }
        }

        public event Action Jumped;
        public event Action Landed;
        public event Action Dodged;

        /// <summary>Raised with (from, to) whenever the movement state changes.</summary>
        public event Action<PlayerStateId, PlayerStateId> StateChanged;

        /// <summary>Moves the character instantly and clears its motion, e.g. for respawning.</summary>
        public void Teleport(Vector3 position)
        {
            transform.position = GameplayPlane.Project(position);
            velocity = Vector2.zero;
            isJumping = false;
            coyoteTimer = jumpBufferTimer = dodgeBufferTimer = attackBufferTimer = 0f;
            comboRunner?.Reset(); // respawn or room change: the combo ends
            if (State != PlayerStateId.Fall)
                stateMachine.ChangeState(PlayerStateId.Fall);
        }

        /// <summary>
        /// The state as seen on this machine: the real one where this character is controlled, and the
        /// synced one (see <see cref="ShowRemoteState"/>) on machines that only display it.
        /// </summary>
        public PlayerStateId ObservedState => isActiveAndEnabled ? State : remoteState;

        /// <summary>For remote copies: the owner's current state, as received over the network.</summary>
        public void ShowRemoteState(PlayerStateId state) => remoteState = state;

        // ------------------------------------------------------------------ Furnace Charge

        float shoulderWindup;
        float shoulderSpeed;
        float shoulderDuration;

        internal float ShoulderWindup => shoulderWindup;
        internal float ShoulderDuration => shoulderDuration;

        /// <summary>Free to start a shoulder charge: idle, running, jumping or falling.</summary>
        public bool CanStartShoulderCharge =>
            stateMachine != null && State is PlayerStateId.Idle or PlayerStateId.Run or PlayerStateId.Jump or PlayerStateId.Fall;

        /// <summary>
        /// Forge's Furnace Charge: a short wind-up (<paramref name="windup"/> s, held in place), then a level dash at
        /// <paramref name="speed"/> for <paramref name="duration"/> s the way he faces. A solid wall stops it.
        /// </summary>
        public bool EnterShoulderCharge(float windup, float speed, float duration)
        {
            if (!CanStartShoulderCharge)
                return false;
            shoulderWindup = windup;
            shoulderSpeed = speed;
            shoulderDuration = duration;
            stateMachine.ChangeState(PlayerStateId.ShoulderCharge);
            return true;
        }

        internal void BeginShoulderCharge()
        {
            velocity = Vector2.zero;
            isJumping = false;
            FaceTowards(LastInput.Move.x);
        }

        /// <summary>Wind-up: held in place (no gravity), then the dash: level and fast, through the motor.</summary>
        internal void ShoulderChargeMovement(float dt, bool dashing)
        {
            velocity = dashing ? new Vector2(Facing * shoulderSpeed, 0f) : Vector2.zero;
            MoveMotor(dt, 0f);
        }

        internal void EndShoulderCharge() =>
            velocity.x = Mathf.Clamp(velocity.x, -settings.maxRunSpeed, settings.maxRunSpeed);

        // ------------------------------------------------------------------ hazard return (heat zones)

        /// <summary>Raised on a copy that isn't controlled here when a hazard sends it back (online: sent to its owner).</summary>
        public event Action<Vector3> ReturnRequested;

        /// <summary>A hazard (a heat zone) puts this character back at a safe spot. Works on remote copies too.</summary>
        public void RequestReturnTo(Vector3 position)
        {
            if (isActiveAndEnabled)
                Teleport(position);
            else
                ReturnRequested?.Invoke(position);
        }

        // ------------------------------------------------------------------ charged actions (Cut Through)

        Action chargeCompleted;
        Action<bool> chargeEnded;

        internal float ChargeTime { get; private set; }
        internal bool ChargeDone { get; private set; }

        /// <summary>The button that keeps the charge going while held.</summary>
        internal AbilityButton ChargeButton { get; private set; }

        /// <summary>Is this ability button held in this input frame?</summary>
        internal static bool IsHeld(in PlayerInputFrame frame, AbilityButton button) => button switch
        {
            AbilityButton.Ability => frame.AbilityHeld,
            AbilityButton.Ability2 => frame.Ability2Held,
            _ => frame.Ability3Held,
        };

        /// <summary>On the ground and free to start charging (idle or running).</summary>
        public bool CanStartChargedAction =>
            stateMachine != null && motor.IsGrounded && (State == PlayerStateId.Idle || State == PlayerStateId.Run);

        /// <summary>
        /// Stand still and charge for <paramref name="chargeTime"/> while <paramref name="button"/> is held, then
        /// <paramref name="onCompleted"/> runs. <paramref name="onEnded"/> runs when it's over (true if it completed,
        /// false if cancelled by letting go, a dodge, a hit...). Returns false if it can't start now.
        /// </summary>
        public bool EnterChargedAction(float chargeTime, AbilityButton button, Action onCompleted, Action<bool> onEnded)
        {
            if (!CanStartChargedAction)
                return false;
            ChargeTime = chargeTime;
            ChargeButton = button;
            ChargeDone = false;
            chargeCompleted = onCompleted;
            chargeEnded = onEnded;
            stateMachine.ChangeState(PlayerStateId.Cut);
            return true;
        }

        internal void CompleteChargedAction()
        {
            if (ChargeDone)
                return;
            ChargeDone = true;
            chargeCompleted?.Invoke();
        }

        internal void EndChargedAction()
        {
            Action<bool> ended = chargeEnded;
            chargeCompleted = null;
            chargeEnded = null;
            ended?.Invoke(ChargeDone);
        }

        /// <summary>Standing on the ground and free to raise a shield.</summary>
        public bool CanStartBrace =>
            stateMachine != null && !HandsBusy && motor.IsGrounded && (State == PlayerStateId.Idle || State == PlayerStateId.Run);

        /// <summary>Starts bracing (Shield Brace), moving at <paramref name="moveShare"/> of run speed.</summary>
        public void EnterBrace(float moveShare)
        {
            if (!CanStartBrace)
                return;
            braceMoveShare = Mathf.Clamp01(moveShare);
            stateMachine.ChangeState(PlayerStateId.Brace);
        }

        internal float BraceMoveShare => braceMoveShare;

        /// <summary>In the air, touching a wall on that side, and not just pushed off a wall.</summary>
        public bool CanStartWallCling(int wallDirection) =>
            stateMachine != null && !motor.IsGrounded && steerLockTimer <= 0f && wallDirection != 0
            && motor.WallDirection == wallDirection
            && (State == PlayerStateId.Fall || State == PlayerStateId.Jump);

        /// <summary>Starts clinging to the wall on <paramref name="wallDirection"/> (Wall Cling).</summary>
        public void EnterWallCling(int wallDirection, float slideSpeed, float jumpPush, float jumpSteerLock)
        {
            if (!CanStartWallCling(wallDirection))
                return;
            wallClingDirection = wallDirection;
            wallSlideSpeed = slideSpeed;
            wallJumpPush = jumpPush;
            wallJumpSteerLock = jumpSteerLock;
            stateMachine.ChangeState(PlayerStateId.WallCling);
        }

        internal int WallClingDirection => wallClingDirection;

        /// <summary>The Ground Slam just hit the ground (shockwave, breaking floors).</summary>
        public event Action SlamImpact;

        /// <summary>In the air and free to start a Ground Slam.</summary>
        public bool CanStartSlam =>
            stateMachine != null && !HandsBusy && !motor.IsGrounded && (State == PlayerStateId.Jump || State == PlayerStateId.Fall);

        /// <summary>Starts a Ground Slam: hang for <paramref name="windup"/>, then dive at <paramref name="speed"/>.</summary>
        public void EnterSlam(float windup, float speed, float recovery)
        {
            if (!CanStartSlam)
                return;
            slamWindup = windup;
            slamSpeed = speed;
            slamRecovery = recovery;
            stateMachine.ChangeState(PlayerStateId.Slam);
        }

        internal float SlamWindup => slamWindup;
        internal float SlamRecovery => slamRecovery;

        internal void SetSlamPlunging(bool plunging) => slamPlunging = plunging;

        /// <summary>Wind-up: hang in the air, no gravity.</summary>
        internal void HoldInAir()
        {
            velocity = Vector2.zero;
            isJumping = false;
        }

        /// <summary>Dive straight down.</summary>
        internal void Plunge(float dt)
        {
            velocity = new Vector2(0f, -slamSpeed);
            MoveMotor(dt, velocity.y);
        }

        internal void NotifySlamImpact() => SlamImpact?.Invoke();

        /// <summary>In the air (or on a wall) with this airtime's Air Dash still unused.</summary>
        public bool CanStartAirDash =>
            stateMachine != null && !motor.IsGrounded && airDashAvailable
            && (State == PlayerStateId.Jump || State == PlayerStateId.Fall || State == PlayerStateId.WallCling);

        /// <summary>Starts an Air Dash. It replaces this airtime's air dodge, and uses up the dodge press.</summary>
        public void EnterAirDash(int direction, float speed, float duration)
        {
            if (!CanStartAirDash)
                return;
            airDashAvailable = false;
            airDodgesUsed = settings.airDodges;
            dodgeBufferTimer = 0f;
            isJumping = false;
            airDashDirection = direction >= 0 ? 1 : -1;
            airDashSpeed = speed;
            airDashDuration = duration;
            Facing = airDashDirection;
            stateMachine.ChangeState(PlayerStateId.AirDash);
        }

        internal float AirDashDuration => airDashDuration;

        /// <summary>Level, fast, no gravity.</summary>
        internal void AirDashMove(float dt)
        {
            velocity = new Vector2(airDashDirection * airDashSpeed, 0f);
            MoveMotor(dt, 0f);
        }

        /// <summary>After an Air Dash, keep only normal run speed so it doesn't fling the character on.</summary>
        internal void EndAirDash() => velocity.x = Mathf.Clamp(velocity.x, -settings.maxRunSpeed, settings.maxRunSpeed);

        /// <summary>Grabbing the wall: stop rising, face away from it, and get the air dodge back.</summary>
        internal void BeginWallCling()
        {
            velocity = Vector2.zero;
            isJumping = false;
            Facing = -wallClingDirection;
            airDodgesUsed = 0;
            airDashAvailable = true;
        }

        /// <summary>Slides slowly down the wall, pressed against it so contact isn't lost.</summary>
        internal void WallSlide(float dt)
        {
            velocity = new Vector2(wallClingDirection, -wallSlideSpeed);
            MoveMotor(dt, velocity.y);
        }

        /// <summary>The next Jump starts as a wall jump away from the current wall.</summary>
        internal void PrepareWallJump() => pendingWallJump = wallClingDirection;

        /// <summary>Sets horizontal speed, e.g. sliding back after a blocked hit.</summary>
        public void Push(float horizontalSpeed) => velocity.x = horizontalSpeed;

        /// <summary>Gets up after being revived (leaves the Dead state where it lies).</summary>
        public void StandUp()
        {
            if (stateMachine != null && State == PlayerStateId.Dead)
                stateMachine.ChangeState(PlayerStateId.Fall);
        }

        /// <summary>
        /// Shows the character facing a direction without simulating it. Used when something else
        /// drives this character, e.g. a remote player whose position comes from the network.
        /// </summary>
        public void ShowFacing(int direction)
        {
            Facing = direction >= 0 ? 1 : -1;
            ApplyFacingToVisual();
        }

        // ------------------------------------------------------------------ Unity

        void Reset()
        {
            Transform child = transform.Find("Visual");
            if (child != null)
                visual = child;
        }

        void Awake()
        {
            motor = GetComponent<CharacterMotor>();
            combat = GetComponent<PlayerCombat>();
            charge = GetComponent<ChargeMeter>();
            abilities = GetComponent<AbilityController>();
            health = GetComponent<Health>();
            if (health != null)
            {
                health.Damaged += OnDamaged;
                health.Died += OnDied;
            }
            input = GetComponent<IInputProvider>();
            if (combat != null && combat.HasCombos)
            {
                comboRunner = new ComboRunner(combat.Combo, combat.Tuning);
                comboRunner.SlamLanded += step => combat.OnAirSlamLanded(step.attack);
            }

            if (settings == null)
            {
                Debug.LogWarning($"{nameof(PlayerController)} on '{name}' has no MovementSettings; using defaults.", this);
                settings = ScriptableObject.CreateInstance<MovementSettings>();
            }

            stateMachine = new PlayerStateMachine();
            stateMachine.Add(new IdleState(this));
            stateMachine.Add(new RunState(this));
            stateMachine.Add(new JumpState(this));
            stateMachine.Add(new FallState(this));
            stateMachine.Add(new DodgeState(this));
            stateMachine.Add(new AttackState(this));
            stateMachine.Add(new HurtState(this));
            stateMachine.Add(new DeadState(this));
            stateMachine.Add(new HealState(this));
            stateMachine.Add(new BraceState(this));
            stateMachine.Add(new WallClingState(this));
            stateMachine.Add(new SlamState(this));
            stateMachine.Add(new AirDashState(this));
            stateMachine.Add(new CutState(this));
            stateMachine.Add(new ShoulderChargeState(this));
            if (visual != null)
                visualRestHeight = visual.localScale.y;
            stateMachine.StateChanged += (from, to) => StateChanged?.Invoke(from, to);
            stateMachine.StateChanged += (from, to) =>
            {
                // Dodging, air dashing, abilities, healing, getting hit: the combo (and any air hold) ends.
                if (comboRunner != null && to is not (PlayerStateId.Idle or PlayerStateId.Run or PlayerStateId.Jump
                        or PlayerStateId.Fall or PlayerStateId.Attack))
                    comboRunner.Reset();
            };
            stateMachine.Start(PlayerStateId.Fall); // Fall settles into Idle on the first grounded step

            if (input == null)
            {
                Debug.LogError($"{nameof(PlayerController)} on '{name}' needs an IInputProvider (e.g. HumanInputProvider).", this);
                enabled = false;
                return;
            }

            ApplySettingsToMotor();
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, MaxStep);
            if (dt > 0f)
                Tick(input.ReadInput(), dt);
        }

        void Tick(PlayerInputFrame frame, float dt)
        {
            LastInput = frame;
            ApplySettingsToMotor(); // cheap, and keeps values edited while playing in sync

            if (frame.JumpPressed)
                jumpBufferTimer = settings.jumpBufferTime;
            if (frame.DodgePressed)
                dodgeBufferTimer = DodgeBufferTime;
            if (frame.AttackPressed && !LightAttacksBlocked)
                attackBufferTimer = AttackBufferTime;

            if (comboRunner != null)
            {
                // Carrying (Heavy Throw) or downed: attack presses don't count.
                if (!HandsBusy && State != PlayerStateId.Dead)
                {
                    if (frame.AttackPressed && !LightAttacksBlocked)
                        comboRunner.Press(ComboButton.Light, frame.UpHeld);
                    if (frame.HeavyPressed)
                        comboRunner.Press(ComboButton.Heavy, frame.UpHeld);
                }
                comboRunner.Tick(dt, motor.IsGrounded);
            }

            if (abilities != null && State != PlayerStateId.Dead)
                abilities.Tick(frame, dt);

            // Getting hit overrides whatever we were doing (and ends the combo).
            if (deathPending || hurtPending)
                comboRunner?.Reset();
            if (deathPending)
            {
                deathPending = hurtPending = false;
                stateMachine.ChangeState(PlayerStateId.Dead);
            }
            else if (hurtPending)
            {
                hurtPending = false;
                if (State != PlayerStateId.Dead) // online, the hit and the death can arrive in either order
                    stateMachine.ChangeState(PlayerStateId.Hurt);
            }

            bool wasGrounded = motor.IsGrounded;
            stateMachine.Tick(frame, dt);

            if (velocity.y <= 0f)
                isJumping = false;
            if (motor.IsGrounded)
            {
                coyoteTimer = settings.coyoteTime;
                airDodgesUsed = 0;
                airDashAvailable = true;
            }
            else
            {
                coyoteTimer -= dt;
            }
            jumpBufferTimer -= dt;
            dodgeBufferTimer -= dt;
            attackBufferTimer -= dt;
            dodgeCooldownTimer -= dt;
            steerLockTimer -= dt;

            if (!wasGrounded && motor.IsGrounded)
            {
                comboRunner?.OnLanded();
                Landed?.Invoke();
            }

            ApplyFacingToVisual();
        }

        // ------------------------------------------------------------------ queries used by states

        internal bool JumpBuffered => jumpBufferTimer > 0f;

        /// <summary>On the ground, or just left it (coyote time).</summary>
        internal bool CanJump => motor.IsGrounded || coyoteTimer > 0f;

        internal bool DodgeRequested => dodgeBufferTimer > 0f;

        internal PlayerCombat Combat => combat;

        internal bool AttackRequested => comboRunner != null
            ? !HandsBusy && comboRunner.HasStartablePress(motor.IsGrounded)
            : attackBufferTimer > 0f && combat != null && combat.CanAttack && !HandsBusy;

        /// <summary>The character's combos (null if it has none, e.g. the test capsule): which step plays, timing, floats.</summary>
        public ComboRunner ComboRunner => comboRunner;

        /// <summary>Spark's spike is away (Spike Throw): light attacks don't work; heavies and everything else still do.</summary>
        public bool LightAttacksBlocked { get; set; }

        /// <summary>Carrying something (Heavy Throw): no attacking, bracing or slamming.</summary>
        public bool HandsBusy { get; set; }

        /// <summary>Scales run speed, e.g. slower while carrying a crate. 1 = normal.</summary>
        public float MoveMultiplier { get; set; } = 1f;

        /// <summary>
        /// Raised on a copy that isn't controlled here when someone launches it, with the height in metres.
        /// Online, NetworkPlayer sends it to the machine that controls the character.
        /// </summary>
        public event Action<float> LaunchRequested;

        /// <summary>Throws this character straight up (Forge's Heavy Throw on Spark). Works on remote copies too.</summary>
        public void RequestLaunch(float height)
        {
            if (isActiveAndEnabled)
                Launch(height);
            else
                LaunchRequested?.Invoke(height);
        }

        /// <summary>Launches this character so its feet rise about <paramref name="height"/> metres. Controlling machine only.</summary>
        public void Launch(float height)
        {
            if (stateMachine == null || State == PlayerStateId.Dead || height <= 0f)
                return;
            velocity = new Vector2(0f, Mathf.Sqrt(2f * settings.Gravity * height));
            isJumping = false; // full height: letting go of Jump doesn't cut a launch short
            coyoteTimer = 0f;
            motor.Unground(); // so Fall doesn't count the launch as a landing on the first step
            if (State != PlayerStateId.Fall)
                stateMachine.ChangeState(PlayerStateId.Fall);
        }

        internal void ConsumeAttackRequest() => attackBufferTimer = 0f;

        internal ChargeMeter Charge => charge;

        /// <summary>Enough charge for a heal, and health to restore.</summary>
        internal bool CanHeal =>
            charge != null && charge.CanAffordHeal && health != null && !health.IsDead && health.Current < health.Max;

        /// <summary>A heal finished: spend the charge, restore health (through the host when online).</summary>
        internal void CompleteHeal()
        {
            if (charge.TrySpend(charge.HealCost))
                health.Heal(charge.HealAmount);
        }

        internal bool CanDodge =>
            dodgeCooldownTimer <= 0f && (motor.IsGrounded || airDodgesUsed < settings.airDodges);

        internal bool HasMoveInput(in PlayerInputFrame frame) => Mathf.Abs(frame.Move.x) > MoveDeadzone;

        internal bool IsMovingOrTryingTo(in PlayerInputFrame frame) =>
            HasMoveInput(frame) || Mathf.Abs(velocity.x) > StoppedSpeed;

        // ------------------------------------------------------------------ actions used by states

        /// <summary>Run acceleration, gravity and collision for one step: what Idle, Run, Jump and Fall all do.</summary>
        internal void StandardMovement(in PlayerInputFrame frame, float dt) => StandardMovement(frame, dt, 1f);

        /// <summary>Like <see cref="StandardMovement(in PlayerInputFrame, float)"/>, with run input scaled by <paramref name="moveShare"/> (e.g. slower while attacking).</summary>
        internal void StandardMovement(in PlayerInputFrame frame, float dt, float moveShare)
        {
            if (IsComboHolding)
            {
                HoldMovement(dt);
                return;
            }
            if (steerLockTimer <= 0f)
                ApplyRun(frame.Move.x * moveShare, dt);
            float verticalBefore = velocity.y;
            ApplyGravity(frame.JumpHeld, dt);
            MoveMotor(dt, verticalBefore);
        }

        /// <summary>
        /// Moves the motor by the current velocity. Vertically it uses the average of
        /// <paramref name="verticalBefore"/> and the current speed, so jump height doesn't depend on frame rate.
        /// </summary>
        /// <summary>
        /// Movement while attacking. During the wind-up, on the ground, the attack steps forward by its
        /// <see cref="AttackDefinition.forwardStep"/> (stopping at walls, ledges and enemies); otherwise the stick
        /// steers at <paramref name="moveShare"/> of run speed (0 = planted). Gravity and collisions as usual.
        /// </summary>
        internal void AttackMovement(in PlayerInputFrame frame, float dt, AttackDefinition attack, float attackTime, float moveShare)
        {
            if (IsComboHolding)
            {
                HoldMovement(dt);
                return;
            }
            float stepSpeed = 0f;
            if (attack.forwardStep > 0f && motor.IsGrounded && attackTime < attack.startup)
            {
                stepSpeed = attack.forwardStep / Mathf.Max(attack.startup, 0.05f);
                if (StepBlocked(stepSpeed * dt))
                    stepSpeed = 0f;
            }

            if (stepSpeed > 0f)
                velocity.x = Facing * stepSpeed;
            else if (steerLockTimer <= 0f)
                ApplyRun(frame.Move.x * moveShare, dt);

            float verticalBefore = velocity.y;
            ApplyGravity(frame.JumpHeld, dt);
            MoveMotor(dt, verticalBefore);
        }

        /// <summary>
        /// Would stepping <paramref name="distance"/> forward walk off a ledge or into an enemy? (Walls are left
        /// to the motor, which simply stops there.)
        /// </summary>
        bool StepBlocked(float distance)
        {
            var capsule = motor.GetComponent<CapsuleCollider>();
            float radius = capsule != null ? capsule.radius : 0.4f;
            float height = capsule != null ? capsule.height : 2f;
            Vector3 position = transform.position;

            // Ledge: no floor just past the front of the feet.
            Vector3 probe = position + new Vector3(Facing * (radius + distance + 0.05f), 0.3f, 0f);
            if (!Physics.Raycast(probe, Vector3.down, 0.6f, motor.FloorLayers, QueryTriggerInteraction.Ignore))
                return true;

            // Enemy: a hurtbox of another team right in front.
            Team ownTeam = health != null ? health.Team : Team.Players;
            Vector3 center = position + new Vector3(Facing * (radius + distance * 0.5f + 0.1f), height * 0.5f, 0f);
            var halfExtents = new Vector3(distance * 0.5f + 0.1f, height * 0.4f, 1f);
            int count = Physics.OverlapBoxNonAlloc(center, halfExtents, stepOverlaps, Quaternion.identity,
                CombatLayers.HurtboxMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
                if (stepOverlaps[i].TryGetComponent(out Hurtbox hurtbox) && hurtbox.OwnerObject != gameObject
                    && hurtbox.Team != ownTeam && hurtbox.Team != Team.Neutral)
                    return true;
            return false;
        }

        readonly Collider[] stepOverlaps = new Collider[8];

        // ------------------------------------------------------------------ air combos

        const float HoldFollowSpeed = 8f; // m/s while sliding to hitting distance during a hold

        float launchRiseSpeed;
        float holdFollowX;
        bool holdFollowing;

        /// <summary>An air hit is holding this character up: no falling and no steering (see <see cref="ComboRunner.IsHolding"/>).</summary>
        internal bool IsComboHolding => comboRunner != null && comboRunner.IsHolding && !motor.IsGrounded;

        // An enemy hit by this character's launcher or air lights stays up exactly as long as this character does.
        bool IAirHolder.ControlsHoldHere => isActiveAndEnabled;
        bool IAirHolder.IsHoldingInAir => isActiveAndEnabled && IsComboHolding;
        void IAirHolder.OnHoldRejected() => comboRunner?.EndHold(); // the host said no: fall normally

        /// <summary>The launcher hit: rise <paramref name="height"/> metres over <paramref name="time"/> seconds.</summary>
        internal void BeginLauncherRise(float height, float time)
        {
            launchRiseSpeed = height / Mathf.Max(time, 0.05f);
            isJumping = false;
            holdFollowing = false;
            motor.Unground();
        }

        /// <summary>Rising after a launcher hit: straight up through the motor (a ceiling stops it), no gravity.</summary>
        internal void LauncherRiseMovement(float dt)
        {
            velocity = new Vector2(0f, launchRiseSpeed);
            MoveMotor(dt, velocity.y);
        }

        /// <summary>
        /// An air hit landed: slide towards hitting distance from the target (<paramref name="hitDistance"/> in front
        /// of it), moving at most <paramref name="maxMove"/> metres. Walls stop it (it goes through the motor).
        /// </summary>
        internal void FollowHeldTarget(float targetX, float hitDistance, float maxMove)
        {
            float x = transform.position.x;
            float desired = targetX - Facing * hitDistance;
            holdFollowX = x + Mathf.Clamp(desired - x, -maxMove, maxMove);
            holdFollowing = true;
        }

        void HoldMovement(float dt)
        {
            float x = transform.position.x;
            velocity.x = holdFollowing ? Mathf.Clamp((holdFollowX - x) / dt, -HoldFollowSpeed, HoldFollowSpeed) : 0f;
            velocity.y = 0f;
            MoveMotor(dt, 0f);
            if (!holdFollowing || Mathf.Abs(holdFollowX - transform.position.x) < 0.02f || Mathf.Abs(velocity.x) < 0.01f)
                holdFollowing = false;
        }

        /// <summary>The air slam: hangs during the wind-up, then drives straight down at <paramref name="speed"/>.</summary>
        internal void AirSlamMovement(float dt, bool diving, float speed)
        {
            velocity = diving ? new Vector2(0f, -speed) : Vector2.zero;
            isJumping = false;
            MoveMotor(dt, velocity.y);
        }

        internal void MoveMotor(float dt, float verticalBefore)
        {
            var stepVelocity = new Vector2(velocity.x, 0.5f * (verticalBefore + velocity.y));
            Vector2 resolved = motor.Move(stepVelocity, dt);

            velocity.x = resolved.x;
            if (!Mathf.Approximately(resolved.y, stepVelocity.y))
                velocity.y = resolved.y; // a floor, ceiling or slope changed our vertical motion
        }

        internal void StartJump()
        {
            velocity.y = settings.JumpVelocity;
            if (pendingWallJump != 0)
            {
                // Wall jump: pushed away from the wall, with steering ignored for a moment so the push carries.
                velocity.x = -pendingWallJump * wallJumpPush;
                Facing = -pendingWallJump;
                steerLockTimer = wallJumpSteerLock;
                pendingWallJump = 0;
            }
            isJumping = true;
            coyoteTimer = 0f;
            jumpBufferTimer = 0f;
            Jumped?.Invoke();
        }

        /// <summary>Down + jump while standing on a one-way platform: falls through it and uses up the jump press.</summary>
        internal bool TryDropThrough(in PlayerInputFrame frame)
        {
            if (frame.Move.y > DropThroughInputY || !motor.IsGrounded || !motor.IsOnOneWayPlatform)
                return false;

            motor.DropThrough(settings.dropThroughTime);
            coyoteTimer = 0f;
            jumpBufferTimer = 0f;
            return true;
        }

        internal void BeginDodge(int direction)
        {
            Facing = direction;
            if (!motor.IsGrounded)
                airDodgesUsed++;
            dodgeBufferTimer = 0f;
            isJumping = false;
            velocity = new Vector2(direction * settings.dodgeSpeed, 0f);
            comboRunner?.Reset(); // dodging ends the combo, on the ground and in the air
            Dodged?.Invoke();
        }

        /// <summary>Knockback away from the attacker. Called when the Hurt state starts.</summary>
        internal void BeginHurt()
        {
            float side = Mathf.Abs(pendingHit.Direction.x) > 0.01f ? Mathf.Sign(pendingHit.Direction.x) : -Facing;
            float push = Mathf.Max(pendingHit.Knockback, settings.hurtKnockback);
            velocity = new Vector2(side * push, settings.hurtPopUp);
            isJumping = false;
            jumpBufferTimer = dodgeBufferTimer = attackBufferTimer = 0f;
        }

        /// <summary>Gravity and collisions only, no steering: being knocked back.</summary>
        internal void UncontrolledMovement(float dt)
        {
            float verticalBefore = velocity.y;
            ApplyGravity(false, dt);
            MoveMotor(dt, verticalBefore);
        }

        internal void EndDodge()
        {
            dodgeCooldownTimer = settings.dodgeCooldown;
            velocity.x = Mathf.Clamp(velocity.x, -settings.maxRunSpeed, settings.maxRunSpeed);
        }

        internal void FaceTowards(float moveX)
        {
            if (Mathf.Abs(moveX) > MoveDeadzone)
                Facing = moveX > 0f ? 1 : -1;
        }

        // ------------------------------------------------------------------ internals

        void OnDamaged(DamageInfo info)
        {
            if (!isActiveAndEnabled)
                return; // remote copies only display; their owner handles the hit
            pendingHit = info;
            hurtPending = true;
        }

        void OnDestroy()
        {
            if (health != null)
            {
                health.Damaged -= OnDamaged;
                health.Died -= OnDied;
            }
        }

        void ApplyRun(float moveX, float dt)
        {
            float target = Mathf.Abs(moveX) > MoveDeadzone ? moveX * settings.maxRunSpeed * MoveMultiplier : 0f;
            bool grounded = motor.IsGrounded;

            float rate;
            if (target == 0f)
            {
                rate = grounded ? settings.groundDeceleration : settings.airDeceleration;
            }
            else
            {
                rate = grounded ? settings.groundAcceleration : settings.airAcceleration;
                bool turning = velocity.x != 0f && Mathf.Sign(target) != Mathf.Sign(velocity.x);
                if (turning)
                    rate *= settings.turnMultiplier;
            }

            velocity.x = Mathf.MoveTowards(velocity.x, target, rate * dt);
        }

        void ApplyGravity(bool jumpHeld, float dt)
        {
            if (IsComboHolding)
            {
                velocity.y = 0f; // held up by an air hit
                return;
            }
            if (motor.IsGrounded && velocity.y <= 0f)
            {
                velocity.y = 0f;
                return;
            }

            float gravity = settings.Gravity;
            if (velocity.y < 0f)
                gravity *= settings.fallGravityMultiplier;
            else if (isJumping && !jumpHeld)
                gravity *= settings.jumpCutGravityMultiplier;

            velocity.y = Mathf.Max(velocity.y - gravity * dt, -settings.maxFallSpeed);
        }

        void OnDied(DamageInfo info)
        {
            if (isActiveAndEnabled)
                deathPending = true;
        }

        /// <summary>Squashes the visuals flat while dead.</summary>
        internal void SetCollapsed(bool collapsed)
        {
            if (visual == null)
                return;
            Vector3 scale = visual.localScale;
            scale.y = collapsed ? visualRestHeight * 0.35f : visualRestHeight;
            visual.localScale = scale;
        }

        void ApplyFacingToVisual()
        {
            if (visual == null)
                return;
            if (modelTurnsItself)
            {
                // The model turns itself, so Visual isn't mirrored any more; the attack hitbox under it still must be.
                Transform hitboxTransform = combat != null && combat.Hitbox != null ? combat.Hitbox.transform : null;
                if (hitboxTransform != null)
                {
                    Vector3 hitboxScale = hitboxTransform.localScale;
                    hitboxScale.x = Mathf.Abs(hitboxScale.x) * Facing;
                    hitboxTransform.localScale = hitboxScale;
                }
                return;
            }
            Vector3 scale = visual.localScale;
            if (turnToFace)
            {
                scale.x = Mathf.Abs(scale.x);
                visual.localRotation = Quaternion.Euler(0f, Facing > 0 ? 0f : 180f, 0f);
            }
            else
                scale.x = Mathf.Abs(scale.x) * Facing;
            visual.localScale = scale;
        }

        void ApplySettingsToMotor()
        {
            if (motor == null || settings == null)
                return;
            motor.MaxSlopeAngle = settings.maxSlopeAngle;
            motor.GroundSnapDistance = settings.groundSnapDistance;
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            if (!Application.isPlaying || stateMachine == null)
                return;
            UnityEditor.Handles.Label(transform.position + Vector3.up * 2.6f, State.ToString());
        }
#endif
    }
}
