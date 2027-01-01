using Metroidvania.Input;
using Metroidvania.Network;
using Metroidvania.World;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Metroidvania.UI
{
    /// <summary>
    /// Host / Join screen (UI Toolkit). Layout and look live in NetworkMenu.uxml / .uss so they can be
    /// restyled without touching this script.
    /// Before a session: host or join with a code. During one: a small card with the code and
    /// connection info, and Esc / Start opens a menu to copy the code or leave (and, for the host, reset the level: the
    /// save is deleted and both players start over, for testing). The game keeps running while that menu is open (it's
    /// online), but your character stops taking input.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class NetworkMenu : MonoBehaviour
    {
        const float PingRefreshInterval = 0.5f;
        const float CopiedFeedbackTime = 1.5f;

        [SerializeField] SessionService sessions;

        VisualElement startPanel, sessionCard, pausePanel;
        Button hostButton, joinButton, quitButton, resumeButton, copyButton, leaveButton, resetButton;
        TextField codeField;
        Label statusLabel, sessionTitle, codeLabel, pingLabel, noticeLabel, pauseCodeLabel;

        bool menuOpen;
        bool wasInSession = true; // forces the first refresh to focus the start screen
        bool? localInputEnabled;
        float nextPingRefresh;
        float copiedUntil;

        void OnEnable()
        {
            if (sessions == null)
                sessions = FindFirstObjectByType<SessionService>();

            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            startPanel = root.Q("start-panel");
            sessionCard = root.Q("session-card");
            pausePanel = root.Q("pause-panel");
            hostButton = root.Q<Button>("host-button");
            joinButton = root.Q<Button>("join-button");
            quitButton = root.Q<Button>("quit-button");
            resumeButton = root.Q<Button>("resume-button");
            copyButton = root.Q<Button>("copy-button");
            leaveButton = root.Q<Button>("leave-button");
            codeField = root.Q<TextField>("code-field");
            statusLabel = root.Q<Label>("status-label");
            sessionTitle = root.Q<Label>("session-title");
            codeLabel = root.Q<Label>("code-label");
            pingLabel = root.Q<Label>("ping-label");
            noticeLabel = root.Q<Label>("notice-label");
            pauseCodeLabel = root.Q<Label>("pause-code-label");

            hostButton.clicked += Host;
            joinButton.clicked += Join;
            quitButton.clicked += Quit;
            resumeButton.clicked += CloseMenu;
            copyButton.clicked += CopyCode;
            leaveButton.clicked += Leave;
            resetButton = WorldMenu.AddResetButton(leaveButton);
            resetButton.clicked += ResetLevel;
            codeField.RegisterValueChangedCallback(OnCodeTyped);
            codeField.RegisterCallback<KeyDownEvent>(OnCodeKeyDown, TrickleDown.TrickleDown);
        }

        void OnDisable()
        {
            if (hostButton == null)
                return;
            hostButton.clicked -= Host;
            joinButton.clicked -= Join;
            quitButton.clicked -= Quit;
            resumeButton.clicked -= CloseMenu;
            copyButton.clicked -= CopyCode;
            leaveButton.clicked -= Leave;
            resetButton.clicked -= ResetLevel;
            resetButton.RemoveFromHierarchy();
            codeField.UnregisterValueChangedCallback(OnCodeTyped);
            codeField.UnregisterCallback<KeyDownEvent>(OnCodeKeyDown, TrickleDown.TrickleDown);
            SetLocalInput(true);
            InputBlock.Set(this, false);
        }

        void Update()
        {
            if (sessions == null)
                return;

            bool inSession = sessions.InSession;
            if (inSession && MenuTogglePressed())
                SetMenuOpen(!menuOpen);
            if (!inSession)
                menuOpen = false;

            // Start screen
            RoomManager rooms = RoomManager.Instance;
            bool playingAlone = rooms != null && rooms.PlayingAlone; // WorldMenu takes over then
            bool free = !sessions.Busy && (rooms == null || !rooms.Closing);
            Show(startPanel, !inSession && !playingAlone);
            hostButton.SetEnabled(free);
            joinButton.SetEnabled(free);
            codeField.SetEnabled(!sessions.Busy);
            statusLabel.text = sessions.Status;
            statusLabel.EnableInClassList("error", sessions.LastActionFailed);
            if (!inSession && wasInSession)
                hostButton.Focus();

            // In session
            Show(sessionCard, inSession && !menuOpen);
            Show(pausePanel, inSession && menuOpen);
            if (inSession)
                RefreshSessionInfo();

            SetLocalInput(!menuOpen);
            InputBlock.Set(this, menuOpen); // the map stays closed too
            wasInSession = inSession;
        }

        // ------------------------------------------------------------------ actions

        void Host() => _ = sessions.HostAsync();

        void Join() => _ = sessions.JoinAsync(codeField.value);

        void Leave()
        {
            SetMenuOpen(false);
            _ = sessions.LeaveAsync();
        }

        /// <summary>Host only: deletes the save and starts the level over for both players (testing).</summary>
        void ResetLevel()
        {
            SetMenuOpen(false);
            RoomManager.Instance?.ResetLevel();
        }

        void CopyCode()
        {
            if (!sessions.InSession)
                return;
            GUIUtility.systemCopyBuffer = sessions.Session.Code;
            copiedUntil = Time.unscaledTime + CopiedFeedbackTime;
        }

        void CloseMenu() => SetMenuOpen(false);

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void SetMenuOpen(bool open)
        {
            menuOpen = open;
            if (open)
                resumeButton.Focus();
        }

        // ------------------------------------------------------------------ display

        void RefreshSessionInfo()
        {
            var session = sessions.Session;
            bool host = session.IsHost;
            bool connected = sessions.PartnerConnected; // real Netcode connection, not just lobby membership
            RoomManager rooms = RoomManager.Instance;
            Show(resetButton, host && rooms != null); // the host runs the rooms
            resetButton.SetEnabled(rooms != null && rooms.CanResetLevel);

            sessionTitle.text = host
                ? (connected ? "Partner connected" : "Waiting for partner...")
                : (connected ? "Connected to host" : "Connecting...");

            noticeLabel.text = sessions.HasNotice ? sessions.Notice : "";
            Show(noticeLabel, sessions.HasNotice);
            codeLabel.text = session.Code;
            pauseCodeLabel.text = $"Join code: {session.Code}";
            copyButton.text = Time.unscaledTime < copiedUntil ? "Copied!" : "Copy join code";

            if (Time.unscaledTime >= nextPingRefresh)
            {
                nextPingRefresh = Time.unscaledTime + PingRefreshInterval;
                pingLabel.text = host ? "You are the host (Forge)" : $"Spark  ·  round trip {RoundTripMs()} ms";
            }
        }

        static ulong RoundTripMs()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsConnectedClient)
                return 0;
            return nm.NetworkConfig.NetworkTransport.GetCurrentRtt(NetworkManager.ServerClientId);
        }

        static void Show(VisualElement element, bool visible) => element.EnableInClassList("hidden", !visible);

        // ------------------------------------------------------------------ input

        static bool MenuTogglePressed()
        {
            bool key = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
            bool pad = Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame;
            return key || pad;
        }

        /// <summary>Stops the local character reading input while the session menu is open.</summary>
        void SetLocalInput(bool enabled)
        {
            if (localInputEnabled == enabled)
                return;

            NetworkObject player = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClient?.PlayerObject : null;
            if (player == null)
            {
                localInputEnabled = null; // try again once the player exists
                return;
            }

            if (player.TryGetComponent(out HumanInputProvider input))
                input.enabled = enabled;
            localInputEnabled = enabled;
        }

        void OnCodeTyped(ChangeEvent<string> e)
        {
            string upper = e.newValue.ToUpperInvariant();
            if (upper != e.newValue)
                codeField.SetValueWithoutNotify(upper);
        }

        void OnCodeKeyDown(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                Join();
                e.StopPropagation();
            }
        }
    }
}
