using System.Collections.Generic;
using Metroidvania.Input;
using Metroidvania.Player;
using Metroidvania.Player.States;
using Metroidvania.World;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Forge's Heavy Throw (GDD section 4), on the Interact button:
    ///  - next to a crate: lift it over his head (slower, and no attacking, bracing or slamming while carrying);
    ///  - carrying: throw it in an arc the way he faces; hold Down to set it down in front instead;
    ///  - next to his partner (or with them standing on his head): launch them high into the air.
    /// The crate's state lives on the crate (<see cref="ThrowableCrate"/>, host-owned online); this
    /// component asks it to change and shows the crate over Forge's head on every screen.
    /// </summary>
    public class HeavyThrowAbility : AbilityBehaviour
    {
        const float DropInputY = -0.5f;
        const float RetryTime = 0.3f; // online, a request takes a moment to come back; don't resend every step

        [Tooltip("Run speed while carrying, as a share of normal.")]
        [SerializeField, Range(0.2f, 1f)] float carrySpeed = 0.7f;
        [Tooltip("How far past Forge's body a crate can be and still be lifted (metres).")]
        [SerializeField, Min(0.1f)] float reach = 0.6f;
        [Tooltip("How high a launch sends the partner (metres, feet height).")]
        [SerializeField, Min(1f)] float launchHeight = 7f;
        [Tooltip("The crate shown over Forge's head while carrying. No collider.")]
        [SerializeField] GameObject heldVisual;

        static readonly List<HeavyThrowAbility> instances = new();

        float bodyHeight = 2f;
        float bodyRadius = 0.5f;
        float lastRequestTime = -10f;

        /// <summary>The character that can carry on this machine (Forge), or null if none is active.</summary>
        public static HeavyThrowAbility Active
        {
            get
            {
                foreach (HeavyThrowAbility instance in instances)
                    if (instance.isActiveAndEnabled)
                        return instance;
                return null;
            }
        }

        static bool Carrying => ThrowableCrate.Held != null;

        protected override void Awake()
        {
            base.Awake();
            if (TryGetComponent(out CapsuleCollider capsule))
            {
                bodyHeight = capsule.height;
                bodyRadius = capsule.radius;
            }
        }

        void OnEnable() => instances.Add(this);

        void OnDisable()
        {
            instances.Remove(this);
            if (Player != null)
            {
                Player.HandsBusy = false;
                Player.MoveMultiplier = 1f;
            }
            if (heldVisual != null)
                heldVisual.SetActive(false);
        }

        // ------------------------------------------------------------------ ability

        public override void Tick(in PlayerInputFrame input, float dt)
        {
            bool carrying = Carrying;
            Player.HandsBusy = carrying;
            Player.MoveMultiplier = carrying ? carrySpeed : 1f;

            // Going down drops what he holds.
            if (carrying && Player.IsDead && Time.time - lastRequestTime > RetryTime)
            {
                lastRequestTime = Time.time;
                ThrowableCrate.Held.RequestRelease(Player.Facing, drop: true);
            }
        }

        public override bool WantsActivation(in PlayerInputFrame input)
        {
            if (!input.InteractPressed || Player.IsDead)
                return false;
            if (Carrying)
                return Player.State is PlayerStateId.Idle or PlayerStateId.Run or PlayerStateId.Jump or PlayerStateId.Fall;
            if (!Player.IsGrounded || Player.State is not (PlayerStateId.Idle or PlayerStateId.Run))
                return false;
            return FindCrate() != null || FindPartner() != null;
        }

        public override void Activate(in PlayerInputFrame input)
        {
            lastRequestTime = Time.time;
            if (Carrying)
            {
                ThrowableCrate.Held.RequestRelease(Player.Facing, drop: input.Move.y < DropInputY);
                return;
            }

            ThrowableCrate crate = FindCrate();
            if (crate != null)
            {
                crate.RequestPickUp();
                return;
            }

            PlayerController partner = FindPartner();
            if (partner != null)
                partner.RequestLaunch(launchHeight);
        }

        void LateUpdate()
        {
            if (heldVisual != null)
            {
                bool show = Carrying && Active == this;
                if (heldVisual.activeSelf != show)
                    heldVisual.SetActive(show);
            }
        }

        // ------------------------------------------------------------------ queries (also used by the crate)

        /// <summary>
        /// Can Forge lift this crate from where he stands? On his own machine it must be in front of him;
        /// the host (which sees a client's Forge slightly late) passes some slack and ignores facing.
        /// </summary>
        public bool CanReach(ThrowableCrate crate, float slack)
        {
            Vector3 offset = crate.transform.position - transform.position;
            if (Mathf.Abs(offset.y) > 0.8f + slack)
                return false; // not on the same floor (e.g. he is standing on it)
            if (slack <= 0f && offset.x * Player.Facing < 0f)
                return false;
            float gap = Mathf.Abs(offset.x) - crate.Size.x * 0.5f - bodyRadius;
            return gap < reach + slack;
        }

        /// <summary>Where a carried crate's bottom centre is: just over Forge's head.</summary>
        public Vector3 HoldPosition(ThrowableCrate crate) => transform.position + Vector3.up * (bodyHeight + 0.1f);

        /// <summary>Where a set-down crate's bottom centre goes: on the floor, just touching Forge on that side.</summary>
        public Vector3 BesidePosition(ThrowableCrate crate, int side) =>
            transform.position + new Vector3(side * (bodyRadius + 0.05f + crate.Size.x * 0.5f), 0.05f, 0f);

        ThrowableCrate FindCrate()
        {
            ThrowableCrate best = null;
            float bestDistance = float.MaxValue;
            foreach (ThrowableCrate crate in ThrowableCrate.All)
            {
                if (crate.IsCarried || !CanReach(crate, 0f))
                    continue;
                float distance = Mathf.Abs(crate.transform.position.x - transform.position.x);
                if (distance < bestDistance)
                {
                    best = crate;
                    bestDistance = distance;
                }
            }
            return best;
        }

        /// <summary>Another character right beside Forge, or standing on his head.</summary>
        PlayerController FindPartner()
        {
            foreach (PlayerController other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            {
                if (other == Player || other.ObservedState == PlayerStateId.Dead)
                    continue;
                Vector3 offset = other.transform.position - transform.position;
                if (Mathf.Abs(offset.x) < 1.6f && offset.y > -0.8f && offset.y < bodyHeight + 0.5f)
                    return other;
            }
            return null;
        }
    }
}
