using System.Collections.Generic;
using Metroidvania.Enemies;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// One per room scene: says which room this is, holds the camera's bounds, and finds its doors and benches.
    /// A room scene holds only the room. Players, camera, UI and network live in the Persistent scene.
    /// </summary>
    [DisallowMultipleComponent]
    public class Room : MonoBehaviour
    {
        [SerializeField] RoomDefinition definition;
        [Tooltip("The camera never shows anything outside this box.")]
        [SerializeField] Collider2D cameraBounds;
        [Tooltip("Where players appear if they don't come through a door or from a bench (a new game).")]
        [SerializeField] Transform startPoint;
        [Tooltip("Metres the players may be apart before the one behind is pulled along. 0 = no limit: arenas, and puzzles that split them up.")]
        [SerializeField, Min(0f)] float leashDistance = 16f;

        static readonly List<Room> loaded = new();

        public RoomDefinition Definition => definition;
        public Collider2D CameraBounds => cameraBounds;
        public float LeashDistance => leashDistance;
        public Vector3 StartPoint => startPoint != null ? startPoint.position : transform.position;

        /// <summary>The rooms loaded right now: one, or two while the players change rooms.</summary>
        public static IReadOnlyList<Room> Loaded => loaded;

        void Awake()
        {
            loaded.Add(this);
            foreach (EnemyBase enemy in InThisRoom<EnemyBase>())
                enemy.StayDead(); // beaten until the players leave and come back
#if UNITY_EDITOR
            foreach (ISaveable saveable in InThisRoom<ISaveable>())
                if (!((Component)saveable).TryGetComponent(out SaveId _))
                    Debug.LogWarning($"[Room] '{((Component)saveable).name}' has no SaveId, so it won't be saved. Run Tools > Metroidvania > World > Give Save Ids.", (Component)saveable);
#endif
        }

        void OnDestroy()
        {
            loaded.Remove(this);
            if (definition != null)
                ScrapField.RemoveInside(definition.Area);
        }

        public bool Contains(Vector3 position) => definition != null && definition.Area.Contains(position);

        /// <summary>The loaded room this position is in, or null.</summary>
        public static Room At(Vector3 position)
        {
            foreach (Room room in loaded)
                if (room.Contains(position))
                    return room;
            return null;
        }

        /// <summary>This room if it is loaded, or null.</summary>
        public static Room Find(RoomDefinition definition)
        {
            foreach (Room room in loaded)
                if (room.definition == definition)
                    return room;
            return null;
        }

        public RoomDoor Door(string id)
        {
            foreach (RoomDoor door in InThisRoom<RoomDoor>())
                if (door.Id == id)
                    return door;
            return null;
        }

        public Bench Bench(string id)
        {
            foreach (Bench bench in InThisRoom<Bench>())
                if (bench.Id == id)
                    return bench;
            return null;
        }

        /// <summary>Everything of a kind in this room's scene (network objects are not children of this one).</summary>
        public IEnumerable<T> InThisRoom<T>()
        {
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                foreach (T found in root.GetComponentsInChildren<T>(true))
                    yield return found;
        }
    }
}
