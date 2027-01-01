using Metroidvania.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// Keeps this machine's camera inside the room its player is in, and shares it with the partner (GDD Phase 6): while both
    /// fit, it looks at the middle between them and steps back a little. When they don't fit any more it stays with this
    /// machine's own player, and the <see cref="PlayerLeash"/> brings them together again.
    /// </summary>
    [DefaultExecutionOrder(200)] // after CameraFollowTarget has moved
    [RequireComponent(typeof(CinemachineCamera), typeof(CinemachinePositionComposer), typeof(CinemachineConfiner2D))]
    public class RoomCamera : MonoBehaviour
    {
        const float FadeOver = 1.5f; // metres of extra view over which it lets go of the partner

        [Tooltip("Off: the camera only follows your own character.")]
        [SerializeField] bool shareWithPartner = true;
        [Tooltip("Metres visible from top to bottom when both players fit only from further away.")]
        [SerializeField, Min(7f)] float farthestView = 10.5f;
        [Tooltip("Metres kept free around the two players.")]
        [SerializeField, Min(0f)] float margin = 2.5f;
        [Tooltip("How quickly it moves between following one player and both.")]
        [SerializeField, Min(0.1f)] float speed = 2.5f;

        CinemachineCamera view;
        CinemachinePositionComposer composer;
        CinemachineConfiner2D confiner;
        Transform focus;
        Room room;
        float normalDistance;
        float normalView;
        float shared;      // 0 = only my character, 1 = the middle between us
        float shownView;
        float confinedView;
        Vector2 toPartner; // the last known way to the middle, so letting go of it is smooth too
        Vector3 lastFocus;

        /// <summary>The room this machine's player is in. Null between games.</summary>
        public Room CurrentRoom => room;

        /// <summary>Metres visible from top to bottom right now.</summary>
        public float VisibleHeight => shownView;

        void Awake()
        {
            view = GetComponent<CinemachineCamera>();
            composer = GetComponent<CinemachinePositionComposer>();
            confiner = GetComponent<CinemachineConfiner2D>();
            normalDistance = composer.CameraDistance;
            normalView = confinedView = shownView = 2f * normalDistance * Mathf.Tan(view.Lens.FieldOfView * 0.5f * Mathf.Deg2Rad);
            farthestView = Mathf.Max(farthestView, normalView); // it only ever steps back
            focus = new GameObject("CameraFocus").transform;
            focus.SetParent(transform.parent, false);
        }

        void LateUpdate()
        {
            RoomManager rooms = RoomManager.Instance;
            PlayerController me = rooms != null && rooms.Playing ? rooms.LocalPlayer : null;
            if (me == null)
                return;

            Room now = Room.At(me.transform.position + Vector3.up);
            bool newRoom = now != null && now != room;
            if (newRoom)
                EnterRoom(now);

            Vector3 own = me.TryGetComponent(out CameraFollowTarget target) && target.Target != null
                ? target.Target.position
                : me.transform.position + Vector3.up * 1.5f;
            float wanted = ShareWith(FindPartner(rooms, me), me.transform.position, own, out float wantedView);

            float step = newRoom ? 1f : speed * Time.deltaTime;
            shared = Mathf.MoveTowards(shared, wanted, step);
            shownView = Mathf.MoveTowards(shownView, wantedView, newRoom ? 100f : step * (farthestView - normalView));

            focus.position = own + (Vector3)(toPartner * Mathf.SmoothStep(0f, 1f, shared));
            view.Follow = focus;
            composer.CameraDistance = normalDistance * shownView / normalView;
            if (Mathf.Abs(shownView - confinedView) > 0.1f) // the bounds depend on how much it sees
            {
                confinedView = shownView;
                confiner.InvalidateLensCache();
            }
            if (newRoom || (focus.position - lastFocus).sqrMagnitude > 25f)
                view.PreviousStateIsValid = false; // moved by a door, a bench or the leash: be there at once instead of flying over
            lastFocus = focus.position;
        }

        void EnterRoom(Room next)
        {
            room = next;
            confiner.BoundingShape2D = next.CameraBounds;
            confiner.InvalidateBoundingShapeCache();
        }

        static PlayerController FindPartner(RoomManager rooms, PlayerController me)
        {
            foreach (PlayerLife player in rooms.Players)
                if (player.Controller != me)
                    return player.Controller;
            return null;
        }

        /// <summary>How much of the camera the partner gets (0 to 1), and how much it has to show for that.</summary>
        float ShareWith(PlayerController partner, Vector2 me, Vector2 own, out float wantedView)
        {
            wantedView = normalView;
            if (!shareWithPartner || partner == null || room == null || !room.Contains(partner.transform.position + Vector3.up))
                return 0f;
            Vector2 other = partner.transform.position;
            float needed = ViewFor(other - me, margin, view.Lens.Aspect);
            float share = 1f - Mathf.Clamp01((needed - farthestView) / FadeOver); // lets go bit by bit, not at one exact distance
            if (share <= 0f)
                return 0f;
            wantedView = Mathf.Lerp(normalView, Mathf.Clamp(needed, normalView, farthestView), share);
            toPartner = (me + other) * 0.5f + Vector2.up * 1.5f - own;
            return share;
        }

        /// <summary>Metres from top to bottom the camera must show to have both in view.</summary>
        public static float ViewFor(Vector2 apart, float margin, float aspect) =>
            Mathf.Max((Mathf.Abs(apart.x) + 2f * margin) / Mathf.Max(aspect, 0.1f), Mathf.Abs(apart.y) + 2f * margin);
    }
}
