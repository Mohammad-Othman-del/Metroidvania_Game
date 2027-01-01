using Metroidvania.Combat;
using Metroidvania.Player;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// The soft leash (GDD Phase 6): players who are too far apart for the shared camera are brought together after about three
    /// seconds. The one behind is pulled to the other. "Behind" is whoever moved less far from the place where they were
    /// last together, so someone who walks ahead is never pulled back. Each room sets its own distance, or none.
    /// Every machine counts, for the message; only the host pulls.
    /// </summary>
    [RequireComponent(typeof(RoomManager))]
    public class PlayerLeash : MonoBehaviour
    {
        const float TogetherShare = 0.5f;  // closer than this share of the leash counts as together
        const float HeightShare = 0.5f;    // the screen is wider than it is high

        [Tooltip("Seconds too far apart before the one behind is pulled.")]
        [SerializeField, Min(0.5f)] float pullAfter = 3f;

        RoomManager rooms;
        Vector2 lastTogether;
        float apartFor;

        /// <summary>Seconds until the one behind is pulled, or 0 while they are close enough. For the HUD.</summary>
        public static float PullIn { get; private set; }

        void Awake() => rooms = GetComponent<RoomManager>();

        void OnDisable() => PullIn = 0f;

        void Update()
        {
            PullIn = 0f;
            if (!TryGetPair(out PlayerController a, out PlayerController b, out float leash))
            {
                apartFor = 0f;
                return;
            }

            Vector2 first = a.transform.position, second = b.transform.position;
            float stretch = Stretch(first, second, leash);
            if (stretch <= TogetherShare)
                lastTogether = (first + second) * 0.5f;
            if (stretch <= 1f)
            {
                apartFor = 0f;
                return;
            }

            apartFor += Time.deltaTime;
            PullIn = Mathf.Max(0.01f, pullAfter - apartFor);
            if (apartFor < pullAfter || !DamageSystem.IsAuthority)
                return;
            bool firstIsBehind = IsFirstBehind(first, second, lastTogether);
            PlayerController behind = firstIsBehind ? a : b, ahead = firstIsBehind ? b : a;
            if (!RoomManager.TryFindFloor(ahead.transform.position, out Vector3 floor))
                return; // the other one is over a pit: wait until they land
            apartFor = 0f;
            RoomManager.Move(behind, floor, "PULLED TO YOUR PARTNER");
        }

        /// <summary>Both standing, in the same room, and that room has a leash.</summary>
        bool TryGetPair(out PlayerController a, out PlayerController b, out float leash)
        {
            a = b = null;
            leash = 0f;
            if (!rooms.Playing || rooms.ChangingRooms || rooms.Players.Count != 2)
                return false;
            a = rooms.Players[0].Controller;
            b = rooms.Players[1].Controller;
            Room room = Room.At(a.transform.position + Vector3.up);
            if (room == null || room != Room.At(b.transform.position + Vector3.up))
                return false;
            leash = room.LeashDistance;
            return leash > 0f && CanBePulled(rooms.Players[0]) && CanBePulled(rooms.Players[1]);
        }

        static bool CanBePulled(PlayerLife player) =>
            player.State == LifeState.Alive && !player.Health.IsDead && player.Controller.ObservedState != PlayerStateId.Grabbed;

        /// <summary>1 = exactly as far apart as the leash allows. Up and down counts double.</summary>
        public static float Stretch(Vector2 first, Vector2 second, float leash) =>
            Mathf.Max(Mathf.Abs(first.x - second.x), Mathf.Abs(first.y - second.y) / HeightShare) / leash;

        public static bool IsFirstBehind(Vector2 first, Vector2 second, Vector2 lastTogether) =>
            (first - lastTogether).sqrMagnitude < (second - lastTogether).sqrMagnitude;
    }
}
