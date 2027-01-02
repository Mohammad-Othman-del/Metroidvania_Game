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
    /// component asks it to change and shows the crate in Forge's hands on every screen.
    /// Lifting, throwing and launching take the time of their clips (Forge_timing_table.md): he is planted, the crate or the
    /// partner goes at a set moment, and a dodge before that cancels the move.
    /// </summary>
    [DefaultExecutionOrder(50)] // the carried crate follows the hands after the model has posed them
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

        [Header("Timing (Forge's clips)")]
        [Tooltip("Lifting: seconds until he has hold of the crate, and until it is over his head and he can walk.")]
        [SerializeField, Min(0f)] float grabAt = 0.42f;
        [SerializeField, Min(0f)] float liftTime = 1.4f;
        [Tooltip("Throwing: seconds until the crate leaves his hands, and until he can act again.")]
        [SerializeField, Min(0f)] float throwAt = 0.6f;
        [SerializeField, Min(0f)] float throwTime = 1f;
        [Tooltip("Throwing in the air: how much faster, so it leaves his hands before he lands.")]
        [SerializeField, Min(1f)] float airThrowSpeed = 3f;
        [Tooltip("Launching the partner: seconds until they leave his palms, and until he can act again.")]
        [SerializeField, Min(0f)] float launchAt = 1.12f;
        [SerializeField, Min(0f)] float launchTime = 1.5f;

        // Moments the partner's machine is told about.
        const byte EventLift = 1, EventThrow = 2, EventAirThrow = 3, EventLaunch = 4;
        const float ThrowClipLength = 1.47f;
        const float CrateToHandsTime = 0.15f; // the crate slides from the floor into his hands over this long

        static readonly List<HeavyThrowAbility> instances = new();

        float bodyHeight = 2f;
        float bodyRadius = 0.5f;
        float lastRequestTime = -10f;
        ForgeAnimator model;
        ThrowableCrate lifting;
        Vector3 liftedFrom;
        float heldSince;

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

        /// <summary>This Forge has a crate in his hands (true on every machine).</summary>
        public bool IsCarrying => Carrying && Active == this;

        protected override void Awake()
        {
            base.Awake();
            model = GetComponentInChildren<ForgeAnimator>(true);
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
            if (!Player.IsGrounded || !Player.CanStartCast(allowAir: false)) // standing, running, or cutting an attack short
                return false;
            return FindCrate() != null || FindPartner() != null;
        }

        public override void Activate(in PlayerInputFrame input)
        {
            if (Carrying)
            {
                if (input.Move.y < DropInputY)
                {
                    lastRequestTime = Time.time;
                    ThrowableCrate.Held.RequestRelease(Player.Facing, drop: true); // set down: at once
                    return;
                }
                bool air = !Player.IsGrounded;
                float speed = air ? airThrowSpeed : 1f;
                if (Player.EnterCast(throwTime / speed, throwAt / speed, throwTime / speed, ThrowNow, allowAir: true))
                    Announce(air ? EventAirThrow : EventThrow);
                return;
            }

            if (FindCrate() != null)
            {
                if (Player.EnterCast(liftTime, grabAt, liftTime, LiftNow, allowAir: false))
                    Announce(EventLift);
                return;
            }

            if (Player.EnterCast(launchTime, launchAt, launchTime, LaunchNow, allowAir: false))
                Announce(EventLaunch);
        }

        void Announce(byte move)
        {
            Show(move);
            SendRemoteEvent(move);
        }

        /// <summary>Partner's machine: the same clip there. What happens to the crate or the partner arrives on its own.</summary>
        public override void OnRemoteEvent(byte code) => Show(code);

        void Show(byte move)
        {
            if (move == EventLift)
            {
                lifting = FindCrate();
                if (lifting != null)
                    liftedFrom = lifting.transform.position;
            }
            if (model == null)
                return;
            int facing = Player.Facing;
            switch (move)
            {
                case EventLift: model.LiftLoad(facing); break;
                case EventThrow:
                    if (!model.ThrowLoad(facing))
                        model.PlayMove("HeavyThrow_Throw", facing);
                    break;
                case EventAirThrow: model.PlayAttack("HeavyThrow_Throw", ThrowClipLength / airThrowSpeed, facing); break;
                case EventLaunch: model.LaunchPartner(facing); break;
            }
        }

        // The moments themselves, on Forge's own machine.

        void LiftNow()
        {
            lastRequestTime = Time.time;
            if (lifting != null && !lifting.IsCarried && !Carrying)
                lifting.RequestPickUp();
        }

        void ThrowNow()
        {
            lastRequestTime = Time.time;
            if (Carrying)
                ThrowableCrate.Held.RequestRelease(Player.Facing, drop: false);
        }

        void LaunchNow()
        {
            PlayerController partner = FindPartner(); // they may have walked away meanwhile
            if (partner != null)
                partner.RequestLaunch(launchHeight);
        }

        void LateUpdate()
        {
            if (heldVisual != null)
            {
                bool show = IsCarrying;
                if (heldVisual.activeSelf != show)
                {
                    heldVisual.SetActive(show);
                    heldSince = Time.time;
                }
                if (show && model != null)
                    PlaceInHands(ThrowableCrate.Held);
            }
        }

        /// <summary>Puts the shown crate (its pivot is its centre) between his palms: gripped at its middle low down, resting on them overhead.</summary>
        void PlaceInHands(ThrowableCrate crate)
        {
            float half = crate.Size.y * 0.5f;
            Vector3 hands = model.LoadPoint;
            float handHeight = hands.y - transform.position.y;
            Vector3 centre = hands + Vector3.up * (half * Mathf.InverseLerp(0.6f, 2f, handHeight));
            centre.y = Mathf.Max(centre.y, transform.position.y + half); // never through the floor
            centre.z = 0f;
            float t = (Time.time - heldSince) / CrateToHandsTime;
            if (t < 1f && lifting == crate)
                centre = Vector3.Lerp(liftedFrom + Vector3.up * half, centre, t);
            heldVisual.transform.position = centre;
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

        /// <summary>Where a thrown crate's bottom centre leaves his hands: in front of his head.</summary>
        public Vector3 ThrowPosition(int side) => transform.position + new Vector3(side * 1.05f, 2.1f, 0f);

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
