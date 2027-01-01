using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>The level's walls and floors, for the squad's predictions. Raycasts only; nothing is allocated.</summary>
    public sealed class PhysicsProbe : ILandingProbe
    {
        const float BodyRadius = 0.4f;   // a player's half width
        const float WaistHeight = 1f;    // walls are looked for at this height
        const float Step = 0.25f;        // floor checks every this many metres

        readonly int walls = LayerMask.GetMask("Default", "Ground");
        readonly int floors = LayerMask.GetMask("Default", "Ground", "OneWayPlatform");

        public float Clear(Vector2 feet, int direction, float max, bool onGround)
        {
            float clear = max;
            Vector3 waist = new(feet.x, feet.y + WaistHeight, 0f);
            if (Physics.Raycast(waist, new Vector3(direction, 0f, 0f), out RaycastHit wall, max + BodyRadius, walls, QueryTriggerInteraction.Ignore))
                clear = Mathf.Max(0f, wall.distance - BodyRadius);
            if (!onGround)
                return clear;
            for (float d = Step; d <= clear; d += Step)
            {
                var above = new Vector3(feet.x + direction * d, feet.y + 0.5f, 0f);
                if (!Physics.Raycast(above, Vector3.down, 1.2f, floors, QueryTriggerInteraction.Ignore))
                    return d - Step; // the floor ends here: a dash on the ground stops at the edge
            }
            return clear;
        }

        public bool FloorBelow(Vector2 point, float maxDrop, out float floorY)
        {
            bool found = Physics.Raycast(new Vector3(point.x, point.y + 0.1f, 0f), Vector3.down, out RaycastHit hit, maxDrop + 0.1f, floors,
                QueryTriggerInteraction.Ignore);
            floorY = found ? hit.point.y : point.y;
            return found;
        }
    }
}
