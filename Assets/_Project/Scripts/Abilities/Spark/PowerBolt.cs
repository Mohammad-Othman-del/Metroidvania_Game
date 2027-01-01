using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.World;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// The Power Surge projectile: flies straight, and stops at the first thing it meets.
    /// A power node gets powered, an enemy takes damage, a wall gets a spark burst. A piercing bolt (Power Surge phase 3)
    /// goes through enemies, hurting each once, and still stops at walls, nodes and Forge's gauntlets.
    /// Moves by sweeping a sphere each frame, so it can't tunnel through thin walls. Its size follows the phase.
    /// </summary>
    public class PowerBolt : MonoBehaviour
    {
        /// <summary>The prefab's own size: its look is scaled from this to the radius it is launched with.</summary>
        public const float BaseRadius = 0.18f;
        static readonly RaycastHit[] Hits = new RaycastHit[16];

        readonly HashSet<IDamageable> alreadyHit = new();
        float radius = BaseRadius;
        bool pierce;

        Vector3 direction;
        float speed;
        float rangeLeft;
        int damage;
        GameObject owner;
        LayerMask mask;
        Color impactColor;
        bool visualOnly;

        /// <param name="showOnly">A copy shown on the partner's machine: it flies and sparks, but powers and damages nothing.</param>
        /// <param name="boltRadius">How big it is (sweeps and looks), in metres.</param>
        /// <param name="piercing">Goes through enemies instead of stopping at the first one.</param>
        public void Launch(Vector2 dir, float launchSpeed, float range, int hitDamage, GameObject shooter, LayerMask hitMask, Color sparkColor,
            bool showOnly = false, float boltRadius = BaseRadius, bool piercing = false)
        {
            radius = Mathf.Max(0.02f, boltRadius);
            pierce = piercing;
            transform.localScale *= radius / BaseRadius;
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
            if (Time.deltaTime <= 0f)
                return; // frozen by hit-stop: wait, don't count it as the end of the flight
            float step = Mathf.Min(speed * Time.deltaTime, rangeLeft);
            if (step <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            // Everything met this frame, nearest first: a piercing bolt hurts enemies on the way and goes on; anything
            // else that counts stops it there.
            int count = Physics.SphereCastNonAlloc(transform.position, radius, direction, Hits, step, mask, QueryTriggerInteraction.Collide);
            System.Array.Sort(Hits, 0, count, HitDistance.Instance);
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = Hits[i];
                if (h.distance <= 0f && h.point == Vector3.zero)
                    continue; // started inside something (e.g. the shooter's own body)
                if (h.collider.transform.root.gameObject == owner || !Counts(h.collider))
                    continue;
                if (pierce && h.collider.TryGetComponent(out Hurtbox enemy) && enemy.Team != Team.Players)
                {
                    if (enemy.Owner != null && alreadyHit.Add(enemy.Owner))
                        HitEnemy(enemy, h.point);
                    continue;
                }
                Impact(h);
                return;
            }

            transform.position += direction * step;
            rangeLeft -= step;
        }

        void HitEnemy(Hurtbox hurtbox, Vector3 point)
        {
            if (!visualOnly)
                DamageSystem.Apply(hurtbox, new DamageInfo(damage, new Vector2(direction.x, 0f), 3f, Team.Players, owner, ranged: true, stuns: true));
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
                feedback.PlayImpact(point, -direction, impactColor, 8);
        }

        sealed class HitDistance : IComparer<RaycastHit>
        {
            public static readonly HitDistance Instance = new();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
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
                    DamageSystem.Apply(hurtbox, new DamageInfo(damage, new Vector2(direction.x, 0f), 3f, Team.Players, owner, ranged: true, stuns: true));
            }

            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
                feedback.PlayImpact(hit.point, -direction, impactColor, 8);
            Destroy(gameObject);
        }
    }
}
