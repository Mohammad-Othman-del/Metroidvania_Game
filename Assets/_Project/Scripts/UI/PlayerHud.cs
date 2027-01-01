using System.Collections.Generic;
using Metroidvania.Abilities;
using Metroidvania.Combat;
using Metroidvania.Player;
using Metroidvania.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Metroidvania.UI
{
    /// <summary>
    /// In-game HUD for the local player: health pips (top left, GDD section 6), a revive bar above
    /// every downed player, a "you're down" / "partner down" message, and the fade to black around
    /// respawning or between rooms. Also the team's scrap (top right), the arena's wave banner, and a line near the bottom
    /// for what Interact does here and short messages about the partner. Follows whichever character this machine controls, offline and online.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class PlayerHud : MonoBehaviour
    {
        const float SearchInterval = 0.25f;
        const long LostPipFlashMs = 180;
        const float FadeSeconds = 0.35f;   // matches the .fade transition in PlayerHud.uss
        const float MarkerHeight = 2.6f;   // metres above a downed player's feet
        const long ToastMs = 4500;         // how long "ability unlocked" stays up

        VisualElement root;
        VisualElement healthRow;
        VisualElement chargeBar;
        VisualElement chargeFill;
        VisualElement fade;
        VisualElement markers;
        VisualElement centerMessage;
        VisualElement toast;
        AbilityUnlocks unlocks;
        IVisualElementScheduledItem hideToast;
        Label characterLabel;
        Label centerTitle;
        Label centerDetail;
        Label scrapLabel;
        Label arenaLabel;
        Label hintLabel;
        readonly List<VisualElement> pips = new();

        Health health;
        PlayerLife life;
        ChargeMeter charge;
        float nextSearch;
        bool respawnDark;
        readonly List<PlayerLife> allPlayers = new();
        readonly Dictionary<PlayerLife, VisualElement> markerFor = new();

        void OnEnable()
        {
            root = GetComponent<UIDocument>().rootVisualElement;
            healthRow = root.Q("health-row");
            chargeBar = root.Q("charge-bar");
            chargeFill = root.Q("charge-fill");
            fade = root.Q("fade");
            markers = root.Q("markers");
            centerMessage = root.Q("center-message");
            toast = root.Q("toast");
            unlocks = AbilityUnlocks.Instance;
            unlocks.Announced += OnAbilityAnnounced;
            characterLabel = root.Q<Label>("character-label");
            centerTitle = root.Q<Label>("center-title");
            centerDetail = root.Q<Label>("center-detail");
            scrapLabel = root.Q<Label>("scrap-label");
            arenaLabel = root.Q<Label>("arena-label");
            hintLabel = root.Q<Label>("hint-label");
            Bench.Rested += OnRested;
            ScrapField.TotalChanged += OnScrapChanged;
            OnScrapChanged(ScrapField.Total);
            Bind(null);
        }

        void OnDisable()
        {
            ScrapField.TotalChanged -= OnScrapChanged;
            Bench.Rested -= OnRested;
            if (unlocks != null)
                unlocks.Announced -= OnAbilityAnnounced;
            Bind(null);
        }

        /// <summary>"SPARK LEARNED POWER SURGE" with the ability's description, for a few seconds.</summary>
        void OnAbilityAnnounced(AbilityDefinition ability) =>
            ShowToast($"{ability.owner.ToString().ToUpperInvariant()} LEARNED {ability.displayName.ToUpperInvariant()}", ability.description);

        void OnRested(bool saved) => ShowToast(saved ? "GAME SAVED" : "THE GAME COULD NOT BE SAVED",
            saved ? "Health restored. You come back here." : "Health restored, but the save file can't be written. Is the disk full?");

        void ShowToast(string title, string detail)
        {
            toast.Q<Label>("toast-title").text = title;
            toast.Q<Label>("toast-detail").text = detail;
            toast.RemoveFromClassList("hidden");
            hideToast?.Pause();
            hideToast = toast.schedule.Execute(() => toast.AddToClassList("hidden"));
            hideToast.ExecuteLater(ToastMs);
        }

        void Update()
        {
            if (Time.unscaledTime >= nextSearch)
            {
                nextSearch = Time.unscaledTime + SearchInterval;
                allPlayers.Clear();
                allPlayers.AddRange(FindObjectsByType<PlayerLife>(FindObjectsSortMode.None));
                if (life == null || !life.isActiveAndEnabled || !life.Controller.isActiveAndEnabled)
                    Bind(FindLocalPlayer());
            }

            UpdateMarkers();
            UpdateCenterMessage();
            if (arenaLabel != null)
                arenaLabel.text = CombatArena.Current != null ? CombatArena.Current.Banner : "";
            RoomManager rooms = RoomManager.Instance;
            scrapLabel?.EnableInClassList("hidden", rooms != null && !rooms.Playing); // on the title screen there is nothing to count yet
            fade.EnableInClassList("fade--on", respawnDark || (rooms != null && rooms.ScreenDark));
            if (hintLabel != null)
                hintLabel.text = Hint(rooms);
        }

        /// <summary>The most important thing to say right now, or nothing.</summary>
        string Hint(RoomManager rooms)
        {
            if (rooms != null && rooms.Notice.Length > 0)
                return rooms.Notice;
            if (PlayerLeash.PullIn > 0f)
                return $"TOO FAR FROM YOUR PARTNER  {Mathf.CeilToInt(PlayerLeash.PullIn)}";
            return life != null && life.Controller.Nearby != null ? $"E / LT   {life.Controller.Nearby.Prompt}" : "";
        }

        void OnScrapChanged(int total)
        {
            if (scrapLabel != null)
                scrapLabel.text = $"SCRAP  {total}";
        }

        /// <summary>The character this machine controls: its controller is the only enabled one.</summary>
        PlayerLife FindLocalPlayer()
        {
            foreach (PlayerLife player in allPlayers)
                if (player != null && player.Controller.isActiveAndEnabled)
                    return player;
            return null;
        }

        void Bind(PlayerLife newLife)
        {
            if (health != null)
                health.Changed -= OnHealthChanged;
            if (life != null)
                life.StateChanged -= OnLifeStateChanged;
            if (charge != null)
                charge.Changed -= OnChargeChanged;

            life = newLife;
            health = newLife != null ? newLife.Health : null;
            charge = newLife != null ? newLife.GetComponent<ChargeMeter>() : null;
            if (charge != null)
                charge.Changed += OnChargeChanged;

            if (health != null)
                health.Changed += OnHealthChanged;
            if (life != null)
                life.StateChanged += OnLifeStateChanged;

            if (healthRow == null)
                return;
            respawnDark = false;
            healthRow.visible = health != null;
            characterLabel.text = health != null ? CharacterName(health.gameObject) : "";
            if (health != null)
                RebuildPips(health.Current, health.Max);

            chargeBar.visible = charge != null;
            RebuildChargeTicks();
            OnChargeChanged(charge != null ? charge.Current : 0, charge != null ? charge.Max : 1);
        }

        // ------------------------------------------------------------------ charge meter

        void OnChargeChanged(int current, int max)
        {
            chargeFill.style.width = Length.Percent(100f * current / Mathf.Max(1, max));
            chargeBar.EnableInClassList("charge-bar--ready", charge != null && charge.CanAffordHeal);
        }

        /// <summary>A mark at every heal's worth of charge, so you can see how many heals are stored.</summary>
        void RebuildChargeTicks()
        {
            chargeBar.Query(className: "charge-tick").ForEach(t => t.RemoveFromHierarchy());
            if (charge == null)
                return;
            for (int amount = charge.HealCost; amount < charge.Max; amount += charge.HealCost)
            {
                var tick = new VisualElement { pickingMode = PickingMode.Ignore };
                tick.AddToClassList("charge-tick");
                tick.style.left = Length.Percent(100f * amount / charge.Max);
                chargeBar.Add(tick);
            }
        }

        // ------------------------------------------------------------------ health pips

        void OnHealthChanged(int current, int max)
        {
            if (pips.Count != max)
            {
                RebuildPips(current, max);
                return;
            }

            for (int i = 0; i < pips.Count; i++)
            {
                VisualElement pip = pips[i];
                bool full = i < current;
                if (pip.ClassListContains("pip--full") && !full)
                {
                    // Just lost this pip: pop it red for a moment.
                    pip.AddToClassList("pip--lost");
                    pip.schedule.Execute(() => pip.RemoveFromClassList("pip--lost")).ExecuteLater(LostPipFlashMs);
                }
                pip.EnableInClassList("pip--full", full);
            }
        }

        void RebuildPips(int current, int max)
        {
            healthRow.Clear();
            pips.Clear();
            for (int i = 0; i < max; i++)
            {
                var pip = new VisualElement { pickingMode = PickingMode.Ignore };
                pip.AddToClassList("pip");
                pip.EnableInClassList("pip--full", i < current);
                healthRow.Add(pip);
                pips.Add(pip);
            }
        }

        // ------------------------------------------------------------------ respawn fade

        void OnLifeStateChanged(LifeState previous, LifeState next)
        {
            if (next == LifeState.Respawning)
            {
                // Fade to black so the screen is dark right as the player is moved.
                long delayMs = (long)(Mathf.Max(0f, life.RespawnDelay - FadeSeconds) * 1000f);
                fade.schedule.Execute(() =>
                {
                    if (life != null && life.State == LifeState.Respawning)
                        respawnDark = true;
                }).ExecuteLater(delayMs);
            }
            else if (next == LifeState.Alive)
            {
                respawnDark = false;
            }
        }

        // ------------------------------------------------------------------ downed / revive

        void UpdateMarkers()
        {
            Camera cam = Camera.main;
            if (root.panel == null)
                return;
            foreach (PlayerLife player in allPlayers)
            {
                if (player == null)
                    continue;
                bool show = player.State == LifeState.Downed && cam != null;
                VisualElement marker = GetMarker(player);
                marker.EnableInClassList("hidden", !show);
                if (!show)
                    continue;

                Vector3 screen = cam.WorldToScreenPoint(player.transform.position + Vector3.up * MarkerHeight);
                Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
                marker.style.left = panelPos.x;
                marker.style.top = panelPos.y;

                marker.Q<Label>().text = $"DOWN  {SecondsLeft(player)}";
                marker.Q(className: "revive-fill").style.width = Length.Percent(player.ReviveProgress * 100f);
            }

            // Drop markers of players that left.
            var gone = new List<PlayerLife>();
            foreach (var pair in markerFor)
                if (pair.Key == null || !allPlayers.Contains(pair.Key))
                    gone.Add(pair.Key);
            foreach (PlayerLife player in gone)
            {
                markerFor[player].RemoveFromHierarchy();
                markerFor.Remove(player);
            }
        }

        VisualElement GetMarker(PlayerLife player)
        {
            if (markerFor.TryGetValue(player, out VisualElement marker))
                return marker;

            marker = new VisualElement { pickingMode = PickingMode.Ignore };
            marker.AddToClassList("revive-marker");
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList("revive-label");
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("revive-bar");
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("revive-fill");
            bar.Add(fill);
            marker.Add(label);
            marker.Add(bar);
            markers.Add(marker);
            markerFor[player] = marker;
            return marker;
        }

        void UpdateCenterMessage()
        {
            string title = null, detail = null;

            if (life != null && life.State == LifeState.Downed)
            {
                title = "YOU'RE DOWN";
                detail = $"Your partner can revive you. Respawning in {SecondsLeft(life)} s";
            }
            else if (life != null && life.State == LifeState.Alive)
            {
                foreach (PlayerLife other in allPlayers)
                {
                    if (other == null || other == life || other.State != LifeState.Downed)
                        continue;
                    title = "PARTNER DOWN";
                    detail = $"Stand next to them to revive ({SecondsLeft(other)} s left)";
                    break;
                }
            }

            centerMessage.EnableInClassList("hidden", title == null);
            if (title != null)
            {
                centerTitle.text = title;
                centerDetail.text = detail;
            }
        }

        static int SecondsLeft(PlayerLife player) =>
            Mathf.Max(0, Mathf.CeilToInt((float)(player.DownedUntil - DamageSystem.SharedTime)));

        static string CharacterName(GameObject go)
        {
            string name = go.name.Replace("(Clone)", "");
            int bracket = name.IndexOf('[');
            if (bracket >= 0)
                name = name.Substring(0, bracket);
            return name.Trim().ToUpperInvariant();
        }
    }
}
