using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// The way into another room. Walking into its trigger takes you to the door with the same link in the other room, and
    /// your partner follows about a second later (see <see cref="RoomManager"/>). It is always open: what blocks a path is
    /// a gate in front of it.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class RoomDoor : MonoBehaviour
    {
        [Tooltip("This door's name in its room, e.g. left, right, top.")]
        [SerializeField] string id = "left";
        [Tooltip("The room behind it.")]
        [SerializeField] RoomDefinition target;
        [Tooltip("The name of the door you come out of there.")]
        [SerializeField] string targetDoor = "right";
        [Tooltip("Where players who come through the other way stand. Keep it outside the trigger.")]
        [SerializeField] Transform arrival;

        public string Id => id;
        public RoomDefinition Target => target;
        public string TargetDoor => targetDoor;
        public Vector3 Arrival => arrival != null ? arrival.position : transform.position;

        // Stay, not Enter: whoever was turned away (the host was still changing rooms) gets through a moment later.
        void OnTriggerStay(Collider other)
        {
            var player = other.GetComponentInParent<PlayerController>();
            if (player != null && player.isActiveAndEnabled && RoomManager.Instance != null) // only on the machine that controls them
                RoomManager.Instance.WalkInto(this, player);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(Arrival, 0.3f);
            Gizmos.DrawLine(transform.position, Arrival);
        }
    }
}
