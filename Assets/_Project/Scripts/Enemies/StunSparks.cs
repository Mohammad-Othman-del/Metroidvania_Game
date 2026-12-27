using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Shows that an enemy is shocked: blue sparks all over it for as long as the stun lasts, and a crackle when it starts.
    /// Blue, because orange only ever means "attack coming". Every <see cref="EnemyBase"/> adds it to itself.
    /// Like <see cref="AttackWarning"/> it only watches the enemy, so it shows the same on both players' screens.
    /// </summary>
    [RequireComponent(typeof(EnemyBase))]
    [DisallowMultipleComponent]
    public class StunSparks : MonoBehaviour
    {
        static readonly Color Blue = new(0.2f, 0.5f, 1f);
        const float Interval = 0.08f;    // seconds between two little bursts
        const int StartSparks = 16;
        const int SparksPerBurst = 3;
        const float HearDistance = 20f;  // metres from the middle of the screen

        EnemyBase enemy;
        Collider area;
        bool showing;
        float nextBurst;

        void Awake()
        {
            enemy = GetComponent<EnemyBase>();
            Hurtbox hurtbox = GetComponentInChildren<Hurtbox>();
            if (hurtbox != null)
                area = hurtbox.GetComponent<Collider>();
        }

        // After the enemy (host) or the network (client) has set this frame's state.
        void LateUpdate()
        {
            bool started = enemy.IsStunned && !showing;
            showing = enemy.IsStunned;
            CombatFeedback feedback = CombatFeedback.Instance;
            if (!showing || feedback == null || (!started && Time.time < nextBurst))
                return;
            nextBurst = Time.time + Interval;

            Bounds b = area != null ? area.bounds : new Bounds(transform.position + Vector3.up, Vector3.one);
            var point = new Vector3(Random.Range(b.min.x, b.max.x), Random.Range(b.min.y, b.max.y), b.min.z); // on its near side
            Vector2 outwards = point.x >= b.center.x ? Vector2.right : Vector2.left;
            feedback.PlayImpact(point, outwards, Blue, started ? StartSparks : SparksPerBurst);
            if (started && AttackWarning.IsNearCamera(transform.position, HearDistance))
                feedback.PlayStun();
        }
    }
}
