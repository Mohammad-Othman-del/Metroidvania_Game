using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// An enemy's projectile: flies straight and stops at the first wall or player it meets. A dodging player lets it
    /// through. Moves by sweeping a sphere each frame, so it can't tunnel through thin walls (like PowerBolt).
    /// Online the host's shot deals the damage; clients see a show-only copy.
    /// </summary>
    public class EnemyShot : MonoBehaviour
    {
        static readonly RaycastHit[] Hits = new RaycastHit[16];

        [SerializeField, Min(0.02f)] float radius = 0.12f;
        [SerializeField] Color impactColor = new(1f, 0.55f, 0.1f);

        Vector2 direction;
        float speed;
        float rangeLeft;
        int damage;
        float knockback;
        GameObject owner;
        LayerMask walls;
        bool visualOnly;

        /// <param name="showOnly">A copy on the partner's machine: it flies and sparks, but hurts nobody.</param>
        public void Launch(Vector2 dir, float launchSpeed, float range, int hitDamage, float hitKnockback, GameObject shooter,
            LayerMask solidLayers, bool showOnly)
        {
            direction = dir.normalized;
            speed = launchSpeed;
            rangeLeft = range;
            damage = hitDamage;
            knockback = hitKnockback;
            owner = shooter;
            walls = solidLayers;
            visualOnly = showOnly;
        }

        void Update()
        {
            if (Time.deltaTime <= 0f)
                return; // frozen by hit-stop
            float step = Mathf.Min(speed * Time.deltaTime, rangeLeft);
            if (step <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            // The nearest thing that counts. Something it already overlaps (a player right at the muzzle) has distance 0.
            int count = Physics.SphereCastNonAlloc(transform.position, radius, direction, Hits, step,
                walls | CombatLayers.HurtboxMask, QueryTriggerInteraction.Collide);
            int nearest = -1;
            for (int i = 0; i < count; i++)
                if (Counts(Hits[i].collider) && (nearest < 0 || Hits[i].distance < Hits[nearest].distance))
                    nearest = i;
            if (nearest >= 0)
            {
                Impact(Hits[nearest]);
                return;
            }

            transform.position += (Vector3)(direction * step);
            rangeLeft -= step;
        }

        /// <summary>Walls, and players who can be hurt right now (not dodging or down).</summary>
        static bool Counts(Collider c)
        {
            if (c.TryGetComponent(out Hurtbox hurtbox))
                return hurtbox.Team == Team.Players && hurtbox.Owner.CanBeDamaged;
            return !c.isTrigger;
        }

        void Impact(RaycastHit hit)
        {
            if (!visualOnly && hit.collider.TryGetComponent(out Hurtbox hurtbox))
            {
                // Which side the turret is on, like every hitbox: Shield Brace blocks it if Forge faces that side.
                float side = owner != null ? hurtbox.transform.position.x - owner.transform.position.x : direction.x;
                DamageSystem.Apply(hurtbox, new DamageInfo(damage, new Vector2(side >= 0f ? 1f : -1f, 0f), knockback, Team.Enemies, owner, ranged: true));
            }

            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
                feedback.PlayImpact(hit.distance > 0f ? hit.point : transform.position, -direction, impactColor, 6);
            Destroy(gameObject);
        }
    }
}
