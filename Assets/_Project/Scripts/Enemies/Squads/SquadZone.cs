using System.Collections.Generic;
using Metroidvania.World;
using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>
    /// Splits a room for squads: enemies inside the same zone form squads only with each other. Without zones the whole room
    /// is one. The squad test room puts one around each test area, with a name and what to look for (shown by the debug view).
    /// </summary>
    [DisallowMultipleComponent]
    public class SquadZone : MonoBehaviour
    {
        [Tooltip("The zone's box, around this object's position.")]
        [SerializeField] Vector3 size = new(24f, 12f, 6f);
        [SerializeField] Vector3 offset = new(0f, 6f, 0f);
        [Tooltip("Shown on screen while a player is in here (squad view on).")]
        [SerializeField] string displayName = "";
        [TextArea(2, 6)]
        [SerializeField] string lookFor = "";

        static readonly List<SquadZone> active = new();

        public string DisplayName => displayName;
        public string LookFor => lookFor;
        public Bounds Area => new(transform.position + offset, size);

        void OnEnable() => active.Add(this);
        void OnDisable() => active.Remove(this);

        /// <summary>The zone this point is in, or null.</summary>
        public static SquadZone At(Vector3 position)
        {
            foreach (SquadZone zone in active)
                if (zone.Area.Contains(position))
                    return zone;
            return null;
        }

        /// <summary>A number for the zone or room this point is in (0 = neither). Only equal numbers form squads together.</summary>
        public static int IdAt(Vector3 position)
        {
            SquadZone zone = At(position);
            if (zone != null)
                return zone.GetInstanceID();
            Room room = Room.At(position);
            return room != null ? room.GetInstanceID() : 0;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.3f);
            Gizmos.DrawWireCube(Area.center, Area.size);
        }
    }
}
