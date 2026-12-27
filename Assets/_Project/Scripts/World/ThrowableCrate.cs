using System;
using System.Collections.Generic;
using Metroidvania.Abilities;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A heavy crate that Forge's Heavy Throw lifts, throws and sets down. Players can stand on it,
    /// which is how Forge reaches ledges above his jump. While carried, the crate itself is hidden and
    /// Forge shows a crate over his head (see <see cref="HeavyThrowAbility"/>), so it moves with him on
    /// every screen with no delay.
    /// Online, the host owns it: it runs the physics and a NetworkTransform shows the result. A client's
    /// Forge asks the host to pick up, throw or drop, like any other <see cref="INetworkedGate"/>.
    /// The pivot is the bottom centre.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DisallowMultipleComponent]
    public class ThrowableCrate : MonoBehaviour, INetworkedGate
    {
        // Network actions (a client's Forge asks the host for these).
        const int ActionPickUp = 0, ActionThrowRight = 1, ActionThrowLeft = 2, ActionDropRight = 3, ActionDropLeft = 4;
        const int StateFree = 0, StateCarried = 1;
        const float HostReachSlack = 1.5f; // the host sees a client's Forge slightly late, so it allows more reach

        [Tooltip("Crate size in metres. Keep it in step with the collider and the visual.")]
        [SerializeField] Vector3 size = new(1.1f, 1.1f, 1.4f);
        [Tooltip("Velocity of a throw, for a throw to the right (x is mirrored for the left).")]
        [SerializeField] Vector2 throwVelocity = new(8f, 9f);
        [Tooltip("Gravity in m/s². Stronger than real gravity so it matches the characters' snappy jumps.")]
        [SerializeField, Min(0f)] float gravity = 30f;
        [Tooltip("Falling below this height puts the crate back where it started.")]
        [SerializeField] float respawnBelowY = -10f;
        [SerializeField] AudioClip throwClip;
        [SerializeField] AudioClip landClip;

        static readonly List<ThrowableCrate> all = new();

        Rigidbody body;
        Collider[] colliders;
        Renderer[] renderers;
        AudioSource audioSource;
        Vector3 home;
        bool carried;
        bool airborne;

        /// <summary>The crate being carried right now, or null. Only Forge carries, so there is at most one.</summary>
        public static ThrowableCrate Held { get; private set; }

        public static IReadOnlyList<ThrowableCrate> All => all;

        public Vector3 Size => size;
        public bool IsCarried => carried;

        public event Action NetworkStateChanged;
        public int NetworkState => carried ? StateCarried : StateFree;
        public double NetworkTime => 0d;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.useGravity = false; // our own gravity, in FixedUpdate
            body.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            colliders = GetComponentsInChildren<Collider>(true);
            renderers = GetComponentsInChildren<Renderer>(true);
            audioSource = GetComponent<AudioSource>();
            home = transform.position;
        }

        void OnEnable() => all.Add(this);

        void OnDisable()
        {
            all.Remove(this);
            if (Held == this)
                Held = null;
        }

        // ------------------------------------------------------------------ requests (from Forge's machine)

        /// <summary>Forge's Interact next to the crate: lift it.</summary>
        public void RequestPickUp()
        {
            if (!GateNetwork.TryForward(this, ActionPickUp))
                PickUp();
        }

        /// <summary>Interact while carrying: throw it the way Forge faces, or (drop) set it down in front.</summary>
        public void RequestRelease(int facing, bool drop)
        {
            int action = drop ? (facing > 0 ? ActionDropRight : ActionDropLeft) : (facing > 0 ? ActionThrowRight : ActionThrowLeft);
            if (!GateNetwork.TryForward(this, action))
                Release(facing > 0 ? 1 : -1, drop);
        }

        public void PerformNetworkAction(int action)
        {
            switch (action)
            {
                case ActionPickUp: PickUp(); break;
                case ActionThrowRight: Release(1, false); break;
                case ActionThrowLeft: Release(-1, false); break;
                case ActionDropRight: Release(1, true); break;
                case ActionDropLeft: Release(-1, true); break;
            }
        }

        public void ApplyNetworkState(int state, double time) => SetCarried(state == StateCarried); // clients: show only

        // ------------------------------------------------------------------ the host's (or offline) logic

        void PickUp()
        {
            HeavyThrowAbility carrier = HeavyThrowAbility.Active;
            if (carried || Held != null || carrier == null || !carrier.CanReach(this, HostReachSlack))
                return;

            body.linearVelocity = Vector3.zero;
            body.isKinematic = true;
            SetCarried(true);
            NetworkStateChanged?.Invoke();
        }

        void Release(int facing, bool drop)
        {
            HeavyThrowAbility carrier = HeavyThrowAbility.Active;
            if (!carried)
                return;
            if (carrier == null)
            {
                PlaceAndFree(transform.position, Vector2.zero); // the carrier vanished: just let go here
                return;
            }

            // Drops go right in front (or behind, if a wall is in the way); throws leave his hands
            // in front of his head, or from overhead if there is no room.
            // If there is no room anywhere, he keeps holding it.
            Vector3 overhead = carrier.HoldPosition(this);
            Vector3 inFront = carrier.BesidePosition(this, facing);
            Vector3 behind = carrier.BesidePosition(this, -facing);
            Vector3? spot = drop ? FirstFree(inFront, behind, overhead) : FirstFree(carrier.ThrowPosition(facing), overhead, inFront);
            if (spot == null)
                return;

            PlaceAndFree(spot.Value, drop ? Vector2.zero : new Vector2(throwVelocity.x * facing, throwVelocity.y));
        }

        void PlaceAndFree(Vector3 position, Vector2 velocity)
        {
            position.z = 0f;
            transform.position = position;
            body.position = position;
            body.isKinematic = false;
            body.linearVelocity = velocity;
            airborne = true;
            SetCarried(false);
            NetworkStateChanged?.Invoke();
        }

        void FixedUpdate()
        {
            if (!DamageSystem.IsAuthority)
                return; // online clients only show the host's crate

            if (carried)
            {
                // Hidden while carried, but kept over the carrier so it reappears in the right place.
                HeavyThrowAbility carrier = HeavyThrowAbility.Active;
                if (carrier == null || !carrier.isActiveAndEnabled)
                    PlaceAndFree(transform.position, Vector2.zero);
                else
                    body.MovePosition(carrier.HoldPosition(this));
                return;
            }

            if (!body.isKinematic)
                body.linearVelocity += Vector3.down * (gravity * Time.fixedDeltaTime);

            if (transform.position.y < respawnBelowY)
            {
                body.linearVelocity = Vector3.zero;
                transform.position = home;
                body.position = home;
                NetworkStateChanged?.Invoke();
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (airborne && collision.relativeVelocity.magnitude > 3f) // host or offline: clients don't simulate it
                Play(landClip);
            airborne = false;
        }

        void SetCarried(bool value)
        {
            if (carried && !value)
                Play(throwClip); // let go: on every screen, since clients run this from the synced state
            carried = value;
            if (value)
                Held = this;
            else if (Held == this)
                Held = null;

            foreach (Collider c in colliders)
                c.enabled = !value;
            foreach (Renderer r in renderers)
                r.enabled = !value;
        }

        Vector3? FirstFree(params Vector3[] spots)
        {
            foreach (Vector3 spot in spots)
                if (IsFree(spot))
                    return spot;
            return null;
        }

        /// <summary>Is there room for the crate with its bottom centre here? Characters don't count.</summary>
        bool IsFree(Vector3 bottomCentre)
        {
            Vector3 centre = bottomCentre + Vector3.up * (size.y * 0.5f);
            int mask = ~((1 << 8) | (1 << CombatLayers.Hurtbox) | (1 << 10)); // ignore players, hurtboxes, enemies
            return !Physics.CheckBox(centre, size * 0.48f, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
        }

        void Play(AudioClip clip)
        {
            if (clip == null)
                return;
            if (audioSource != null)
                audioSource.PlayOneShot(clip);
            else
                AudioSource.PlayClipAtPoint(clip, transform.position);
        }
    }
}
