using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.Input;
using Metroidvania.World;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Forge's Ground Slam (GDD section 4): press Ability in the air to dive straight down. The landing
    /// sends out a shockwave that hits enemies on both sides and breaks cracked floors (anything with
    /// an <see cref="ISlamTarget"/>) under and around Forge. On the ground, Forge's Ability is Shield Brace.
    /// </summary>
    public class GroundSlamAbility : AbilityBehaviour
    {
        [Header("Dive")]
        [Tooltip("Seconds Forge hangs in the air before diving.")]
        [SerializeField, Min(0f)] float windup = 0.12f;
        [SerializeField, Min(1f)] float plungeSpeed = 30f;
        [Tooltip("Seconds planted after landing before Forge can move again.")]
        [SerializeField, Min(0f)] float recovery = 0.3f;
        [Tooltip("Seconds between touching down and the impact: the fists reach the floor a moment after the feet.")]
        [SerializeField, Min(0f)] float impactDelay = 0.05f;

        [Header("Impact")]
        [Tooltip("Hitbox around Forge's feet, switched on at the moment of impact.")]
        [SerializeField] Hitbox shockwave;
        [SerializeField, Min(1)] int damage = 2;
        [SerializeField, Min(0f)] float knockback = 10f;
        [SerializeField, Min(0.01f)] float shockwaveTime = 0.1f;
        [Tooltip("Area under and around the feet searched for cracked floors and plates (width, height).")]
        [SerializeField] Vector2 targetArea = new(2.4f, 0.8f);
        [SerializeField] LayerMask targetLayers;

        [Header("Feel")]
        [SerializeField] AudioClip impactClip;
        [SerializeField, Min(0f)] float impactShake = 0.45f;
        [SerializeField, Min(0f)] float impactHitStop = 0.06f;
        [SerializeField] Color dustColor = new(0.8f, 0.75f, 0.65f);

        readonly Collider[] overlaps = new Collider[16];
        readonly HashSet<ISlamTarget> slammed = new();

        void Reset()
        {
            targetLayers = LayerMask.GetMask("Default", "Ground");
        }

        void OnEnable()
        {
            if (Player != null)
                Player.SlamImpact += OnImpact;
        }

        void OnDisable()
        {
            if (Player != null)
                Player.SlamImpact -= OnImpact;
        }

        public override bool WantsActivation(in PlayerInputFrame input) => input.AbilityPressed && Player.CanStartSlam;

        public override void Activate(in PlayerInputFrame input) => Player.EnterSlam(windup, plungeSpeed, recovery, impactDelay);

        void OnImpact()
        {
            if (shockwave != null)
                shockwave.ActivateGuardBreak(shockwaveTime, damage, knockback); // also breaks an Enforcer's guard

            BreakTargets();

            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
            {
                feedback.PauseBody(gameObject, impactHitStop); // Forge lands heavily; the enemies hit pause with their own hits
                feedback.ShakeCamera(impactShake);
                feedback.PlayImpact(transform.position + Vector3.up * 0.1f, Vector2.up, dustColor, 18);
                feedback.PlaySfx(impactClip, 1f, 0.75f);
            }
        }

        /// <summary>Tells every slam target under and around the feet that it was slammed.</summary>
        void BreakTargets()
        {
            Vector3 centre = transform.position + Vector3.down * (targetArea.y * 0.25f);
            Vector3 halfExtents = new Vector3(targetArea.x * 0.5f, targetArea.y * 0.5f, 2f);
            int count = Physics.OverlapBoxNonAlloc(centre, halfExtents, overlaps, Quaternion.identity, targetLayers, QueryTriggerInteraction.Collide);

            slammed.Clear();
            for (int i = 0; i < count; i++)
            {
                ISlamTarget target = overlaps[i].GetComponentInParent<ISlamTarget>();
                if (target != null && slammed.Add(target))
                    target.OnSlammed(gameObject);
            }
        }
    }
}
