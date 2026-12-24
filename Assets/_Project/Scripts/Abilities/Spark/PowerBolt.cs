using Metroidvania.Combat;
using Metroidvania.World;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// The Power Surge projectile: flies straight, and stops at the first thing it meets.
    /// A power node gets powered, an enemy takes damage, a wall gets a spark burst.
    /// Moves by sweeping a small sphere each frame, so it can't tunnel through thin walls.
    /// </summary>
    public class PowerBolt : MonoBehaviour
    {
        const float Radius = 0.18f;
        static readonly RaycastHit[] Hits = new RaycastHit[16];

        Vector3 direction;
        float speed;
        float rangeLeft;
        int damage;
        GameObject owner;
        LayerMask mask;
        Color impactColor;
        bool visualOnly;

        /// <param name="showOnly">A copy shown on the partner's machine: it flies and sparks, but powers and damages nothing.</param>
        public void Launch(Vector2 dir, float launchSpeed, float range, int hitDamage, GameObject shooter, LayerMask hitMask, Color sparkColor,
            bool showOnly = false)
        {
            visualOnly = showOnly;
            direction = new Vector3(dir.x, dir.y, 0f).normalized;
            speed = launchSpeed;
            rangeLeft = range;
            damage = hitDamage;
            owner = shooter;
            mask = hitMask;
            impactColor = sparkColor;
        }

        void Update()
        {
            float step = Mathf.Min(speed * Time.deltaTime, rangeLeft);
            if (step <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            if (TryHit(step, out RaycastHit hit))
            {
                Impact(hit);
                return;
            }

            transform.position += direction * step;
            rangeLeft -= step;
        }

        bool TryHit(float distance, out RaycastHit closest)
        {
            closest = default;
            int count = Physics.SphereCastNonAlloc(transform.position, Radius, direction, Hits, distance, mask, QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = Hits[i];
                if (h.distance <= 0f && h.point == Vector3.zero)
                    continue; // started inside something (e.g. the shooter's own body)
                if (h.collider.transform.root.gameObject == owner)
                    continue;
                if (!Counts(h.collider))
                    continue;
                if (h.distance < best)
                {
                    best = h.distance;
                    closest = h;
                }
            }
            return best < float.MaxValue;
        }

        /// <summary>
        /// Power nodes, enemy hurtboxes and solid walls stop the bolt; other triggers don't. It flies past players,
        /// except Forge with Charged Fists, whose gauntlets it charges.
        /// </summary>
        bool Counts(Collider c)
        {
            if (PowerNode.Find(c) != null)
                return true;
            if (c.TryGetComponent(out Hurtbox hurtbox))
                return hurtbox.Team != Team.Players || ChargeableFists(hurtbox) != null;
            return !c.isTrigger;
        }

        static ChargedFistsAbility ChargeableFists(Hurtbox hurtbox) =>
            hurtbox.OwnerObject != null && hurtbox.OwnerObject.TryGetComponent(out ChargedFistsAbility fists) && fists.CanBeCharged ? fists : null;

        void Impact(RaycastHit hit)
        {
            PowerNode node = visualOnly ? null : PowerNode.Find(hit.collider);
            if (visualOnly)
            {
                // just the sparks below
            }
            else if (node != null)
                node.ReceivePower();
            else if (hit.collider.TryGetComponent(out Hurtbox hurtbox))
            {
                ChargedFistsAbility fists = hurtbox.Team == Team.Players ? ChargeableFists(hurtbox) : null;
                if (fists != null)
                    fists.ReceiveSurge(); // Charged Fists: the partner's gauntlets, never damage
                else
                    DamageSystem.Apply(hurtbox, new DamageInfo(damage, new Vector2(direction.x, 0f), 3f, Team.Players, owner, ranged: true));
            }

            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
                feedback.PlayImpact(hit.point, -direction, impactColor, 8);
            Destroy(gameObject);
        }
    }
}
