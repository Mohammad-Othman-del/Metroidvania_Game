using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A door that slides open while its <see cref="PowerNode"/> is powered and closes again when the
    /// power runs out (GDD gate: "powered door, needs Power Surge"). Put it on the door object itself;
    /// it moves up by <see cref="openHeight"/>.
    /// </summary>
    public class PoweredDoor : MonoBehaviour
    {
        [SerializeField] PowerNode node;
        [Tooltip("How far up the door slides when open (usually its own height).")]
        [SerializeField, Min(0f)] float openHeight = 4f;
        [Tooltip("Metres per second while opening or closing.")]
        [SerializeField, Min(0.1f)] float speed = 10f;

        Vector3 closedPosition;
        bool open;

        void Awake() => closedPosition = transform.position;

        void OnEnable()
        {
            if (node != null)
                node.PoweredChanged += OnPoweredChanged;
        }

        void OnDisable()
        {
            if (node != null)
                node.PoweredChanged -= OnPoweredChanged;
        }

        void OnPoweredChanged(bool powered) => open = powered;

        void Update()
        {
            Vector3 target = closedPosition + (open ? Vector3.up * openHeight : Vector3.zero);
            if (transform.position != target)
                transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
        }
    }
}
