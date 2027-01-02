using Metroidvania.Combat;
using Metroidvania.Input;
using Metroidvania.Player;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Lets the network layer keep the thrown spike in step without the ability knowing about Netcode
    /// (NetworkSpikeThrow implements it). The host owns the spike online.
    /// </summary>
    public interface ISpikeSync
    {
        void SendThrow(Vector2 origin, Vector2 direction);
        void SendRecall();
    }

    /// <summary>
    /// Spark's Spike Throw (GDD section 4, full game). On the Ability 2 button (R / RB):
    ///  - spike in hand: throw it straight ahead (hold up to throw it diagonally upward), up to 8 m. It sticks
    ///    only in soft metal panels, where either player can stand on it; off anything else it comes back;
    ///  - spike away: press again, or press Attack, to call it back. It also comes back by itself after 8 s;
    ///  - in a fight it deals 1 damage and pins an enemy that can be launched for 1 s.
    /// While the spike is away Spark has no attacks (Power Surge, dodge and Wall Cling still work), so Attack calls it back.
    /// Cut Through needs it in his hand too.
    /// With his animated model the throw plays SpikeThrow on the ground or SpikeThrow_Air in the air (the sword leaves his
    /// hand 0.38 s in; moving or jumping can end it from 0.48 s; a dodge before the release keeps it), and he plays the
    /// catch as it comes back while he stands still or is in the air. From a wall the throw is instant.
    /// </summary>
    public class SpikeThrowAbility : AbilityBehaviour
    {
        [Tooltip("The spike object (Prefabs/Abilities/ThrownSpike). One is made for each Spark.")]
        [SerializeField] ThrownSpike spikePrefab;
        [SerializeField, Min(1f)] float speed = 22f;
        [Tooltip("Furthest it flies, in metres.")]
        [SerializeField, Min(1f)] float range = 8f;
        [SerializeField, Min(1f)] float returnSpeed = 28f;
        [Tooltip("A stuck spike comes back by itself after this many seconds.")]
        [SerializeField, Min(0.5f)] float autoReturnTime = 8f;
        [SerializeField, Min(1)] int damage = 1;
        [SerializeField, Min(0f)] float knockback = 3f;
        [Tooltip("Seconds an enemy that can be launched stays pinned. Others only take the damage.")]
        [SerializeField, Min(0f)] float pinTime = 1f;
        [Tooltip("Where the sword leaves his hand, from Spark's feet, facing right: on the ground, and in the air.")]
        [SerializeField] Vector2 throwFrom = new(0.77f, 1.76f);
        [SerializeField] Vector2 airThrowFrom = new(0.76f, 1.64f);
        [Tooltip("Where it comes back to: on the ground, and in the air.")]
        [SerializeField] Vector2 catchAt = new(0.94f, 1.49f);
        [SerializeField] Vector2 airCatchAt = new(0.93f, 1.67f);
        [SerializeField] AudioClip throwClip;
        [SerializeField] AudioClip stickClip;

        [Header("Spark's clips")]
        [Tooltip("Seconds the throw lasts: SpikeThrow on the ground, SpikeThrow_Air in the air.")]
        [SerializeField, Min(0f)] float throwTime = 1.0f;
        [SerializeField, Min(0f)] float airThrowTime = 0.85f;
        [Tooltip("Seconds in when the sword leaves his hand.")]
        [SerializeField, Min(0f)] float releaseAt = 0.38f;
        [Tooltip("From this many seconds in, moving or jumping ends the throw early.")]
        [SerializeField, Min(0f)] float cancelFrom = 0.48f;
        [Tooltip("He starts the catch clip when the returning spike is this many seconds from his hand (it is in his hand 0.25 s into the clip).")]
        [SerializeField, Min(0f)] float catchLead = 0.25f;

        ThrownSpike spike;
        ISpikeSync sync;
        SparkAnimator model;
        Vector2 pendingDirection;

        public ThrownSpike Spike => spike;
        public bool SpikeInHand => spike == null || spike.State == ThrownSpike.SpikeState.Held;
        public float Speed => speed;
        public float Range => range;
        public float ReturnSpeed => returnSpeed;
        public float AutoReturnTime => autoReturnTime;

        /// <summary>Spark's hand, where the sword flies back to (on the ground or in the air).</summary>
        public Vector3 HandPosition => Offset(Grounded ? catchAt : airCatchAt);

        /// <summary>Where the sword leaves his hand when he throws it now.</summary>
        public Vector3 ThrowPosition => Offset(Grounded ? throwFrom : airThrowFrom);

        bool Grounded => Player == null || Player.IsGrounded || Player.ObservedState is PlayerStateId.Idle or PlayerStateId.Run;

        Vector3 Offset(Vector2 offset) => transform.position + new Vector3((Player != null ? Player.Facing : 1) * offset.x, offset.y, 0f);

        protected override void Awake()
        {
            base.Awake();
            sync = GetComponent<ISpikeSync>();
            model = GetComponentInChildren<SparkAnimator>(true);
            if (spikePrefab != null)
            {
                spike = Instantiate(spikePrefab);
                spike.name = $"{name} Spike";
                spike.Init(this);
            }
            else
                Debug.LogWarning($"SpikeThrowAbility on '{name}' has no spike prefab: run Abilities > Setup Spike Throw.", this);
        }

        void OnDisable()
        {
            if (spike != null)
                spike.SnapToHand(); // Spark switched out or despawned: the spike comes with him
            if (Player != null)
                Player.AttacksBlocked = false;
        }

        void OnDestroy()
        {
            if (spike != null)
                Destroy(spike.gameObject);
        }

        // ------------------------------------------------------------------ ability

        public override void Tick(in PlayerInputFrame input, float dt) => Player.AttacksBlocked = !SpikeInHand;

        public override bool WantsActivation(in PlayerInputFrame input)
        {
            if (spike == null || Player.IsDead)
                return false;
            if (spike.State is ThrownSpike.SpikeState.Flying or ThrownSpike.SpikeState.Stuck)
                return input.Ability2Pressed || input.AttackPressed; // call it back (no sword, no attack: Attack does it too)
            if (!input.Ability2Pressed)
                return false;
            return spike.State == ThrownSpike.SpikeState.Held
                   && (Player.CanStartCast(allowAir: true) || Player.State == PlayerStateId.WallCling);
        }

        public override void Activate(in PlayerInputFrame input)
        {
            if (spike.State != ThrownSpike.SpikeState.Held)
            {
                spike.Recall();
                sync?.SendRecall();
                return;
            }

            Vector2 dir = input.UpHeld ? new Vector2(Player.Facing, 1f).normalized : new Vector2(Player.Facing, 0f);
            if (model != null && Player.State != PlayerStateId.WallCling)
            {
                // The clip: the spike leaves his hand at the release moment.
                pendingDirection = dir;
                if (Player.EnterCast(Player.IsGrounded ? throwTime : airThrowTime, releaseAt, cancelFrom, ReleaseSpike, allowAir: true))
                {
                    model.ThrowSpike(Player.Facing);
                    return;
                }
            }
            ThrowNow(dir);
        }

        void ReleaseSpike() => ThrowNow(pendingDirection);

        void ThrowNow(Vector2 dir)
        {
            if (spike == null || spike.State != ThrownSpike.SpikeState.Held)
                return;
            Vector2 origin = ThrowPosition;
            spike.Throw(origin, dir, speed, range);
            sync?.SendThrow(origin, dir);
            Play(throwClip, 1.15f);
        }

        /// <summary>Partner's machine: show the throw clip (a recall needs nothing here; the host's spike flies back).</summary>
        public override void ActivateRemote()
        {
            if (model != null && spike != null && spike.State == ThrownSpike.SpikeState.Held
                && Player.ObservedState != PlayerStateId.WallCling)
                model.ThrowSpike(Player.Facing);
        }

        // Every machine: the spike in his hand follows the real spike, and he catches it as it comes back.
        void LateUpdate()
        {
            if (model == null || spike == null || Player == null)
                return;
            bool inHand = SpikeInHand;
            string clip = model.Clip;
            bool clipDecides = model.IsAttacking && (clip == "SpikeThrow" || clip == "SpikeCatch");
            if (!clipDecides && model.HasSpike != inHand)
                model.SetSpike(inHand);

            // Standing still or in the air (the model picks the clip); not while running, where the catch would plant him.
            if (spike.State == ThrownSpike.SpikeState.Returning && !model.HasSpike
                && Player.ObservedState is PlayerStateId.Idle or PlayerStateId.Jump or PlayerStateId.Fall)
            {
                float secondsLeft = Vector3.Distance(spike.transform.position, HandPosition) / returnSpeed;
                if (secondsLeft <= catchLead)
                    model.CatchSpike(Player.Facing);
            }
        }

        // ------------------------------------------------------------------ called by the spike

        /// <summary>The flying spike hit an enemy. Damage (and the pin) are decided where Spark is controlled.</summary>
        internal void OnSpikeHitEnemy(Hurtbox target, Vector3 flightDirection)
        {
            if (!DamageSystem.SimulatesHitsFor(gameObject))
                return; // online: only the thrower's machine detects its hits; the host checks them
            var info = new DamageInfo(damage, new Vector2(flightDirection.x >= 0f ? 1f : -1f, 0f), knockback, Team.Players, gameObject,
                ranged: true);
            if (!DamageSystem.Apply(target, info))
                return;
            AirborneBody body = target.OwnerObject != null ? target.OwnerObject.GetComponent<AirborneBody>() : null;
            if (body != null && pinTime > 0f)
                body.Pin(pinTime, gameObject);
        }

        internal void OnSpikeStuck() => Play(stickClip, 1.3f);

        /// <summary>
        /// Online: show the host's spike. Called every frame on machines that aren't the host (on the thrower's own
        /// machine only once its latest throw or recall has had time to reach the host).
        /// </summary>
        public void ApplyHostState(ThrownSpike.SpikeState host, Vector4 flight, Vector3 stuck, byte hostThrow, ref byte shownThrow)
        {
            if (spike == null)
                return;
            switch (host)
            {
                case ThrownSpike.SpikeState.Held:
                    if (spike.State is ThrownSpike.SpikeState.Flying or ThrownSpike.SpikeState.Stuck)
                        spike.SnapToHand();
                    break;

                case ThrownSpike.SpikeState.Flying:
                    if (hostThrow != shownThrow)
                    {
                        shownThrow = hostThrow;
                        spike.Throw(new Vector2(flight.x, flight.y), new Vector2(flight.z, flight.w), speed, range);
                    }
                    break;

                case ThrownSpike.SpikeState.Stuck:
                    var point = new Vector2(stuck.x, stuck.y);
                    if (spike.State != ThrownSpike.SpikeState.Stuck || (spike.StuckPoint - point).sqrMagnitude > 0.0025f)
                        spike.StickAt(point, stuck.z);
                    shownThrow = hostThrow;
                    break;

                case ThrownSpike.SpikeState.Returning:
                    if (spike.State is ThrownSpike.SpikeState.Flying or ThrownSpike.SpikeState.Stuck)
                        spike.Recall();
                    break;
            }
        }

        static void Play(AudioClip clip, float pitch)
        {
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null && clip != null)
                feedback.PlaySfx(clip, 0.7f, pitch);
        }
    }
}
