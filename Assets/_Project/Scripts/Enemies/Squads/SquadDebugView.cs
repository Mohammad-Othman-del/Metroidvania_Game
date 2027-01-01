using System.Collections.Generic;
using System.Text;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>
    /// Shows what the squads are thinking, for testing: a label over every alerted enemy (role, target, attack turn, team move),
    /// a panel at the top left (squads, the current team move, each player's attack turns and dash memory, the test area you
    /// are in, the fight log), an X where each player's dash is predicted to land, and where each squad turret is aiming.
    /// Editor and development builds only; switched in the F1 debug panel. The text is rebuilt only when the squads think
    /// (8 times a second), never every frame. Host/offline: on the other player's machine the squads don't run.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class SquadDebugView : MonoBehaviour
    {
        const float ReferenceHeight = 1080f;
        const float LabelHeight = 2.9f;   // metres above the enemy's feet
        const int LogLines = 8;
        const float PanelWidth = 560f;

        static SquadDebugView instance;

        /// <summary>Show the squad view (debug panel switch).</summary>
        public static bool Visible { get; set; } = true;

        struct Label
        {
            public Transform Target;
            public string Text;
            public bool Below; // hangs from the ceiling: the label goes under it
        }

        struct Marker
        {
            public Vector3 Point;
            public string Text;
            public Color Color;
        }

        readonly List<Label> labels = new();
        readonly List<Marker> markers = new();
        readonly Dictionary<int, string> names = new();
        readonly StringBuilder text = new(1024);
        string panel = "";
        readonly GUIContent panelContent = new();
        float panelHeight = -1f; // measured once per new text, not every frame
        int builtTick = -1;
        bool hostView;
        GUIStyle labelStyle, belowStyle, panelStyle, markerStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            Visible = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CreateInDevelopmentBuilds()
        {
            if (!Debug.isDebugBuild || instance != null)
                return;
            var go = new GameObject("[SquadDebugView]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SquadDebugView>();
        }

        void Update()
        {
            if (!Visible)
                return;
            SquadDirector director = SquadDirector.Instance;
            hostView = director != null && director.IsRunning && director.Brain != null;
            if (!hostView)
            {
                if (builtTick != -2)
                    BuildIdle(director);
                return;
            }
            if (director.Ticks != builtTick)
                Build(director);
        }

        // ------------------------------------------------------------------ building the text (8 times a second)

        void BuildIdle(SquadDirector director)
        {
            builtTick = -2;
            labels.Clear();
            markers.Clear();
            panel = !SquadDirector.Teamwork ? "SQUADS: teamwork is OFF (F1 panel). Every enemy fights alone."
                : SquadDirector.Agents.Count == 0 ? ""
                : "SQUADS run on the host: their readout is on the host's screen.";
            panelHeight = -1f;
        }

        void Build(SquadDirector director)
        {
            builtTick = director.Ticks;
            SquadBrain brain = director.Brain;
            IReadOnlyList<SquadAgent> listed = director.Listed;
            IReadOnlyList<SquadOrder> orders = brain.Orders;
            float now = Time.time;
            SquadZone zone = ZoneInView(); // in a test area: show everything; elsewhere only squads (normal play stays clean)

            // Labels over enemies and the aim of squad turrets.
            labels.Clear();
            markers.Clear();
            int count = Mathf.Min(listed.Count, orders.Count);
            for (int i = 0; i < count; i++)
            {
                SquadAgent agent = listed[i];
                if (agent == null)
                    continue;
                SquadOrder order = orders[i];
                bool inSquad = order.Squad > 0;
                if (!inSquad && !order.Hesitate && !(agent.Alerted && zone != null))
                    continue;

                text.Clear();
                text.Append("<b>").Append(SquadRoles.ShortName(agent.Role)).Append("</b>");
                if (inSquad)
                    text.Append("  sq").Append(order.Squad);
                else
                    text.Append("  <color=#999999>alone</color>");
                if (inSquad && order.Target >= 0)
                    text.Append("  → ").Append(PlayerName(director, order.Target));
                text.Append('\n');
                if (order.Hesitate)
                    text.Append("<color=#ffd23f>HESITATE</color>");
                else if (agent.HoldsTurn)
                    text.Append("<color=#5cff5c>TURN</color>");
                else if (inSquad && agent.LastRefusal != AttackTurns.Refusal.None)
                    text.Append("<color=#aaaaaa>wait: ").Append(agent.LastRefusal).Append("</color>");
                else if (inSquad && !order.MayAttack)
                    text.Append("<color=#aaaaaa>holding back</color>");
                else if (inSquad)
                    text.Append("<color=#aaaaaa>may attack</color>");
                if (order.Move != null)
                    text.Append("\n<color=#ff7a3d>").Append(order.Move).Append("</color>");
                labels.Add(new Label
                {
                    Target = agent.transform, Text = text.ToString(), Below = agent.Role is SquadRole.Turret or SquadRole.Trapper,
                });

                if (inSquad && order.HasAim && agent.Role == SquadRole.Turret)
                    markers.Add(new Marker
                    {
                        Point = order.Aim,
                        Text = order.AimIsPrediction ? "◇ aim: landing" : "◇ aim: lead",
                        Color = order.AimIsPrediction ? new Color(1f, 0.45f, 0.2f) : new Color(1f, 0.8f, 0.4f),
                    });
            }

            // Where each player's likely dash would end (what the squad predicts), while squads matter.
            IReadOnlyList<int> squads = brain.Forming.Squads;
            IReadOnlyList<SquadPlayerView> players = brain.Players;
            if (zone != null || squads.Count > 0)
                for (int p = 0; p < players.Count; p++)
                    if (brain.TryGetLanding(players[p].Id, out Vector2 feet))
                        markers.Add(new Marker { Point = feet, Text = "X\ndash lands", Color = new Color(1f, 0.25f, 0.25f) });

            // The panel.
            if (zone == null && squads.Count == 0)
            {
                panel = "";
                panelHeight = -1f;
                return;
            }
            text.Clear();
            text.Append("<b>SQUADS</b>  teamwork ON   (F1: switch off / hide)\n");
            if (zone != null)
            {
                text.Append("<color=#ffbf59><b>").Append(zone.DisplayName).Append("</b></color>\n");
                if (!string.IsNullOrEmpty(zone.LookFor))
                    text.Append("<color=#cccccc>").Append(zone.LookFor).Append("</color>\n");
            }

            if (squads.Count == 0)
                text.Append("No squad (3+ alerted enemies close together make one).\n");
            for (int s = 0; s < squads.Count; s++)
            {
                int id = squads[s];
                int members = 0;
                for (int i = 0; i < orders.Count; i++)
                    if (orders[i].Squad == id)
                        members++;
                text.Append("Squad ").Append(id).Append(": ").Append(members).Append(" enemies   move: ");
                TeamMove move = brain.Moves.CurrentOf(id);
                if (move == null)
                    text.Append("-");
                else
                {
                    bool active = brain.Moves.IsActive(id, now);
                    text.Append("<color=#ff7a3d>").Append(move.Name).Append("</color> ")
                        .Append(active ? "" : "(signal) ")
                        .Append((now - brain.Moves.StartedAtOf(id)).ToString("0.0")).Append(" s");
                }
                text.Append('\n');
            }

            for (int p = 0; p < players.Count; p++)
            {
                SquadPlayerView player = players[p];
                AttackTurns turns = brain.Turns;
                int close = turns.CountOn(player.Id, AttackKind.Close), ranged = turns.CountOn(player.Id, AttackKind.Ranged);
                text.Append(PlayerName(director, player.Id)).Append(": turns ")
                    .Append(close).Append(" close, ").Append(ranged).Append(" ranged");
                if (player.Down) text.Append("  <color=#aaaaaa>DOWN</color>");
                if (player.Held) text.Append("  <color=#aaaaaa>HELD</color>");
                if (player.Reviving) text.Append("  <color=#ffd23f>REVIVING</color>");
                DashMemory memory = brain.Memory;
                int dashes = memory.Count(player.Id);
                text.Append("\n   dashes ").Append(dashes)
                    .Append(" (away ").Append(memory.CountOf(player.Id, DashClass.Away))
                    .Append(", towards ").Append(memory.CountOf(player.Id, DashClass.Towards))
                    .Append(", reverse ").Append(memory.CountOf(player.Id, DashClass.Against)).Append(')');
                if (dashes >= brain.Tuning.dashesToTrust)
                    text.Append("  likely: ").Append(memory.Likely(player.Id, brain.Tuning.dashesToTrust));
                text.Append('\n');
            }
            text.Append("Turns in use: ").Append(brain.Turns.Active.Count).Append('/').Append(brain.Tuning.maxTurnsTotal).Append('\n');

            text.Append("\n<b>Fight log</b>\n");
            int lines = Mathf.Min(LogLines, brain.LogCount);
            if (lines == 0)
                text.Append("<color=#999999>(nothing yet)</color>\n");
            for (int l = 0; l < lines; l++)
                AppendLog(director, brain.LogAt(l));
            panel = text.ToString();
            panelHeight = -1f;
        }

        void AppendLog(SquadDirector director, in SquadLogEntry e)
        {
            text.Append("<color=#999999>").Append(e.Time.ToString("0.0")).Append("</color>  ");
            switch (e.Kind)
            {
                case SquadLogEntry.Type.Formed:
                    text.Append("squad ").Append(e.Squad).Append(" formed (").Append(e.Value).Append(')');
                    break;
                case SquadLogEntry.Type.Broken:
                    text.Append("squad ").Append(e.Squad).Append(e.Value == 1 ? " broke: killed down, survivors hesitate" : " broke");
                    break;
                case SquadLogEntry.Type.Alerted:
                    text.Append(EnemyName(e.Enemy)).Append(" alerted to ").Append(PlayerName(director, e.Player));
                    break;
                case SquadLogEntry.Type.TurnGiven:
                    text.Append(EnemyName(e.Enemy)).Append(" <color=#5cff5c>gets a turn</color> on ").Append(PlayerName(director, e.Player));
                    break;
                case SquadLogEntry.Type.TurnReturned:
                    text.Append(EnemyName(e.Enemy)).Append(" gives its turn back");
                    break;
                case SquadLogEntry.Type.TurnTimedOut:
                    text.Append(EnemyName(e.Enemy)).Append(" <color=#ffd23f>turn timed out</color>");
                    break;
                case SquadLogEntry.Type.MoveSignal:
                case SquadLogEntry.Type.MoveStarted:
                    text.Append("<color=#ff7a3d>").Append(e.Text).Append("</color> signalled by ").Append(EnemyName(e.Enemy));
                    if (e.Player >= 0)
                        text.Append(" on ").Append(PlayerName(director, e.Player));
                    break;
                case SquadLogEntry.Type.MoveStopped:
                    text.Append("move over: ").Append(e.Text);
                    break;
            }
            text.Append('\n');
        }

        string EnemyName(int id)
        {
            if (id < 0)
                return "-";
            if (names.TryGetValue(id, out string name))
                return name;
            foreach (SquadAgent agent in SquadDirector.Agents)
                if (agent != null && agent.Id == id)
                {
                    name = Clean(agent.name);
                    names[id] = name;
                    return name;
                }
            return "(gone)";
        }

        string PlayerName(SquadDirector director, int id)
        {
            if (id < 0)
                return "-";
            if (names.TryGetValue(id, out string name))
                return name;
            Health health = director.PlayerById(id);
            if (health == null)
                return "?";
            name = Clean(health.name);
            names[id] = name;
            return name;
        }

        static string Clean(string name) => name.Replace("(Clone)", "").Trim();

        static SquadZone ZoneInView()
        {
            Camera cam = Camera.main;
            if (cam == null)
                return null;
            Vector3 p = cam.transform.position;
            return SquadZone.At(new Vector3(p.x, p.y, 0f));
        }

        // ------------------------------------------------------------------ drawing (only draws the cached text)

        void OnGUI()
        {
            if (!Visible || Event.current.type != EventType.Repaint || panel.Length == 0 && labels.Count == 0 && markers.Count == 0)
                return;
            CreateStyles();
            Camera cam = Camera.main;
            float scale = Mathf.Max(Screen.height / ReferenceHeight, 0.6f);

            if (cam != null)
            {
                Matrix4x4 old = GUI.matrix;
                for (int i = 0; i < labels.Count; i++)
                {
                    Label label = labels[i];
                    if (label.Target == null || !label.Target.gameObject.activeInHierarchy)
                        continue;
                    if (label.Below)
                        DrawAt(cam, label.Target.position + Vector3.down * 1.2f, label.Text, belowStyle, Color.white, scale, 70f, above: false);
                    else
                        DrawAt(cam, label.Target.position + Vector3.up * LabelHeight, label.Text, labelStyle, Color.white, scale, 70f, above: true);
                }
                for (int i = 0; i < markers.Count; i++)
                    DrawAt(cam, markers[i].Point, markers[i].Text, markerStyle, markers[i].Color, scale, 50f, above: false);
                GUI.matrix = old;
            }

            if (panel.Length > 0)
            {
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
                if (panelHeight < 0f)
                {
                    panelContent.text = panel;
                    panelHeight = panelStyle.CalcHeight(panelContent, PanelWidth);
                }
                var rect = new Rect(16f, 16f, PanelWidth, panelHeight);
                GUI.Box(rect, GUIContent.none);
                GUI.Label(rect, panel, panelStyle);
                GUI.matrix = Matrix4x4.identity;
            }
        }

        /// <summary>Text at a point in the world: <paramref name="above"/> = its bottom on the point, else centred on it.</summary>
        static void DrawAt(Camera cam, Vector3 world, string content, GUIStyle style, Color color, float scale, float height, bool above)
        {
            Vector3 screen = cam.WorldToScreenPoint(world);
            if (screen.z <= 0f)
                return;
            float x = screen.x / scale, y = (Screen.height - screen.y) / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var rect = new Rect(x - 110f, above ? y - height : y - 11f, 220f, height); // otherwise the first line sits on the point
            Color before = GUI.color;
            GUI.color = color;
            GUI.Label(rect, content, style);
            GUI.color = before;
        }

        void CreateStyles()
        {
            if (labelStyle != null)
                return;
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14, alignment = TextAnchor.LowerCenter, richText = true, wordWrap = false,
                normal = { textColor = Color.white },
            };
            belowStyle = new GUIStyle(labelStyle) { alignment = TextAnchor.UpperCenter };
            markerStyle = new GUIStyle(labelStyle) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
            panelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15, richText = true, wordWrap = true, padding = new RectOffset(10, 10, 8, 8),
                normal = { textColor = Color.white },
            };
        }
    }
}
