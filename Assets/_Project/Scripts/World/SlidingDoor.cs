using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// Moves a door up when open and back down when closed. Controllers decide when:
    /// <see cref="PoweredDoor"/> (switches) and <see cref="AbilityDoor"/> (ability check).
    /// </summary>
    public class SlidingDoor : MonoBehaviour
    {
        [Tooltip("How far up the door slides when open (usually its own height).")]
        [SerializeField, Min(0f)] float openHeight = 4f;
        [Tooltip("Metres per second while opening or closing.")]
        [SerializeField, Min(0.1f)] float speed = 10f;

        Vector3 closedPosition;

        public bool IsOpen { get; private set; }

        void Awake() => closedPosition = transform.position;

        public void SetOpen(bool open) => IsOpen = open;

        void Update()
        {
            Vector3 target = closedPosition + (IsOpen ? Vector3.up * openHeight : Vector3.zero);
            if (transform.position != target)
                transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
        }
    }
}
