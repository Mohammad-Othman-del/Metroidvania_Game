using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace Metroidvania.Network
{
    /// <summary>
    /// Creates and joins online sessions through Unity Gaming Services (Lobby + Relay, via the
    /// Multiplayer Services "Sessions" API). The host gets a short join code to send to their partner;
    /// Relay means nobody needs to open ports. Creating or joining also starts Netcode
    /// (host or client) on the scene's NetworkManager automatically.
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    public class SessionService : MonoBehaviour
    {
        public const int MaxPlayers = 2;

        const string HostLeftReason = "The host left the game.";
        const string HostQuitReason = "The host closed the game.";
        const float NoticeDuration = 5f;
        const int ReasonSendDelayMs = 300; // lets the "host left" message reach the client before shutting down

        [Tooltip("Seconds without hearing from the other side before the connection counts as lost. " +
                 "Lower notices dropouts sooner but forgives fewer lag spikes.")]
        [SerializeField, Min(2f)] float disconnectTimeout = 10f;

        NetworkManager networkManager;
        bool leavingOnPurpose;
        float noticeUntil;

        public ISession Session { get; private set; }
        public bool Busy { get; private set; }
        public string Status { get; private set; } = "";
        public bool InSession => Session != null;

        /// <summary>True when the last host/join/leave attempt failed; <see cref="Status"/> then explains why.</summary>
        public bool LastActionFailed { get; private set; }

        /// <summary>Short message about something that just happened during a session (e.g. "Partner joined").</summary>
        public string Notice { get; private set; } = "";

        public bool HasNotice => Time.unscaledTime < noticeUntil;

        /// <summary>Host: a partner is connected. Client: still connected to the host.</summary>
        public bool PartnerConnected =>
            networkManager != null && networkManager.IsListening &&
            (networkManager.IsServer ? networkManager.ConnectedClientsIds.Count >= 2 : networkManager.IsConnectedClient);

        /// <summary>Raised when a session starts or ends.</summary>
        public event Action SessionChanged;

        NetworkCombatBridge combatBridge;

        void Awake()
        {
            networkManager = GetComponent<NetworkManager>();
            // Combat asks this bridge who detects and applies hits while a session runs.
            combatBridge = new NetworkCombatBridge(networkManager);
            Metroidvania.Combat.DamageSystem.Network = combatBridge;
            NetworkWorldBridge.Register(networkManager); // gates and ability unlocks go through the host too
            if (TryGetComponent(out UnityTransport transport))
                transport.DisconnectTimeoutMS = Mathf.RoundToInt(disconnectTimeout * 1000f);
        }

        void OnEnable()
        {
            networkManager.OnClientConnectedCallback += OnClientConnected;
            networkManager.OnClientDisconnectCallback += OnClientDisconnected;
            networkManager.OnClientStopped += OnNetcodeStopped;
        }

        void OnDestroy()
        {
            if (Metroidvania.Combat.DamageSystem.Network == combatBridge)
                Metroidvania.Combat.DamageSystem.Network = null;
            NetworkWorldBridge.Unregister(networkManager);
        }

        void OnDisable()
        {
            if (networkManager == null)
                return;
            networkManager.OnClientConnectedCallback -= OnClientConnected;
            networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            networkManager.OnClientStopped -= OnNetcodeStopped;
        }

        public Task HostAsync() => RunAsync("Creating session...", async () =>
        {
            var options = new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = true }.WithRelayNetwork();
            SetSession(await MultiplayerService.Instance.CreateSessionAsync(options));
            Status = $"Hosting. Join code: {Session.Code}";
        });

        public Task JoinAsync(string code) => RunAsync("Joining...", async () =>
        {
            if (string.IsNullOrWhiteSpace(code))
                throw new ArgumentException("Enter the host's join code first.");

            SetSession(await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant()));
            Status = $"Joined session {Session.Code}";
        });

        public Task LeaveAsync() => RunAsync("Leaving...", async () =>
        {
            ISession session = Session;
            leavingOnPurpose = true;
            try
            {
                if (TellClientsHostIsLeaving(HostLeftReason))
                    await Task.Delay(ReasonSendDelayMs);

                SetSession(null);
                if (session != null)
                    await session.LeaveAsync(); // shuts Netcode down too (and deletes the session if we host)
            }
            finally
            {
                leavingOnPurpose = false;
            }
            Status = "";
        });

        async void OnApplicationQuit()
        {
            // Leave cleanly so the partner is told right away instead of timing out.
            if (Session == null)
                return;

            leavingOnPurpose = true;
            TellClientsHostIsLeaving(HostQuitReason);
            try { await Session.LeaveAsync(); }
            catch (Exception) { /* quitting anyway */ }
        }

        // ------------------------------------------------------------------ connection events

        void OnClientConnected(ulong clientId)
        {
            if (networkManager.IsServer && clientId != NetworkManager.ServerClientId)
                ShowNotice("Partner joined.");
        }

        void OnClientDisconnected(ulong clientId)
        {
            if (leavingOnPurpose || !networkManager.IsServer || clientId == NetworkManager.ServerClientId)
                return;

            // Host side: the partner left or dropped. Keep the session open so they can come back.
            ShowNotice("Your partner left. They can rejoin with the same code.");
            _ = FreePartnerSlotAsync();
        }

        /// <summary>Netcode stopped on this machine. If we didn't ask for it, the connection was lost or the host left.</summary>
        void OnNetcodeStopped(bool wasHost)
        {
            if (leavingOnPurpose || Session == null)
                return;

            string reason = networkManager.DisconnectReason;
            string message = wasHost
                ? "Lost connection to the online service. The session has ended."
                : IsUsefulReason(reason) ? reason : "Lost connection to the host.";
            _ = EndSessionAfterDisconnectAsync(message);
        }

        /// <summary>Host only: disconnects every client with a reason they will see. Returns true if anyone was told.</summary>
        bool TellClientsHostIsLeaving(string reason)
        {
            if (networkManager == null || !networkManager.IsServer)
                return false;

            bool told = false;
            foreach (ulong clientId in new System.Collections.Generic.List<ulong>(networkManager.ConnectedClientsIds))
            {
                if (clientId == NetworkManager.ServerClientId)
                    continue;
                networkManager.DisconnectClient(clientId, reason);
                told = true;
            }
            return told;
        }

        /// <summary>
        /// If the partner crashed instead of leaving, the lobby still counts them for a while, so a
        /// rejoin would be refused as "full". Remove anyone who is no longer connected.
        /// </summary>
        async Task FreePartnerSlotAsync()
        {
            ISession session = Session;
            if (session == null || !session.IsHost || networkManager.ConnectedClientsIds.Count > 1)
                return;

            IHostSession host = session.AsHost();
            string myId = session.CurrentPlayer?.Id;
            foreach (IPlayer player in new System.Collections.Generic.List<IPlayer>(host.Players))
            {
                if (player.Id == myId)
                    continue;
                try { await host.RemovePlayerAsync(player.Id); }
                catch (Exception e) { Debug.Log($"[SessionService] Partner already gone from the lobby: {e.Message}"); }
            }
        }

        async Task EndSessionAfterDisconnectAsync(string message)
        {
            ISession session = Session;
            if (session == null)
                return;

            SetSession(null);
            Status = message;
            LastActionFailed = true;

            // Best-effort cleanup of our lobby membership; the connection is already gone.
            try { await session.LeaveAsync(); }
            catch (Exception e) { Debug.Log($"[SessionService] Cleanup after disconnect: {e.Message}"); }
        }

        void ShowNotice(string message)
        {
            Notice = message;
            noticeUntil = Time.unscaledTime + NoticeDuration;
        }

        static bool IsUsefulReason(string reason) =>
            !string.IsNullOrEmpty(reason) && !reason.StartsWith("Client-", StringComparison.Ordinal);

        // ------------------------------------------------------------------ internals

        async Task RunAsync(string status, Func<Task> action)
        {
            if (Busy)
                return;

            Busy = true;
            LastActionFailed = false;
            Status = status;
            try
            {
                await EnsureSignedInAsync();
                await action();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                LastActionFailed = true;
                Status = FriendlyError(e);
            }
            finally
            {
                Busy = false;
            }
        }

        static async Task EnsureSignedInAsync()
        {
            if (UnityServices.State == ServicesInitializationState.Uninitialized)
            {
                var options = new InitializationOptions().SetProfile(ProfileName());
                await UnityServices.InitializeAsync(options);
            }

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        /// <summary>Turns service exceptions into a sentence a player can act on. Full details still go to the Console.</summary>
        static string FriendlyError(Exception error)
        {
            for (Exception e = error; e != null; e = e.InnerException)
            {
                switch (e)
                {
                    case ArgumentException:
                        return e.Message;

                    case Unity.Services.Lobbies.LobbyServiceException lobby:
                        switch (lobby.Reason)
                        {
                            case Unity.Services.Lobbies.LobbyExceptionReason.LobbyNotFound:
                            case Unity.Services.Lobbies.LobbyExceptionReason.InvalidJoinCode:
                            case Unity.Services.Lobbies.LobbyExceptionReason.EntityNotFound:
                                return "No game found with that code. Check it and try again.";
                            case Unity.Services.Lobbies.LobbyExceptionReason.LobbyFull:
                                return "That game is already full.";
                            case Unity.Services.Lobbies.LobbyExceptionReason.LobbyLocked:
                            case Unity.Services.Lobbies.LobbyExceptionReason.Locked:
                                return "That game is not accepting players right now.";
                            case Unity.Services.Lobbies.LobbyExceptionReason.RateLimited:
                                return "Too many attempts. Wait a few seconds and try again.";
                            case Unity.Services.Lobbies.LobbyExceptionReason.NetworkError:
                                return "Couldn't reach Unity's servers. Check your internet connection.";
                        }
                        break;

                    case AuthenticationException:
                        return "Couldn't sign in to Unity services. Check your internet connection.";

                    case SessionException session:
                        switch (session.Error)
                        {
                            case SessionError.SessionNotFound:
                            case SessionError.NotInLobby:
                                return "No game found with that code. Check it and try again.";
                            case SessionError.RateLimitExceeded:
                                return "Too many attempts. Wait a few seconds and try again.";
                            case SessionError.QoSMeasurementFailed:
                            case SessionError.NetworkSetupFailed:
                            case SessionError.NetworkManagerStartFailed:
                                return "Couldn't set up the connection. Check your internet and try again.";
                        }
                        break;
                }
            }

            return $"Something went wrong: {error.Message}";
        }

        void SetSession(ISession session)
        {
            if (Session != null)
            {
                Session.RemovedFromSession -= OnSessionEnded;
                Session.Deleted -= OnSessionEnded;
            }

            Session = session;

            if (Session != null)
            {
                Session.RemovedFromSession += OnSessionEnded;
                Session.Deleted += OnSessionEnded;
            }

            SessionChanged?.Invoke();
        }

        /// <summary>The session was deleted (the host left) or we were removed from it.</summary>
        void OnSessionEnded()
        {
            if (leavingOnPurpose)
                return;
            _ = EndSessionAfterDisconnectAsync("The host ended the session.");
        }

        /// <summary>
        /// Each running copy of the game needs its own anonymous sign-in, otherwise two copies on one
        /// PC look like the same player and the second can't join. Pass "-profile name" on the command
        /// line to choose one explicitly.
        /// </summary>
        static string ProfileName()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-profile")
                    return Sanitize(args[i + 1]);

#if UNITY_EDITOR
            // Every Multiplayer Play Mode player runs from its own project folder.
            return "editor_" + StableHash(Application.dataPath).ToString("x8");
#else
            return "build_" + System.Diagnostics.Process.GetCurrentProcess().Id;
#endif
        }

        // Profile names: letters, digits, '-' and '_', at most 30 characters.
        static string Sanitize(string value)
        {
            var chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '-' && chars[i] != '_')
                    chars[i] = '_';
            string clean = new string(chars);
            return clean.Length > 30 ? clean.Substring(0, 30) : clean;
        }

        static uint StableHash(string text)
        {
            uint hash = 2166136261; // FNV-1a: same result on every run, unlike string.GetHashCode
            foreach (char c in text)
                hash = (hash ^ c) * 16777619;
            return hash;
        }
    }
}
