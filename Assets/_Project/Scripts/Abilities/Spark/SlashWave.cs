using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.World;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// The wave Spark's sword sends out with Cut Through: flies straight along the ground, damages every enemy it passes
    /// through (each once), cuts the bars, grates and chains it touches and keeps going, and stops at walls.
    /// Moves by sweeping a tall thin box each frame, so it can't skip past anything.
    /// On the partner's machine it is a visual-only copy: it flies and sparks, but damages and cuts nothing.
    /// </summary>
    public class SlashWave : MonoBehaviour
    {
        static readonly RaycastHit[] Hits = new RaycastHit[24];

        [Tooltip("What it meets: walls (Default, Ground), hurtboxes, and cuttable objects (their sensors are triggers).")]
        [SerializeField] LayerMask hitLayers;
        [Tooltip("Height of the prefab's look at scale 1, in metres: it is stretched to the wave's height.")]
        [SerializeField, Min(0.1f)] float visualHeight = 1.9f;

        readonly HashSet<IDamageable> alreadyHit = new();
        Vector3 direction;
        Vector3 halfExtents;
        float speed;
        float rangeLeft;
        int damage;
        float knockback;
        GameObject owner;
        bool visualOnly;

        /// <param name="height">Height of the wave in metres (it is centred on its starting point).</param>
        /// <param name="showOnly">A copy on the partner's machine: it flies and sparks, but damages and cuts nothing.</param>
        public void Launch(int facing, float waveSpeed, float range, float height, int hitDamage, float hitKnockback, GameObject slasher,
            bool showOnly)
        {
            direction = new Vector3(facing >= 0 ? 1f : -1f, 0f, 0f);
            halfExtents = new Vector3(0.15f, height * 0.5f, 1f);
            speed = waveSpeed;
            rangeLeft = range;
            damage = hitDamage;
            knockback = hitKnockback;
            owner = slasher;
            visualOnly = showOnly;
            transform.localScale = new Vector3(direction.x * Mathf.Abs(transform.localScale.x), height / visualHeight, transform.localScale.z);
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

            // Everything the wave sweeps through this frame, nearest first: enemies and cuttables are passed through,
            // a wall stops it there.
            int count = Physics.BoxCastNonAlloc(transform.position, halfExtents, direction, Hits, Quaternion.identity, step,
                hitLayers, QueryTriggerInteraction.Collide);
            System.Array.Sort(Hits, 0, count, HitDistance.Instance);
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = Hits[i];
                if (h.collider.transform.root.gameObject == owner)
                    continue;

                if (h.collider.TryGetComponent(out Hurtbox hurtbox))
                {
                    if (hurtbox.Team != Team.Players && hurtbox.Owner != null && alreadyHit.Add(hurtbox.Owner) && !visualOnly)
                        DamageSystem.Apply(hurtbox, new DamageInfo(damage, new Vector2(direction.x, 0f), knockback, Team.Players, owner, ranged: true, stuns: true));
                    continue;
                }

                CuttableObject cuttable = CuttableObject.FindIntact(h.collider);
                if (cuttable != null)
                {
                    if (!visualOnly)
                        cuttable.Cut(); // online a client's cut goes to the host
                    continue;
                }

                if (h.collider.isTrigger)
                    continue; // power nodes, shrine areas, door sensors...

                // A wall: the wave breaks on it.
                Spark(h.point == Vector3.zero ? transform.position : h.point);
                Destroy(gameObject);
                return;
            }

            transform.position += direction * step;
            rangeLeft -= step;
        }

        void Spark(Vector3 point)
        {
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
                feedback.PlayImpact(point, -direction, new Color(0.6f, 0.95f, 1f), 10);
        }

        sealed class HitDistance : IComparer<RaycastHit>
        {
            public static readonly HitDistance Instance = new();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
