using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// One piece of scrap on the ground. It pops out of a destroyed enemy, bounces, and flies to the nearest player who
    /// comes close. Only the machine that controls that player collects it, by asking the <see cref="ScrapField"/>.
    /// </summary>
    public class ScrapPiece : MonoBehaviour
    {
        const float Gravity = 25f;
        const float Bounce = 0.35f;
        const float Size = 0.15f;           // half its height, so it lies on the floor and not in it
        const float FreeTime = 0.5f;        // seconds it just falls before players attract it
        const float AttractDistance = 3f;
        const float TakeDistance = 0.6f;
        const float FlySpeed = 12f;
        const int Solid = (1 << 0) | (1 << 6) | (1 << 7); // Default, Ground, OneWayPlatform

        ScrapField field;
        Vector2 velocity;
        float age;
        bool asked;

        public int Id { get; private set; }

        internal void Launch(ScrapField owner, int id, Vector2 start)
        {
            field = owner;
            Id = id;
            velocity = start;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            if (dt <= 0f || asked)
                return;
            age += dt;
            transform.Rotate(0f, 220f * dt, 0f, Space.World);

            PlayerController player = age >= FreeTime ? field.Nearest(transform.position, AttractDistance) : null;
            if (player != null)
            {
                Vector3 to = player.transform.position + Vector3.up;
                transform.position = Vector3.MoveTowards(transform.position, to, FlySpeed * dt);
                velocity = Vector2.zero;
                if (Vector2.Distance(transform.position, to) <= TakeDistance && player.isActiveAndEnabled) // ours, not the partner's
                {
                    asked = true;
                    field.Take(this);
                }
                return;
            }
            Fall(dt);
        }

        void Fall(float dt)
        {
            velocity.y -= Gravity * dt;
            Vector3 step = velocity * dt;
            if (Physics.Raycast(transform.position, step.normalized, out RaycastHit hit, step.magnitude + Size, Solid, QueryTriggerInteraction.Ignore)
                && (hit.collider.gameObject.layer != 7 || velocity.y < 0f))
            {
                transform.position = hit.point + hit.normal * Size;
                if (Mathf.Abs(hit.normal.y) > 0.5f)
                    velocity = new Vector2(velocity.x * 0.6f, Mathf.Abs(velocity.y) > 2f ? -velocity.y * Bounce : 0f);
                else
                    velocity.x = -velocity.x * Bounce;
                return;
            }
            transform.position += step;
        }
    }
}
