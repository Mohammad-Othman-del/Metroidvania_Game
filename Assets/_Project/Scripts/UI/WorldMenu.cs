using Metroidvania.Input;
using Metroidvania.Network;
using Metroidvania.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Metroidvania.UI
{
    /// <summary>
    /// The start menu's extra parts in the Persistent scene, next to <see cref="NetworkMenu"/> on the same screen: what the
    /// saved game holds, playing it alone, starting over, and the Esc menu while playing alone (with "Reset level", which
    /// deletes the save and starts the level over, for testing). Hosting uses the same save.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class WorldMenu : MonoBehaviour
    {
        const float ConfirmTime = 3f; // "Start over" must be pressed twice within this time

        [SerializeField] SessionService sessions;

        VisualElement alonePanel;
        Label saveLabel;
        Button aloneButton, eraseButton, resumeButton, leaveButton, resetButton;
        bool menuOpen;
        bool wasAtTitle;
        float confirmUntil;

        void OnEnable()
        {
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            root.Q("world-section").RemoveFromClassList("hidden");
            alonePanel = root.Q("alone-panel");
            saveLabel = root.Q<Label>("save-label");
            aloneButton = root.Q<Button>("alone-button");
            eraseButton = root.Q<Button>("erase-button");
            resumeButton = root.Q<Button>("alone-resume-button");
            leaveButton = root.Q<Button>("alone-leave-button");
            resetButton = AddResetButton(leaveButton);
            aloneButton.clicked += PlayAlone;
            eraseButton.clicked += Erase;
            resumeButton.clicked += Resume;
            leaveButton.clicked += Leave;
            resetButton.clicked += ResetLevel;
            wasAtTitle = false;
        }

        /// <summary>A "Reset level" button just above <paramref name="leave"/>, looking the same. Made here so the layout file stays as it is.</summary>
        internal static Button AddResetButton(Button leave)
        {
            var button = new Button { name = "reset-level-button", text = "Reset level (deletes the save)" };
            foreach (string style in leave.GetClasses())
                button.AddToClassList(style);
            leave.parent.Insert(leave.parent.IndexOf(leave), button);
            return button;
        }

        void OnDisable()
        {
            InputBlock.Set(this, false);
            if (aloneButton == null)
                return;
            aloneButton.clicked -= PlayAlone;
            eraseButton.clicked -= Erase;
            resumeButton.clicked -= Resume;
            leaveButton.clicked -= Leave;
            resetButton.clicked -= ResetLevel;
            resetButton.RemoveFromHierarchy();
        }

        void Update()
        {
            RoomManager rooms = RoomManager.Instance;
            if (rooms == null)
                return;

            bool atTitle = !rooms.Playing && !rooms.Closing;
            if (atTitle && !wasAtTitle)
                ShowSave();
            wasAtTitle = atTitle;
            bool free = atTitle && (sessions == null || !sessions.Busy);
            aloneButton.SetEnabled(free);
            eraseButton.SetEnabled(free);
            if (confirmUntil > 0f && Time.unscaledTime >= confirmUntil)
                ShowSave();

            if (rooms.PlayingAlone && MenuTogglePressed())
                SetMenu(!menuOpen);
            resetButton.SetEnabled(rooms.CanResetLevel);
            if (!rooms.PlayingAlone)
                SetMenu(false);
        }

        void ShowSave()
        {
            confirmUntil = 0f;
            SaveData save = SaveFile.Read();
            saveLabel.text = Describe(save, RoomManager.Instance.Map);
            eraseButton.text = "Start over";
            eraseButton.EnableInClassList("hidden", save == null);
        }

        public static string Describe(SaveData save, WorldMap map)
        {
            if (save == null)
                return "No saved game yet: you start from the beginning.";
            RoomDefinition room = map != null ? map.Find(save.room) : null;
            string place = room != null ? room.DisplayName : save.room;
            return $"Saved game: {place}, {save.rooms.Count} {(save.rooms.Count == 1 ? "room" : "rooms")} found, {save.scrap} scrap";
        }

        void PlayAlone()
        {
            aloneButton.Blur(); // or Space would press it again while playing
            RoomManager.Instance.StartAlone();
        }

        /// <summary>The first press asks, the second one deletes the save.</summary>
        void Erase()
        {
            if (confirmUntil > 0f)
            {
                SaveFile.Delete();
                ShowSave();
                return;
            }
            confirmUntil = Time.unscaledTime + ConfirmTime;
            eraseButton.text = "Press again to delete the saved game";
        }

        void Resume() => SetMenu(false);

        void Leave()
        {
            SetMenu(false);
            RoomManager.Instance.Stop();
        }

        void ResetLevel()
        {
            SetMenu(false);
            RoomManager.Instance.ResetLevel();
        }

        void SetMenu(bool open)
        {
            if (menuOpen == open)
                return;
            menuOpen = open;
            alonePanel.EnableInClassList("hidden", !open);
            InputBlock.Set(this, open);
            if (open)
                resumeButton.Focus();
        }

        static bool MenuTogglePressed() =>
            (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            || (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);
    }
}
