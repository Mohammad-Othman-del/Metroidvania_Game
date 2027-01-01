using System.Collections.Generic;
using Metroidvania.Input;
using Metroidvania.Player;
using Metroidvania.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Metroidvania.UI
{
    /// <summary>
    /// The map (M, or pressing the left stick): every room the players have visited, drawn to scale where it lies in the
    /// world, with its doors, its bench and both players. Rooms nobody has seen stay blank. The game goes on behind it, but
    /// your character takes no input while it is open.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class MapScreen : MonoBehaviour
    {
        const float Padding = 24f;  // pixels kept free around the rooms
        const float MaxScale = 14f; // pixels per metre: one small room shouldn't fill the whole map

        VisualElement panel, area;
        Label emptyLabel;
        readonly List<VisualElement> playerDots = new();
        Rect shownWorld;
        float scale;
        bool open;

        public bool IsOpen => open;

        void OnEnable()
        {
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            panel = root.Q("map-panel");
            area = root.Q("map-area");
            emptyLabel = root.Q<Label>("map-empty");
            area.RegisterCallback<GeometryChangedEvent>(OnResized);
            WorldProgress.FoundChanged += Redraw;
            Show(false);
        }

        void OnDisable()
        {
            WorldProgress.FoundChanged -= Redraw;
            InputBlock.Set(this, false);
        }

        void Update()
        {
            RoomManager rooms = RoomManager.Instance;
            bool playing = rooms != null && rooms.Playing;
            if (open && (!playing || rooms.ScreenDark || MenuPressed()))
                Show(false);
            else if (playing && TogglePressed() && (open || !InputBlock.Active))
                Show(!open);
            if (open)
                PlacePlayers(rooms);
        }

        static bool TogglePressed() =>
            (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
            || (Gamepad.current != null && Gamepad.current.leftStickButton.wasPressedThisFrame);

        /// <summary>The Esc menu opens: the map makes way.</summary>
        static bool MenuPressed() =>
            (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            || (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);

        public void Show(bool on)
        {
            open = on;
            panel.EnableInClassList("hidden", !on);
            InputBlock.Set(this, on);
            if (on)
                Redraw();
        }

        void OnResized(GeometryChangedEvent e) => Redraw();

        // ------------------------------------------------------------------ drawing

        void Redraw()
        {
            if (!open || RoomManager.Instance == null || area.contentRect.width <= 0f)
                return;
            area.Clear();
            playerDots.Clear();

            var found = new List<RoomDefinition>();
            foreach (RoomDefinition room in RoomManager.Instance.Map.Rooms)
                if (room != null && WorldProgress.IsFound(room.SceneName))
                    found.Add(room);
            emptyLabel.EnableInClassList("hidden", found.Count > 0);
            if (found.Count == 0)
                return;

            shownWorld = Around(found);
            Vector2 size = area.contentRect.size - Vector2.one * (2f * Padding);
            scale = Mathf.Min(size.x / shownWorld.width, size.y / shownWorld.height, MaxScale);
            foreach (RoomDefinition room in found)
                DrawRoom(room);
        }

        /// <summary>The smallest piece of the world that holds these rooms.</summary>
        public static Rect Around(IReadOnlyList<RoomDefinition> rooms)
        {
            Rect all = rooms[0].Area;
            foreach (RoomDefinition room in rooms)
                all = Rect.MinMaxRect(Mathf.Min(all.xMin, room.Area.xMin), Mathf.Min(all.yMin, room.Area.yMin),
                    Mathf.Max(all.xMax, room.Area.xMax), Mathf.Max(all.yMax, room.Area.yMax));
            return all;
        }

        void DrawRoom(RoomDefinition room)
        {
            VisualElement box = Add("map-room");
            Vector2 topLeft = ToMap(new Vector2(room.Area.xMin, room.Area.yMax));
            box.style.left = topLeft.x;
            box.style.top = topLeft.y;
            box.style.width = room.Area.width * scale;
            box.style.height = room.Area.height * scale;
            var label = new Label(room.DisplayName + (room.HasBench ? "\n[ bench ]" : "")) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("map-room-name");
            box.Add(label);
            foreach (Vector2 exit in room.Exits)
                PutAt(Add("map-exit"), exit);
        }

        void PlacePlayers(RoomManager rooms)
        {
            while (playerDots.Count < rooms.Players.Count)
                playerDots.Add(Add("map-player"));
            for (int i = 0; i < playerDots.Count; i++)
            {
                PlayerLife player = i < rooms.Players.Count ? rooms.Players[i] : null;
                playerDots[i].EnableInClassList("hidden", player == null);
                if (player == null)
                    continue;
                playerDots[i].EnableInClassList("map-player--me", player.Controller.isActiveAndEnabled);
                PutAt(playerDots[i], player.transform.position + Vector3.up);
            }
        }

        VisualElement Add(string style)
        {
            var element = new VisualElement { pickingMode = PickingMode.Ignore };
            element.AddToClassList(style);
            area.Add(element);
            return element;
        }

        void PutAt(VisualElement element, Vector2 world)
        {
            Vector2 p = ToMap(world);
            element.style.left = p.x;
            element.style.top = p.y;
        }

        /// <summary>World metres to pixels in the map area: centred, and the world's up is the screen's up.</summary>
        Vector2 ToMap(Vector2 world)
        {
            Vector2 middle = area.contentRect.size * 0.5f;
            return new Vector2(middle.x + (world.x - shownWorld.center.x) * scale, middle.y - (world.y - shownWorld.center.y) * scale);
        }
    }
}
