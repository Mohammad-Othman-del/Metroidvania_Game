using System.Collections;
using System.Collections.Generic;
using Metroidvania.Abilities;
using Metroidvania.Combat;
using Metroidvania.Core;
using Metroidvania.Input;
using Metroidvania.Player;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Metroidvania.World
{
    /// <summary>
    /// Runs the world of connected rooms (GDD Phase 6). Each room is its own scene, loaded next to the Persistent scene.
    /// Changing rooms: whoever walks into a door gets a black screen, the new room loads, and they come out of the door on
    /// the other side. Their partner is brought to the same door about a second later. Then the old room is unloaded.
    /// It also starts a game from the save, and brings both players back to the last bench when they are beaten.
    /// Online the host decides all of it; <see cref="Network"/> loads the rooms on both machines and passes on who moves where.
    /// </summary>
    [DisallowMultipleComponent]
    public class RoomManager : MonoBehaviour
    {
        /// <summary>Seconds the screen takes to turn black or clear. The same as .fade in PlayerHud.uss.</summary>
        public const float FadeTime = 0.35f;

        const float SettleTime = 0.15f;      // black a moment longer, so the camera is already in place
        const float ArriveTimeout = 6f;      // how long a player's machine may take to move them
        const float DarkTimeout = 10f;       // the host never answered: give the screen back
        const float OutsideTime = 0.6f;      // outside every room this long: put back
        const float ImmunityAfterMove = 1f;
        const float DoorPause = 1.5f;        // after arriving, before a door works again: long enough for the partner to come
        const float NoticeTime = 2.5f;
        const int Floors = (1 << 0) | (1 << 6) | (1 << 7); // Default, Ground, OneWayPlatform

        [SerializeField] WorldMap map;
        [Tooltip("Seconds after one player goes through a door before the partner is brought along.")]
        [SerializeField, Min(0f)] float partnerDelay = 1f;
        [Tooltip("Playing alone: both characters, Tab switches. The AI companion takes the second one in Phase 7.")]
        [SerializeField] PlayerController[] soloCharacters;
        [SerializeField] CinemachineCamera followCamera;

        readonly List<PlayerLife> players = new();
        TestCharacterSwitcher soloPlayers;
        bool changingRooms;
        bool respawning;       // changing rooms because both players were beaten
        bool closing;
        float darkSince;
        float outsideSince;
        float doorsWorkAgainAt;
        float nextPlayerSearch;
        float noticeUntil;
        string notice = "";
        Vector3 lastEntry;     // where this machine's player last came in

        /// <summary>The one in the Persistent scene. Null in the older test scenes, which have no rooms.</summary>
        public static RoomManager Instance { get; private set; }

        /// <summary>Set by the network layer during a session.</summary>
        public static IRoomNetwork Network { get; set; }

        public WorldMap Map => map;

        /// <summary>A game is running, alone or online.</summary>
        public bool Playing { get; private set; }

        public bool PlayingAlone => Playing && Network == null;

        /// <summary>The last game's rooms are still being unloaded: too early to start another.</summary>
        public bool Closing => closing;

        /// <summary>The first room is there and nobody is changing rooms: a player can be put into the world.</summary>
        public bool ReadyForPlayers => Playing && !changingRooms && Room.Loaded.Count > 0;

        /// <summary>This machine's screen should be black.</summary>
        public bool ScreenDark { get; private set; }

        /// <summary>A short message for this machine's player, e.g. that they follow their partner. Empty = none.</summary>
        public string Notice => Time.unscaledTime < noticeUntil ? notice : "";

        /// <summary>Host: a door or a respawn is being handled.</summary>
        public bool ChangingRooms => changingRooms;

        /// <summary>Where players come back: the last bench, or the start of the game. Clients get it from the host.</summary>
        public Vector3 RespawnPosition { get; set; }

        /// <summary>Everyone's characters, on every machine. Playing alone only the active one.</summary>
        public IReadOnlyList<PlayerLife> Players
        {
            get
            {
                if (Time.unscaledTime >= nextPlayerSearch || players.Exists(p => p == null || !p.gameObject.activeInHierarchy))
                {
                    nextPlayerSearch = Time.unscaledTime + 0.25f;
                    players.Clear();
                    players.AddRange(FindObjectsByType<PlayerLife>(FindObjectsSortMode.None));
                }
                return players;
            }
        }

        /// <summary>The character this machine controls, or null.</summary>
        public PlayerController LocalPlayer
        {
            get
            {
                foreach (PlayerLife player in Players)
                    if (player.Controller.isActiveAndEnabled)
                        return player.Controller;
                return null;
            }
        }

        static bool IsHost => Network == null || Network.IsHost;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            InputBlock.Set(this, false);
        }

        // ------------------------------------------------------------------ starting and stopping a game

        /// <summary>Play alone, from the save if there is one.</summary>
        public void StartAlone()
        {
            if (!Playing && !closing)
                Begin();
        }

        /// <summary>
        /// Host or alone: takes the save (or starts new) and opens the room of the last bench. Online the network layer calls
        /// it when the host's session starts.
        /// </summary>
        public void Begin()
        {
            SaveData save = SaveFile.Read();
            WorldProgress.Load(save);
            AbilityUnlocks.Instance.Restore(WorldProgress.AbilitiesOf(save));
            ScrapField.SetTotal(save?.scrap ?? 0);
            Playing = true;
            SetDark(true);
            StartCoroutine(OpenFirstRoom());
        }

        /// <summary>Client: the host runs the world; this machine only shows it.</summary>
        public void BeginAsClient() => Playing = true;

        IEnumerator OpenFirstRoom()
        {
            changingRooms = true;
            RoomDefinition first = map.Find(WorldProgress.BenchRoom);
            if (first == null)
                first = map.StartRoom;
            yield return Load(first);
            Room room = Room.Find(first);
            if (room == null)
            {
                Debug.LogError($"[RoomManager] The room '{first.SceneName}' didn't load. Is its scene in the Build Settings?", first);
                changingRooms = false;
                SetDark(false);
                yield break;
            }

            Bench bench = room.Bench(WorldProgress.Bench);
            RespawnPosition = bench != null ? bench.StandPoint : room.StartPoint;
            WorldProgress.MarkFound(first.SceneName);
            lastEntry = RespawnPosition;
            changingRooms = false;

            if (Network == null)
                soloPlayers = TestCharacterSwitcher.Create(RespawnPosition + Vector3.up * 0.05f, followCamera, soloCharacters);
            yield return new WaitForSeconds(SettleTime);
            SetDark(false);
        }

        /// <summary>Back to the title: everything since the last bench is gone. The save file stays.</summary>
        public void Stop()
        {
            if (!Playing)
                return;
            Playing = false;
            StopAllCoroutines();
            changingRooms = respawning = false;
            SetDark(false);
            notice = "";
            if (soloPlayers != null)
                Destroy(soloPlayers.gameObject);
            if (isActiveAndEnabled)
                StartCoroutine(Close());
        }

        IEnumerator Close()
        {
            closing = true;
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (map.Find(scene.name) == null)
                    continue; // the Persistent scene
                while (scene.IsValid() && !scene.isLoaded)
                    yield return null; // stopped while it was still loading
                if (scene.IsValid())
                    yield return SceneManager.UnloadSceneAsync(scene);
            }
            WorldProgress.Load(null);
            AbilityUnlocks.Instance.Restore(WorldProgress.AbilitiesOf(null));
            ScrapField.SetTotal(0);
            closing = false;
        }

        // ------------------------------------------------------------------ doors

        /// <summary>This machine's player is in a door's trigger.</summary>
        public void WalkInto(RoomDoor door, PlayerController player)
        {
            if (!Playing || ScreenDark || Time.time < doorsWorkAgainAt || player.IsDead || door.Target == null)
                return;
            SetDark(true);
            if (IsHost)
                Cross(door, player);
            else
                Network.AskToCross(door);
        }

        /// <summary>Host: a player walked into a door (a client's request arrives here too).</summary>
        public void Cross(RoomDoor door, PlayerController player)
        {
            if (changingRooms || SomeoneIsRespawning())
                TurnAway(player);
            else
                StartCoroutine(ChangeRooms(door.Target, door.TargetDoor, player));
        }

        IEnumerator ChangeRooms(RoomDefinition target, string targetDoor, PlayerController first)
        {
            changingRooms = true;
            float crossed = Time.time;
            yield return Load(target);
            Room room = Room.Find(target);
            RoomDoor door = room != null ? room.Door(targetDoor) : null;
            if (door == null)
            {
                Debug.LogError($"[RoomManager] '{target.SceneName}' didn't load, or has no door '{targetDoor}'.", target);
                TurnAway(first);
                yield return UnloadAllBut(Room.At(first != null ? first.transform.position : RespawnPosition));
                changingRooms = false;
                yield break;
            }

            WorldProgress.MarkFound(target.SceneName);
            while (Time.time < crossed + FadeTime) // until their screen is black
                yield return null;
            if (first != null)
                Move(first, door.Arrival, "");

            while (Time.time < crossed + partnerDelay)
                yield return null;
            foreach (PlayerLife player in new List<PlayerLife>(Players))
                if (player != null && player.Controller != first)
                    Move(player.Controller, door.Arrival, "FOLLOWING YOUR PARTNER");

            yield return UntilEveryoneIsIn(room);
            yield return UnloadAllBut(room);
            changingRooms = false;
        }

        /// <summary>The old room must not go while a slow machine still has its player in there.</summary>
        IEnumerator UntilEveryoneIsIn(Room room)
        {
            float giveUp = Time.time + ArriveTimeout;
            bool all = false;
            while (!all && Time.time < giveUp)
            {
                yield return null;
                all = true;
                foreach (PlayerLife player in Players)
                    all &= room.Contains(player.transform.position + Vector3.up);
            }
            yield return new WaitForSeconds(SettleTime); // their camera leaves too
        }

        static void TurnAway(PlayerController player)
        {
            if (player == null)
                return;
            if (player.isActiveAndEnabled)
                Instance.LeaveDark();
            else
                Network?.TurnAway(player);
        }

        // ------------------------------------------------------------------ moving a player

        /// <summary>Host: moves a player, wherever they are controlled. Their screen is black meanwhile.</summary>
        public static void Move(PlayerController player, Vector3 position, string notice)
        {
            if (player.isActiveAndEnabled)
                Instance.MoveHere(position, notice);
            else
                Network?.Move(player, position, notice);
        }

        /// <summary>Moves this machine's player: black, move, clear.</summary>
        public void MoveHere(Vector3 position, string message) => StartCoroutine(MoveRoutine(position, message));

        IEnumerator MoveRoutine(Vector3 position, string message)
        {
            if (!string.IsNullOrEmpty(message))
                ShowNotice(message);
            if (!ScreenDark)
            {
                SetDark(true);
                yield return new WaitForSeconds(FadeTime);
            }
            PlayerController player = LocalPlayer;
            if (player != null)
            {
                player.CarryTo(position + Vector3.up * 0.05f);
                if (player.TryGetComponent(out Health health))
                    health.GrantInvulnerability(ImmunityAfterMove);
                lastEntry = position;
            }
            yield return new WaitForSeconds(SettleTime);
            LeaveDark();
        }

        /// <summary>The screen clears: they arrived, or the door didn't work.</summary>
        public void LeaveDark()
        {
            doorsWorkAgainAt = Time.time + DoorPause;
            SetDark(false);
        }

        void SetDark(bool dark)
        {
            ScreenDark = dark;
            darkSince = Time.unscaledTime;
            InputBlock.Set(this, dark);
        }

        public void ShowNotice(string message)
        {
            notice = message;
            noticeUntil = Time.unscaledTime + NoticeTime;
        }

        /// <summary>The floor under a position, so nobody is put into the air or a pit. False if there is none.</summary>
        public static bool TryFindFloor(Vector3 position, out Vector3 floor)
        {
            bool found = Physics.Raycast(GameplayPlane.Project(position) + Vector3.up, Vector3.down, out RaycastHit hit, 12f, Floors, QueryTriggerInteraction.Ignore);
            floor = found ? hit.point : position;
            return found;
        }

        /// <summary>Where a player who joins now appears: next to their partner, or at the last bench.</summary>
        public Vector3 JoinPosition
        {
            get
            {
                foreach (PlayerLife player in Players)
                    if (TryFindFloor(player.transform.position, out Vector3 floor))
                        return floor;
                return RespawnPosition;
            }
        }

        // ------------------------------------------------------------------ benches and coming back

        /// <summary>Host or alone: heals everyone who is standing, makes this bench the place to come back to, and saves. False if saving failed.</summary>
        public bool RestAt(Bench bench)
        {
            foreach (PlayerLife player in FindObjectsByType<PlayerLife>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (player.State == LifeState.Alive && player.Health != null) // no Health yet: a character that was never switched to
                    player.Health.RestoreFull();
            WorldProgress.SetBench(bench.gameObject.scene.name, bench.Id);
            RespawnPosition = bench.StandPoint;
            RoomDefinition room = map.Find(WorldProgress.BenchRoom);
            return SaveFile.Write(WorldProgress.ToSave(room != null ? room.Zone : ""));
        }

        /// <summary>Is the place to come back to loaded? Players wait (on a black screen) until it is.</summary>
        public bool CanRespawn => !Playing || (Room.At(RespawnPosition + Vector3.up) != null && (!changingRooms || respawning));

        bool SomeoneIsRespawning()
        {
            foreach (PlayerLife player in Players)
                if (player.State == LifeState.Respawning)
                    return true;
            return false;
        }

        /// <summary>Both players were beaten in another room than the bench's: loads the bench's room, waits until they are there, unloads the rest.</summary>
        IEnumerator GoBackToBench()
        {
            changingRooms = true;
            RoomDefinition target = map.Find(WorldProgress.BenchRoom);
            if (target == null)
                target = map.StartRoom;
            yield return Load(target);
            respawning = true;
            while (SomeoneIsRespawning())
                yield return null;
            Room room = Room.Find(target);
            if (room != null)
            {
                yield return UntilEveryoneIsIn(room);
                yield return UnloadAllBut(room);
            }
            respawning = false;
            changingRooms = false;
        }

        // ------------------------------------------------------------------ resetting the level (testing)

        /// <summary>Host or alone, nobody changing rooms or respawning: the level can be reset now.</summary>
        public bool CanResetLevel => Playing && IsHost && !changingRooms && !closing && !SomeoneIsRespawning();

        /// <summary>
        /// Host or alone, for testing: starts the level over as a new game. Everyone's screen goes black, the save file is
        /// deleted (the bench checkpoint with it), everything done is forgotten (arenas, doors, floors, found rooms, scrap,
        /// abilities learned; the starting ones stay), every room is unloaded, and both players start in the first room
        /// with full health (a downed player gets up).
        /// </summary>
        public void ResetLevel()
        {
            if (CanResetLevel)
                StartCoroutine(ResetLevelRoutine());
        }

        IEnumerator ResetLevelRoutine()
        {
            changingRooms = true;

            // Everyone's screen goes black first; the rooms go only once they can't see them.
            foreach (PlayerLife player in new List<PlayerLife>(Players))
            {
                if (player == null)
                    continue;
                if (player.Controller.isActiveAndEnabled)
                    SetDark(true);
                else
                    Network?.Darken(player.Controller);
            }
            yield return new WaitForSeconds(FadeTime);

            if (!SaveFile.Delete())
                Debug.LogError("[RoomManager] The save file couldn't be deleted; the level was reset in memory only.");
            WorldProgress.Load(null);
            AbilityUnlocks.Instance.Restore(WorldProgress.AbilitiesOf(null));
            ScrapField.SetTotal(0);

            // Every room goes, the first one too, so it loads fresh with every enemy back.
            yield return UnloadAllBut(null);
            RoomDefinition first = map.StartRoom;
            yield return Load(first);
            Room room = Room.Find(first);
            if (room == null)
                Debug.LogError($"[RoomManager] The first room '{first.SceneName}' didn't load after the reset.", first);
            else
                WorldProgress.MarkFound(first.SceneName);
            Vector3 start = room != null ? room.StartPoint : RespawnPosition;
            RespawnPosition = start;
            lastEntry = start;

            foreach (PlayerLife player in new List<PlayerLife>(Players))
            {
                if (player == null)
                    continue;
                if (player.State == LifeState.Downed)
                    player.Revive(player.Health.Max);
                else if (player.Health != null)
                    player.Health.RestoreFull();
                Move(player.Controller, start, "LEVEL RESET");
            }
            changingRooms = false;
        }

        /// <summary>This machine's screen goes black until its player is moved (the host is resetting the level).</summary>
        public void GoDark() => SetDark(true);

        // ------------------------------------------------------------------ every frame

        void Update()
        {
            if (!Playing)
                return;
            if (IsHost && !changingRooms && SomeoneIsRespawning() && !CanRespawn)
                StartCoroutine(GoBackToBench());

            if (ScreenDark && !IsHost && Time.unscaledTime - darkSince > DarkTimeout)
                SetDark(false); // the host never answered
            PutBackIfOutside();
        }

        /// <summary>Safety net: fell out of the world, or is standing where a room used to be.</summary>
        void PutBackIfOutside()
        {
            PlayerController player = LocalPlayer;
            if (player != null && player.IsDead)
                lastEntry = RespawnPosition;
            if (player == null || ScreenDark || Room.Loaded.Count == 0 || Room.At(player.transform.position + Vector3.up) != null)
            {
                outsideSince = Time.time;
                return;
            }
            if (Time.time - outsideSince < OutsideTime)
                return;
            outsideSince = Time.time;
            ReturnToEntry();
        }

        /// <summary>Puts this machine's player where they came into the room.</summary>
        public void ReturnToEntry() =>
            MoveHere(Room.At(lastEntry + Vector3.up) != null ? lastEntry : Room.Loaded[0].StartPoint, "");

        // ------------------------------------------------------------------ loading

        static IEnumerator Load(RoomDefinition room)
        {
            if (Room.Find(room) != null)
                yield break;
            if (Network != null)
                yield return Network.Load(room.SceneName);
            else if (Application.CanStreamedLevelBeLoaded(room.SceneName))
                yield return SceneManager.LoadSceneAsync(room.SceneName, LoadSceneMode.Additive);
        }

        static IEnumerator UnloadAllBut(Room keep)
        {
            foreach (Room room in new List<Room>(Room.Loaded))
            {
                if (room == null || room == keep)
                    continue;
                if (Network != null)
                    yield return Network.Unload(room.gameObject.scene.name);
                else
                    yield return SceneManager.UnloadSceneAsync(room.gameObject.scene);
            }
        }
    }
}
