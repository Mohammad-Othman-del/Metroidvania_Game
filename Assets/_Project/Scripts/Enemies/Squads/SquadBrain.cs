using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>
    /// Everything a squad decides, in plain C# so it can be tested without a scene: who is in a squad, passing on alerts,
    /// targets, positions, aims, team moves and attack turns. <see cref="SquadDirector"/> fills in what the enemies and players
    /// look like about 8 times a second (<see cref="Think"/>) and hands each enemy its <see cref="SquadOrder"/>.
    /// Enemies outside a squad get <see cref="SquadOrder.Alone"/> and behave exactly as they did before squads existed.
    /// Each enemy still moves, warns and attacks with its own code.
    /// </summary>
    public sealed class SquadBrain
    {
        const int LogSize = 14;

        readonly SquadTuning tuning;
        readonly System.Random random;

        readonly List<SquadMemberView> members = new();
        readonly List<SquadPlayerView> players = new();
        readonly List<SquadOrder> orders = new();
        readonly Dictionary<int, int> memberIndex = new();  // enemy id -> index
        readonly Dictionary<int, int> playerIndex = new();  // player id -> index
        readonly List<SquadCandidate> candidates = new();
        readonly Dictionary<int, int> lastTarget = new();   // enemy id -> player id
        readonly Dictionary<int, Alert> alerts = new();     // enemy id -> when it will be told
        readonly HashSet<long> knows = new();                // (squad, player) pairs
        readonly List<int> squad = new();
        readonly List<int> known = new();
        readonly List<int> previous = new();
        readonly List<int> scratch = new();
        int[] targets = new int[16];
        int[] load = new int[4];
        readonly System.Comparison<int> byId;

        readonly SquadLogEntry[] log = new SquadLogEntry[LogSize];
        int logCount, logNext;

        readonly Dictionary<int, AimPlan> aimPlans = new(); // turret id -> its aim for the shot it has a turn for
        readonly HashSet<int> forcePrediction = new();      // turrets in a dash trap: their next shot predicts if it may
        readonly TeamMoveContext moveContext = new();
        readonly Dictionary<int, Vector2> landings = new();  // player id -> where their likely dash would end (debug view)

        struct Alert
        {
            public float At;
            public int Player;
        }

        struct AimPlan
        {
            public bool Predict;
            public Vector2 Point; // the middle of the body there
        }

        public SquadBrain(SquadTuning tuning, int seed = 12345)
        {
            this.tuning = tuning;
            random = new System.Random(seed);
            Forming = new SquadForming(tuning);
            Turns = new AttackTurns(tuning);
            Positions = new SquadPositions(tuning);
            Memory = new DashMemory(tuning.dashMemory);
            Chooser = new PredictionChooser();
            Moves = new TeamMoveDirector(this);
            byId = (a, b) => members[a].Id.CompareTo(members[b].Id);
        }

        public SquadForming Forming { get; }
        public AttackTurns Turns { get; }
        public SquadPositions Positions { get; }
        public DashMemory Memory { get; }
        public PredictionChooser Chooser { get; }
        public TeamMoveDirector Moves { get; }

        internal List<SquadOrder> OrderList => orders;

        /// <summary>Walls and floor ends for the predictions. The game gives it physics; tests an open floor or a fake.</summary>
        public ILandingProbe Probe { get; set; } = new OpenFloor();
        public SquadTuning Tuning => tuning;
        public float Now { get; private set; }

        /// <summary>Orders from the last <see cref="Think"/>, in the same order as the members given to it.</summary>
        public IReadOnlyList<SquadOrder> Orders => orders;
        public IReadOnlyList<SquadMemberView> Members => members;
        public IReadOnlyList<SquadPlayerView> Players => players;

        public int IndexOfMember(int enemyId) => memberIndex.TryGetValue(enemyId, out int i) ? i : -1;
        public int IndexOfPlayer(int playerId) => playerIndex.TryGetValue(playerId, out int i) ? i : -1;

        /// <summary>Does this squad know where this player is (one of its members sees them)?</summary>
        public bool Knows(int squadId, int playerId) => squadId > 0 && knows.Contains(Key(squadId, playerId));

        // ------------------------------------------------------------------ thinking

        public void Think(float now, IReadOnlyList<SquadMemberView> memberViews, IReadOnlyList<SquadPlayerView> playerViews)
        {
            Now = now;
            Copy(memberViews, playerViews);
            DropTurnsNobodyCanUse(now);

            candidates.Clear();
            foreach (SquadMemberView m in members)
                candidates.Add(new SquadCandidate
                {
                    Id = m.Id, Position = m.Position, Zone = m.Zone, Alerted = m.Alerted, Alive = m.Alive, CanJoin = m.Role != SquadRole.None,
                });
            Forming.Update(candidates, now);
            foreach (SquadEvent e in Forming.Events)
                Log(e.Kind == SquadEvent.Type.Formed ? SquadLogEntry.Type.Formed : SquadLogEntry.Type.Broken, e.Squad, -1, -1,
                    e.Kind == SquadEvent.Type.Formed ? e.Size : e.Killed ? 1 : 0);

            orders.Clear();
            for (int i = 0; i < members.Count; i++)
            {
                SquadOrder order = SquadOrder.Alone;
                order.Squad = Forming.SquadOf(i);
                order.Hesitate = Forming.IsHesitating(members[i].Id, now); // also after its squad broke
                orders.Add(order);
            }

            PassOnAlerts(now);

            landings.Clear();
            for (int p = 0; p < players.Count; p++)
                if (!players[p].Down)
                    landings[players[p].Id] = PredictedLanding(p);

            knows.Clear();
            forcePrediction.Clear();
            Positions.BeginTick();
            Moves.BeginTick();
            foreach (int id in Forming.Squads)
                PlanSquad(id, now);
            Positions.EndTick();
            Moves.EndTick(now);

            lastTarget.Clear();
            for (int i = 0; i < members.Count; i++)
                if (orders[i].Target >= 0)
                    lastTarget[members[i].Id] = orders[i].Target;
        }

        void Copy(IReadOnlyList<SquadMemberView> memberViews, IReadOnlyList<SquadPlayerView> playerViews)
        {
            members.Clear();
            memberIndex.Clear();
            for (int i = 0; i < memberViews.Count; i++)
            {
                members.Add(memberViews[i]);
                memberIndex[memberViews[i].Id] = i;
            }
            players.Clear();
            playerIndex.Clear();
            for (int i = 0; i < playerViews.Count; i++)
            {
                players.Add(playerViews[i]);
                playerIndex[playerViews[i].Id] = i;
            }
            if (targets.Length < members.Count)
                targets = new int[Mathf.Max(members.Count, targets.Length * 2)];
            if (load.Length < players.Count)
                load = new int[players.Count];
        }

        /// <summary>Never keeps a dead or removed enemy's turn, or a turn on a player who is down or gone.</summary>
        void DropTurnsNobodyCanUse(float now)
        {
            scratch.Clear();
            foreach (AttackTurns.Turn t in Turns.Active)
            {
                int i = IndexOfMember(t.Enemy);
                if (i < 0 || !members[i].Alive)
                    scratch.Add(t.Enemy);
                else if (now - t.GivenAt >= tuning.turnTimeout)
                {
                    scratch.Add(t.Enemy);
                    Log(SquadLogEntry.Type.TurnTimedOut, -1, t.Enemy, t.Player, 0);
                }
            }
            foreach (int enemy in scratch)
                Turns.Release(enemy, now);
            scratch.Clear();
            foreach (AttackTurns.Turn t in Turns.Active)
            {
                int p = IndexOfPlayer(t.Player);
                if ((p < 0 || players[p].Down) && !scratch.Contains(t.Player))
                    scratch.Add(t.Player);
            }
            foreach (int player in scratch)
                Turns.ForgetPlayer(player);
        }

        /// <summary>
        /// When one enemy of a group that could form a squad notices a player, the others notice them a moment later.
        /// Fixed enemies still need a clear line: their own code checks that when told (<see cref="EnemyBase.Alert"/>).
        /// </summary>
        void PassOnAlerts(float now)
        {
            for (int i = 0; i < members.Count; i++)
            {
                SquadMemberView m = members[i];
                int group = Forming.GroupOf(i);
                if (group < 0 || m.Alerted)
                {
                    alerts.Remove(m.Id);
                    continue;
                }
                int size = 0, seen = -1;
                for (int j = 0; j < members.Count; j++)
                {
                    if (Forming.GroupOf(j) != group)
                        continue;
                    size++;
                    if (seen < 0 && members[j].Alerted && members[j].Sensed >= 0 && IsUp(members[j].Sensed))
                        seen = members[j].Sensed;
                }
                if (seen < 0 || size < tuning.minSquadSize)
                {
                    alerts.Remove(m.Id); // fewer than a squad: nobody is told, as before squads existed
                    continue;
                }
                if (!alerts.TryGetValue(m.Id, out Alert alert))
                {
                    float delay = tuning.alertDelayMin + (float)random.NextDouble() * Mathf.Max(0f, tuning.alertDelayMax - tuning.alertDelayMin);
                    alerts[m.Id] = new Alert { At = now + delay, Player = seen };
                    continue;
                }
                if (now < alert.At)
                    continue;
                SquadOrder order = orders[i];
                order.AlertTo = IsUp(alert.Player) ? alert.Player : seen;
                orders[i] = order;
                alerts.Remove(m.Id); // if it couldn't notice (no clear line), it is told again a moment later
                Log(SquadLogEntry.Type.Alerted, -1, m.Id, order.AlertTo, 0);
            }
        }

        bool IsUp(int playerId)
        {
            int p = IndexOfPlayer(playerId);
            return p >= 0 && !players[p].Down;
        }

        void PlanSquad(int squadId, float now)
        {
            squad.Clear();
            for (int i = 0; i < members.Count; i++)
                if (orders[i].Squad == squadId)
                    squad.Add(i);
            squad.Sort(byId); // the same decisions whatever order the enemies were listed in

            // The squad knows only the players its members see.
            known.Clear();
            for (int p = 0; p < players.Count; p++)
            {
                if (players[p].Down)
                    continue;
                foreach (int m in squad)
                    if (members[m].Sensed == players[p].Id)
                    {
                        known.Add(p);
                        knows.Add(Key(squadId, players[p].Id));
                        break;
                    }
            }

            previous.Clear();
            for (int i = 0; i < members.Count; i++)
                previous.Add(lastTarget.TryGetValue(members[i].Id, out int t) ? t : -1);
            SquadTargets.Assign(tuning, members, squad, players, known, previous, targets, load);
            foreach (int m in squad)
            {
                SquadOrder order = orders[m];
                order.Target = targets[m];
                orders[m] = order;
            }

            Positions.Plan(now, squadId, members, squad, players, orders, Turns);
            PlanAims();

            moveContext.Brain = this;
            moveContext.SquadId = squadId;
            moveContext.Squad = squad;
            moveContext.Now = now;
            Moves.Run(moveContext);
        }

        /// <summary>Dash trap: this turret's next shot aims at the predicted landing point (unless the last one on the player did).</summary>
        internal void ForcePrediction(int turretId) => forcePrediction.Add(turretId);

        /// <summary>The squad knows where this player is from now on this tick (the claw's friends see the partner coming).</summary>
        internal void Share(int squadId, int playerId) => knows.Add(Key(squadId, playerId));

        // ------------------------------------------------------------------ aims and predictions

        /// <summary>
        /// Turrets aim where the player will be: ahead of their movement, or (for a shot it has a turn for) at the predicted end of
        /// their dash, decided when the warning started.
        /// </summary>
        void PlanAims()
        {
            foreach (int m in squad)
            {
                if (members[m].Role != SquadRole.Turret)
                    continue;
                SquadOrder order = orders[m];
                int p = IndexOfPlayer(order.Target);
                if (p < 0)
                    continue;
                if (aimPlans.TryGetValue(members[m].Id, out AimPlan plan) && Turns.Holds(members[m].Id))
                {
                    order.Aim = plan.Predict ? plan.Point : LeadPoint(members[m], players[p]);
                    order.AimIsPrediction = plan.Predict;
                }
                else
                {
                    aimPlans.Remove(members[m].Id);
                    order.Aim = LeadPoint(members[m], players[p]);
                    order.AimIsPrediction = false;
                }
                order.HasAim = true;
                orders[m] = order;
            }
        }

        /// <summary>The middle of the player's body where they will be when a shot from this member arrives.</summary>
        Vector2 LeadPoint(in SquadMemberView m, in SquadPlayerView player)
        {
            float flight = Vector2.Distance(m.Position, player.Position) / tuning.shotSpeed;
            float lead = Mathf.Min(tuning.maxLeadTime, flight + 0.25f); // the aim locks a moment before the shot
            return LandingPredictor.Lead(player.Position, player.Velocity, lead, Probe) + Vector2.up;
        }

        /// <summary>Where this player's most likely dash would end (feet), stopped by walls and ledges.</summary>
        public Vector2 PredictedLanding(int p)
        {
            SquadPlayerView player = players[p];
            int side = AttackerSide(p);
            int move = Mathf.Abs(player.Velocity.x) > 0.5f ? (player.Velocity.x > 0f ? 1 : -1) : 0;
            DashClass likely = Memory.Likely(player.Id, tuning.dashesToTrust);
            int direction = DashMemory.DirectionOf(likely, side, move, player.Facing);
            float distance = player.Grounded ? player.DashDistance : player.AirDashDistance;
            return LandingPredictor.DashLanding(player.Position, direction, distance, player.Grounded, Probe);
        }

        /// <summary>For the debug view: where this player's likely dash would end, if known.</summary>
        public bool TryGetLanding(int playerId, out Vector2 feet) => landings.TryGetValue(playerId, out feet);

        /// <summary>
        /// The side of the player the attack comes from: the enemy warning or attacking them, else the nearest enemy that has
        /// noticed anybody (within 15 m). 0 = nobody around.
        /// </summary>
        int AttackerSide(int p)
        {
            SquadPlayerView player = players[p];
            int best = -1;
            float bestDistance = 15f;
            for (int i = 0; i < members.Count; i++)
            {
                SquadMemberView m = members[i];
                if (!m.Alive || !m.Alerted)
                    continue;
                float d = Vector2.Distance(m.Position, player.Position);
                bool attacking = (m.Warning || m.Attacking) && i < orders.Count && (orders[i].Target == player.Id || m.Sensed == player.Id);
                if (attacking)
                    d -= 100f; // the one actually attacking counts first
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }
            if (best < 0)
                return 0;
            float dx = members[best].Position.x - player.Position.x;
            return Mathf.Abs(dx) < 0.1f ? 0 : dx > 0f ? 1 : -1;
        }

        /// <summary>
        /// A player finished a dash (seen from their movement and animation). Remembered if an enemy was close enough to see it.
        /// </summary>
        public void NoteDash(int playerId, int direction, int moveDirection)
        {
            int p = IndexOfPlayer(playerId);
            if (p < 0)
                return;
            int side = AttackerSide(p);
            if (side == 0)
                return; // nobody saw it
            Memory.Remember(playerId, DashMemory.Classify(direction, side, moveDirection));
        }

        /// <summary>A turret was given a turn: this shot aims at the predicted landing point or ahead of the player.</summary>
        void PlanShot(int i, int p)
        {
            SquadMemberView m = members[i];
            SquadPlayerView player = players[p];
            bool threatened = false; // another attack is on its way to them, so a dash is coming
            for (int j = 0; j < members.Count; j++)
                if (j != i && members[j].Alive && orders[j].Target == player.Id && (members[j].Warning || members[j].Attacking || Turns.Holds(members[j].Id)))
                    threatened = true;
            bool forced = forcePrediction.Contains(m.Id);
            bool predict = Chooser.Decide(player.Id, forced ? 1f : threatened ? tuning.predictionChance : 0f, (float)random.NextDouble());
            var plan = new AimPlan { Predict = predict, Point = predict ? PredictedLanding(p) + Vector2.up : LeadPoint(m, player) };
            aimPlans[m.Id] = plan;
            SquadOrder order = orders[i];
            order.HasAim = true;
            order.Aim = plan.Point;
            order.AimIsPrediction = predict;
            orders[i] = order;
        }

        static long Key(int squadId, int playerId) => ((long)squadId << 32) | (uint)playerId;

        // ------------------------------------------------------------------ turns (asked for by the enemies, any frame)

        /// <summary>
        /// An enemy wants to start its warning. Outside a squad the answer is always yes (as before squads existed).
        /// In a squad it needs its role's permission and a free turn (see <see cref="AttackTurns"/>).
        /// </summary>
        public bool RequestTurn(int enemyId, float now, out AttackTurns.Refusal refusal)
        {
            refusal = AttackTurns.Refusal.None;
            int i = IndexOfMember(enemyId);
            if (i < 0)
                return true;
            SquadOrder order = orders[i];
            if (order.Hesitate)
            {
                refusal = AttackTurns.Refusal.NotAllowed; // just killed down below a squad: a moment's pause
                return false;
            }
            if (order.Squad < 0 || Turns.Holds(enemyId))
                return true;
            if (!order.MayAttack)
            {
                refusal = AttackTurns.Refusal.NotAllowed;
                return false;
            }
            int p = IndexOfPlayer(order.Target);
            if (p < 0)
                return true; // the squad has nobody for it: its own choice, as before
            SquadMemberView m = members[i];
            SquadPlayerView player = players[p];
            float from = now + m.WarningTime;
            float until = from + HurtTime(m, player);
            var target = new TurnTarget { Id = player.Id, Gap = player.Gap, Reviving = player.Reviving, Held = player.Held, Down = player.Down };
            if (!Turns.Request(enemyId, SquadRoles.KindOf(m.Role), target, now, from, until, out refusal))
                return false;
            Log(SquadLogEntry.Type.TurnGiven, order.Squad, enemyId, player.Id, 0);
            Positions.NoteAttack(enemyId, now);
            if (m.Role == SquadRole.Turret)
                PlanShot(i, p);
            return true;
        }

        /// <summary>The enemy recovered, was staggered, stunned, dazed, launched or died: its turn goes back.</summary>
        public void ReleaseTurn(int enemyId, float now)
        {
            aimPlans.Remove(enemyId);
            if (!Turns.TryGet(enemyId, out AttackTurns.Turn turn) || !Turns.Release(enemyId, now))
                return;
            int i = IndexOfMember(enemyId);
            Log(SquadLogEntry.Type.TurnReturned, i >= 0 ? orders[i].Squad : -1, enemyId, turn.Player, 0);
        }

        /// <summary>Seconds the attack can hurt after the warning: the role's number, plus the flight time for shots.</summary>
        public float HurtTime(in SquadMemberView m, in SquadPlayerView player)
        {
            if (m.HurtTime >= 0f)
                return m.HurtTime;
            float flight = Vector2.Distance(m.Position, player.Position) / tuning.shotSpeed;
            return m.Role switch
            {
                SquadRole.Ranged => tuning.rangedHurtTime + flight,
                SquadRole.Turret => tuning.turretHurtTime + flight,
                SquadRole.Flyer => tuning.flyerHurtTime,
                SquadRole.Trapper => tuning.trapperHurtTime,
                SquadRole.Charger => tuning.chargerHurtTime,
                _ => tuning.frontHurtTime,
            };
        }

        /// <summary>Teamwork switched off: every squad, turn and alert is forgotten, and everybody fights alone.</summary>
        public void Clear()
        {
            Turns.Clear();
            alerts.Clear();
            aimPlans.Clear();
            landings.Clear();
            forcePrediction.Clear();
            Moves.Clear();
            knows.Clear();
            lastTarget.Clear();
            orders.Clear();
            members.Clear();
            memberIndex.Clear();
            Forming.Update(System.Array.Empty<SquadCandidate>(), Now);
        }

        // ------------------------------------------------------------------ the fight log

        /// <summary>Entries in the fight log; 0 is the newest.</summary>
        public int LogCount => logCount;

        public SquadLogEntry LogAt(int newest)
        {
            int i = (logNext - 1 - newest + LogSize * 2) % LogSize;
            return log[i];
        }

        internal void Log(SquadLogEntry.Type kind, int squadId, int enemy, int player, int value, string text = null)
        {
            log[logNext] = new SquadLogEntry { Time = Now, Kind = kind, Squad = squadId, Enemy = enemy, Player = player, Value = value, Text = text };
            logNext = (logNext + 1) % LogSize;
            logCount = Mathf.Min(logCount + 1, LogSize);
        }
    }
}
