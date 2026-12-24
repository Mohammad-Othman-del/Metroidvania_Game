using Metroidvania.Combat;
using Metroidvania.Input;
using Metroidvania.Player.States;
using Metroidvania.World;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Spark's Cut Through (GDD section 4, full game): hold Ability (Q / RT) while facing a marked bar, grate or chain.
    /// The arc cutter charges for about 0.6 s with Spark standing still, then slices it. Letting go early or dodging
    /// cancels it. Elsewhere, Q is still Power Surge (this ability is offered the press first, but only wants it
    /// next to something cuttable). It never cuts enemy shields or armour: only <see cref="CuttableObject"/>s.
    /// </summary>
    public class CutThroughAbility : AbilityBehaviour
    {
        static readonly Collider[] Overlaps = new Collider[16];

        [Tooltip("Seconds of charging before the cut.")]
        [SerializeField, Min(0.05f)] float chargeTime = 0.6f;
        [Tooltip("How far in front of Spark's body something can be cut, in metres.")]
        [SerializeField, Min(0.2f)] float reach = 1.4f;
        [Tooltip("How high above Spark's feet the cutter reaches (bars and chain anchors up to about head height and a bit).")]
        [SerializeField, Min(0.5f)] float reachHeight = 3f;
        [SerializeField] AudioClip chargeClip;

        CuttableObject target;

        // Next to something cuttable, Q cuts instead of firing Power Surge.
        public override int Priority => 10;

        public override bool WantsActivation(in PlayerInputFrame input) =>
            input.AbilityPressed && Player.CanStartChargedAction && FindTarget() != null;

        public override void Activate(in PlayerInputFrame input)
        {
            target = FindTarget();
            if (target == null || !Player.EnterChargedAction(chargeTime, OnCharged, OnEnded))
            {
                target = null;
                return;
            }
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null && chargeClip != null)
                feedback.PlaySfx(chargeClip, 0.6f, 1.4f);
        }

        void OnCharged()
        {
            if (target != null)
                target.Cut(); // online, a client's cut goes to the host
        }

        void OnEnded(bool completed) => target = null;

        /// <summary>The nearest uncut bar, grate or chain in front of Spark, within reach.</summary>
        CuttableObject FindTarget()
        {
            float radius = TryGetComponent(out CapsuleCollider capsule) ? capsule.radius : 0.35f;
            int facing = Player.Facing;
            Vector3 center = transform.position + new Vector3(facing * (radius + reach * 0.5f), reachHeight * 0.5f, 0f);
            var halfExtents = new Vector3(reach * 0.5f + radius, reachHeight * 0.5f, 1.5f);
            int count = Physics.OverlapBoxNonAlloc(center, halfExtents, Overlaps, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);

            CuttableObject best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                CuttableObject cuttable = CuttableObject.FindIntact(Overlaps[i]);
                if (cuttable == null)
                    continue;
                float distance = Mathf.Abs(cuttable.AimPoint.x - transform.position.x);
                if (distance < bestDistance)
                {
                    best = cuttable;
                    bestDistance = distance;
                }
            }
            return best;
        }
    }
}
