using Metroidvania.Combat;
using Metroidvania.Input;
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
    ///  - spike away: press again to call it back. It also comes back by itself after 8 s;
    ///  - in a fight it deals 1 damage and pins an enemy that can be launched for 1 s.
    /// While the spike is away Spark has no light attacks (heavies, Power Surge, dodge and Wall Cling still work).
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
        [Tooltip("Where the spike leaves and returns, from Spark's feet, facing right (the left hand).")]
        [SerializeField] Vector2 handOffset = new(0.35f, 1.1f);
        [SerializeField] AudioClip throwClip;
        [SerializeField] AudioClip stickClip;

        ThrownSpike spike;
        ISpikeSync sync;

        public ThrownSpike Spike => spike;
        public bool SpikeInHand => spike == null || spike.State == ThrownSpike.SpikeState.Held;
        public float Speed => speed;
        public float Range => range;
        public float ReturnSpeed => returnSpeed;
        public float AutoReturnTime => autoReturnTime;

        /// <summary>Spark's hand, where the spike leaves from and flies back to.</summary>
        public Vector3 HandPosition =>
            transform.position + new Vector3((Player != null ? Player.Facing : 1) * handOffset.x, handOffset.y, 0f);

        protected override void Awake()
        {
            base.Awake();
            sync = GetComponent<ISpikeSync>();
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
                Player.LightAttacksBlocked = false;
        }

        void OnDestroy()
        {
            if (spike != null)
                Destroy(spike.gameObject);
        }

        // ------------------------------------------------------------------ ability

        public override void Tick(in PlayerInputFrame input, float dt) => Player.LightAttacksBlocked = !SpikeInHand;

        public override bool WantsActivation(in PlayerInputFrame input)
        {
            if (!input.Ability2Pressed || spike == null || Player.IsDead)
                return false;
            if (spike.State is ThrownSpike.SpikeState.Flying or ThrownSpike.SpikeState.Stuck)
                return true; // call it back
            return spike.State == ThrownSpike.SpikeState.Held
                   && Player.State is PlayerStateId.Idle or PlayerStateId.Run or PlayerStateId.Jump or PlayerStateId.Fall or PlayerStateId.WallCling;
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
            Vector2 origin = HandPosition;
            spike.Throw(origin, dir, speed, range);
            sync?.SendThrow(origin, dir);
            Play(throwClip, 1.15f);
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
