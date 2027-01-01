using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>What a team move can see and change while it plans one squad. Plain C#.</summary>
    public sealed class TeamMoveContext
    {
        internal SquadBrain Brain;
        internal int SquadId;
        internal List<int> Squad;
        internal float Now;

        internal IReadOnlyList<SquadMemberView> Members => Brain.Members;
        internal IReadOnlyList<SquadPlayerView> Players => Brain.Players;
        internal List<SquadOrder> Orders => Brain.OrderList;
        internal SquadTuning Tuning => Brain.Tuning;

        /// <summary>Index of the member with this id in this squad, or -1.</summary>
        internal int Find(int id)
        {
            int i = Brain.IndexOfMember(id);
            return i >= 0 && i < Orders.Count && Orders[i].Squad == SquadId ? i : -1;
        }

        internal int PlayerIndex(int playerId) => Brain.IndexOfPlayer(playerId);

        /// <summary>Alive, not launched, held, shocked, dazed or holding somebody.</summary>
        internal bool Ready(int m) => m >= 0 && Members[m].Alive && !Members[m].Busy;

        internal bool HoldsTurn(int m) => m >= 0 && Brain.Turns.Holds(Members[m].Id);

        /// <summary>Its attack is on: it has the turn, or is warning or attacking.</summary>
        internal bool Going(int m) => m >= 0 && (HoldsTurn(m) || Members[m].Warning || Members[m].Attacking);

        /// <summary>The front chosen to go in at this player, if it is ready.</summary>
        internal int Goer(int playerId)
        {
            int m = Find(Brain.Positions.GoerOf(SquadId, playerId));
            return Ready(m) ? m : -1;
        }

        internal static int SideOf(float x, float playerX) => x >= playerX ? 1 : -1;

        internal void Set(int m, SquadOrder order) => Orders[m] = order;
    }

    /// <summary>
    /// A coordinated attack by part of a squad: one at a time per squad, about 6 s apart, announced by a signal (the red chip
    /// light blinks twice, one short beep). Every attack in it still needs a turn: the fairness rules always win.
    /// It stops when one of the members taking part dies or is shocked, dazed or launched, when its player goes down, or after
    /// <see cref="SquadTuning.teamMoveTimeout"/>.
    /// </summary>
    public abstract class TeamMove
    {
        protected readonly List<int> parts = new(); // member ids that must stay able to act

        public abstract string Name { get; }

        /// <summary>Seconds after it started before it may start again (on top of the gap between team moves).</summary>
        public virtual float Cooldown(SquadTuning tuning) => 0f;

        /// <summary>The member that gives the signal.</summary>
        public int Leader { get; protected set; }

        /// <summary>The player it is aimed at.</summary>
        public int Player { get; protected set; }

        public IReadOnlyList<int> Participants => parts;

        /// <summary>Can it start now? If so, remembers who takes part.</summary>
        internal abstract bool TryStart(TeamMoveContext c);

        /// <summary>Changes this tick's orders. False = it is over.</summary>
        internal abstract bool Tick(TeamMoveContext c);

        protected void Mark(TeamMoveContext c, int m)
        {
            if (m < 0)
                return;
            SquadOrder order = c.Orders[m];
            order.Move = Name;
            c.Orders[m] = order;
        }

        protected static SquadPlayerView PlayerOf(TeamMoveContext c, int playerId) => c.Players[c.PlayerIndex(playerId)];

        /// <summary>A ready member of this role, not attacking yet, aimed at a standing player who isn't held.</summary>
        protected static bool Usable(TeamMoveContext c, int m, SquadRole role)
        {
            if (c.Members[m].Role != role || !c.Ready(m) || c.Going(m) || c.Orders[m].Target < 0)
                return false;
            int p = c.PlayerIndex(c.Orders[m].Target);
            return p >= 0 && !c.Players[p].Down && !c.Players[p].Held;
        }

        /// <summary>The first <see cref="Usable"/> member of this role, or -1.</summary>
        protected static int FindRole(TeamMoveContext c, SquadRole role)
        {
            foreach (int m in c.Squad)
                if (Usable(c, m, role))
                    return m;
            return -1;
        }
    }

    // ------------------------------------------------------------------ the moves

    /// <summary>Cover fire: the front waits until the gunner's shot is on its way, then goes in behind it.</summary>
    public sealed class CoverFire : TeamMove
    {
        int ranged, front;
        bool shot, frontWent;

        public override string Name => "Cover fire";

        internal override bool TryStart(TeamMoveContext c)
        {
            int r = FindRole(c, SquadRole.Ranged);
            if (r < 0)
                return false;
            int f = c.Goer(c.Orders[r].Target);
            if (f < 0 || c.Going(f))
                return false;
            ranged = c.Members[r].Id;
            front = c.Members[f].Id;
            Player = c.Orders[r].Target;
            Leader = ranged;
            shot = frontWent = false;
            parts.Clear();
            parts.Add(ranged);
            parts.Add(front);
            return true;
        }

        internal override bool Tick(TeamMoveContext c)
        {
            int r = c.Find(ranged), f = c.Find(front);
            SquadPlayerView player = PlayerOf(c, Player);
            Mark(c, r);
            Mark(c, f);
            shot |= c.Going(r);
            SquadOrder fo = c.Orders[f];
            if (!shot)
            {
                fo.MayAttack = false; // waits for the cover
                fo.HasGoal = true;
                fo.GoalX = player.Position.x + TeamMoveContext.SideOf(c.Members[f].Position.x, player.Position.x) * c.Tuning.frontWaitDistance;
                c.Set(f, fo);
                SquadOrder ro = c.Orders[r];
                ro.MayAttack = true;
                c.Set(r, ro);
                return true;
            }
            fo.MayAttack = true; // the shot is on its way: in behind it
            fo.HasGoal = false;
            c.Set(f, fo);
            frontWent |= c.HoldsTurn(f);
            return !(frontWent && !c.HoldsTurn(f));
        }
    }

    /// <summary>
    /// Dash trap: after the front's blow, the turret fires at where the player's usual dash lands, arriving once their dash is
    /// back (the gap rule decides when). Never when the last shot on this player was already a prediction.
    /// </summary>
    public sealed class DashTrap : TeamMove
    {
        int turret, front;
        bool frontWent, turretWent;

        public override string Name => "Dash trap";

        internal override bool TryStart(TeamMoveContext c)
        {
            int t = -1;
            foreach (int m in c.Squad)
                if (Usable(c, m, SquadRole.Turret) && !c.Brain.Chooser.LastWasPrediction(c.Orders[m].Target))
                {
                    t = m;
                    break;
                }
            if (t < 0)
                return false;
            int f = c.Goer(c.Orders[t].Target);
            if (f < 0 || c.Going(f))
                return false;
            turret = c.Members[t].Id;
            front = c.Members[f].Id;
            Player = c.Orders[t].Target;
            Leader = turret;
            frontWent = turretWent = false;
            parts.Clear();
            parts.Add(turret);
            parts.Add(front);
            return true;
        }

        internal override bool Tick(TeamMoveContext c)
        {
            int t = c.Find(turret), f = c.Find(front);
            Mark(c, t);
            Mark(c, f);
            frontWent |= c.Going(f);
            SquadOrder to = c.Orders[t];
            to.MayAttack = frontWent; // holds its fire until the front's blow is coming
            c.Set(t, to);
            if (!frontWent)
                return true;
            c.Brain.ForcePrediction(turret);
            turretWent |= c.HoldsTurn(t);
            return !(turretWent && !c.HoldsTurn(t));
        }
    }

    /// <summary>Catch the landing: the player has been in the air a while; shooters aim at where they touch down, a front waits beside it.</summary>
    public sealed class CatchLanding : TeamMove
    {
        readonly List<int> shooters = new();
        int front;
        float landedAt;

        public override string Name => "Catch the landing";

        public override float Cooldown(SquadTuning tuning) => tuning.catchCooldown;

        internal override bool TryStart(TeamMoveContext c)
        {
            for (int p = 0; p < c.Players.Count; p++)
            {
                SquadPlayerView player = c.Players[p];
                if (player.Down || player.Held || player.Grounded || player.AirTime < c.Tuning.catchAirTime || !c.Brain.Knows(c.SquadId, player.Id))
                    continue;
                shooters.Clear();
                parts.Clear();
                foreach (int m in c.Squad)
                    if (c.Orders[m].Target == player.Id && (Usable(c, m, SquadRole.Ranged) || Usable(c, m, SquadRole.Turret)))
                    {
                        shooters.Add(c.Members[m].Id);
                        parts.Add(c.Members[m].Id);
                    }
                int f = c.Goer(player.Id);
                front = f >= 0 ? c.Members[f].Id : -1;
                if (front >= 0)
                    parts.Add(front);
                if (parts.Count == 0)
                    continue;
                Player = player.Id;
                Leader = parts[0];
                landedAt = -1f;
                return true;
            }
            return false;
        }

        internal override bool Tick(TeamMoveContext c)
        {
            SquadPlayerView player = PlayerOf(c, Player);
            if (player.Grounded)
            {
                if (landedAt < 0f)
                    landedAt = c.Now;
                if (c.Now - landedAt > 1f)
                    return false;
            }
            if (!LandingPredictor.Touchdown(player.Position, player.Velocity, player.Gravity, c.Brain.Probe, out Vector2 touch, out _))
                touch = player.Position;

            foreach (int id in shooters)
            {
                int m = c.Find(id);
                if (m < 0)
                    continue;
                Mark(c, m);
                SquadOrder order = c.Orders[m];
                order.HasAim = true;
                order.Aim = touch + Vector2.up;
                order.AimIsPrediction = true;
                order.MayAttack = true;
                c.Set(m, order);
            }
            int f = c.Find(front);
            if (f >= 0)
            {
                Mark(c, f);
                SquadOrder order = c.Orders[f];
                order.MayAttack = true;
                order.HasGoal = !player.Grounded; // beside the landing spot, then in
                order.GoalX = touch.x + TeamMoveContext.SideOf(c.Members[f].Position.x, touch.x) * 1.5f;
                c.Set(f, order);
            }
            return true;
        }
    }

    /// <summary>Push to the claw: the front drives the player towards the waiting claw; everybody else holds off so the push is clear.</summary>
    public sealed class PushToClaw : TeamMove
    {
        int claw, front;
        bool frontWent;

        public override string Name => "Push to the claw";

        internal override bool TryStart(TeamMoveContext c)
        {
            int k = FindRole(c, SquadRole.Trapper); // a claw holding somebody is busy, so never usable
            if (k < 0)
                return false;
            SquadPlayerView player = PlayerOf(c, c.Orders[k].Target);
            int f = c.Goer(player.Id);
            if (f < 0 || c.Going(f))
                return false;
            float clawSide = c.Members[k].Position.x - player.Position.x, frontSide = c.Members[f].Position.x - player.Position.x;
            if (clawSide * frontSide >= 0f || Mathf.Abs(clawSide) > 4f)
                return false; // the claw has to be on the far side, close by
            claw = c.Members[k].Id;
            front = c.Members[f].Id;
            Player = player.Id;
            Leader = claw;
            frontWent = false;
            parts.Clear();
            parts.Add(front); // the claw may grab: that is the point, so it is not checked for being busy
            return true;
        }

        internal override bool Tick(TeamMoveContext c)
        {
            int k = c.Find(claw), f = c.Find(front);
            if (k < 0 || c.Members[k].Holding >= 0)
                return false; // caught, or the claw is gone
            Mark(c, k);
            Mark(c, f);
            foreach (int m in c.Squad)
            {
                if (m == k || m == f || c.Orders[m].Target != Player)
                    continue;
                SquadOrder other = c.Orders[m];
                other.MayAttack = false; // nothing else: the way out is towards the claw
                c.Set(m, other);
            }
            SquadOrder order = c.Orders[f];
            order.MayAttack = true;
            order.HasGoal = false;
            c.Set(f, order);
            frontWent |= c.HoldsTurn(f);
            return !(frontWent && !c.HoldsTurn(f));
        }
    }

    /// <summary>Look up: after the front's blow, the drone dives from the side the player isn't facing.</summary>
    public sealed class LookUp : TeamMove
    {
        int drone, front;
        bool frontWent, droneWent;

        public override string Name => "Look up";

        internal override bool TryStart(TeamMoveContext c)
        {
            int d = FindRole(c, SquadRole.Flyer);
            if (d < 0)
                return false;
            int f = c.Goer(c.Orders[d].Target);
            if (f < 0 || c.Going(f))
                return false;
            drone = c.Members[d].Id;
            front = c.Members[f].Id;
            Player = c.Orders[d].Target;
            Leader = drone;
            frontWent = droneWent = false;
            parts.Clear();
            parts.Add(drone);
            parts.Add(front);
            return true;
        }

        internal override bool Tick(TeamMoveContext c)
        {
            int d = c.Find(drone), f = c.Find(front);
            SquadPlayerView player = PlayerOf(c, Player);
            Mark(c, d);
            Mark(c, f);
            frontWent |= c.Going(f);
            bool frontDone = frontWent && !c.Going(f);
            SquadOrder order = c.Orders[d];
            order.HoverSide = -player.Facing; // behind them
            order.MayAttack = frontDone;      // dives once the close attack is over
            c.Set(d, order);
            droneWent |= c.HoldsTurn(d);
            return !(droneWent && !c.HoldsTurn(d));
        }
    }

    /// <summary>Stop the rescue: while the claw holds a player, the others go for the partner, one attacker at a time.</summary>
    public sealed class StopRescue : TeamMove
    {
        int claw, held;

        public override string Name => "Stop the rescue";

        internal override bool TryStart(TeamMoveContext c)
        {
            foreach (int k in c.Squad)
            {
                int heldId = c.Members[k].Holding;
                if (heldId < 0)
                    continue;
                int partner = -1;
                for (int p = 0; p < c.Players.Count; p++)
                    if (c.Players[p].Id != heldId && !c.Players[p].Down && !c.Players[p].Held
                        && Vector2.Distance(c.Players[p].Position, c.Members[k].Position) <= 15f)
                        partner = p;
                if (partner < 0)
                    continue;
                parts.Clear();
                foreach (int m in c.Squad)
                    if (m != k && c.Ready(m))
                        parts.Add(c.Members[m].Id);
                if (parts.Count == 0)
                    return false;
                claw = c.Members[k].Id;
                held = heldId;
                Player = c.Players[partner].Id;
                Leader = claw;
                return true;
            }
            return false;
        }

        internal override bool Tick(TeamMoveContext c)
        {
            int k = c.Find(claw);
            if (k < 0 || c.Members[k].Holding != held)
                return false; // let go (the partner freed them, or it squeezed)
            int p = c.PlayerIndex(Player);
            if (p < 0)
                return false;
            SquadPlayerView partner = c.Players[p];
            c.Brain.Share(c.SquadId, partner.Id); // the claw's friends see the partner coming
            Mark(c, k);

            // One attacker at a time: the one already attacking, else the nearest ready one.
            int chosen = -1;
            float nearest = float.MaxValue;
            foreach (int m in c.Squad)
            {
                if (m == k || !c.Ready(m))
                    continue;
                if (c.HoldsTurn(m))
                {
                    chosen = m;
                    break;
                }
                float d = Mathf.Abs(c.Members[m].Position.x - partner.Position.x);
                if (d < nearest)
                {
                    nearest = d;
                    chosen = m;
                }
            }
            foreach (int m in c.Squad)
            {
                if (m == k)
                    continue;
                Mark(c, m);
                SquadOrder order = c.Orders[m];
                order.Target = partner.Id;
                order.MayAttack = m == chosen;
                bool walks = c.Members[m].Role is SquadRole.Front or SquadRole.Ranged or SquadRole.Charger;
                order.HasGoal = walks && m != chosen;
                order.GoalX = partner.Position.x + TeamMoveContext.SideOf(c.Members[m].Position.x, partner.Position.x) * c.Tuning.frontWaitDistance;
                order.HasAim = false;
                c.Set(m, order);
            }
            return true;
        }
    }

    /// <summary>Heal shot: the player has stood still healing for a moment; a shooter fires at them.</summary>
    public sealed class HealShot : TeamMove
    {
        int shooter;
        bool fired;

        public override string Name => "Heal shot";

        public override float Cooldown(SquadTuning tuning) => tuning.healCooldown;

        internal override bool TryStart(TeamMoveContext c)
        {
            foreach (int s in c.Squad)
            {
                if (!Usable(c, s, SquadRole.Ranged) && !Usable(c, s, SquadRole.Turret))
                    continue;
                if (PlayerOf(c, c.Orders[s].Target).HealTime < c.Tuning.healStillTime)
                    continue;
                shooter = c.Members[s].Id;
                Player = c.Orders[s].Target;
                Leader = shooter;
                fired = false;
                parts.Clear();
                parts.Add(shooter);
                return true;
            }
            return false;
        }

        internal override bool Tick(TeamMoveContext c)
        {
            int s = c.Find(shooter);
            SquadPlayerView player = PlayerOf(c, Player);
            fired |= c.HoldsTurn(s);
            if (!fired && player.HealTime <= 0f)
                return false; // stopped healing in time
            Mark(c, s);
            SquadOrder order = c.Orders[s];
            order.MayAttack = true;
            order.HasAim = true;
            order.Aim = player.Position + Vector2.up; // standing still: right at them
            order.AimIsPrediction = false;
            c.Set(s, order);
            return !(fired && !c.HoldsTurn(s));
        }
    }

    // ------------------------------------------------------------------ running them

    /// <summary>
    /// Runs the team moves: at most one per squad at a time, <see cref="SquadTuning.teamMoveGap"/> between the end of one and
    /// the start of the next. Plain C#.
    /// </summary>
    public sealed class TeamMoveDirector
    {
        sealed class SquadMoves
        {
            public readonly TeamMove[] Moves =
            {
                new StopRescue(), new HealShot(), new CatchLanding(), // answers to what the player does, checked first
                new CoverFire(), new DashTrap(), new PushToClaw(), new LookUp(), // taken in turn
            };
            public readonly float[] LastStarted = { -100f, -100f, -100f, -100f, -100f, -100f, -100f };
            public TeamMove Current;
            public float StartedAt, ActiveAt, EndedAt = -100f;
            public int Next = 3;
            public bool Used;
        }

        const int FirstTakenInTurn = 3;

        readonly SquadBrain brain;
        readonly Dictionary<int, SquadMoves> squads = new();
        readonly List<int> gone = new();
        readonly List<int> signals = new();

        internal TeamMoveDirector(SquadBrain brain) => this.brain = brain;

        /// <summary>Members that give the signal this tick (red chip light blinks twice, one beep).</summary>
        public IReadOnlyList<int> Signals => signals;

        /// <summary>The team move this squad is doing, or null.</summary>
        public TeamMove CurrentOf(int squadId) => squads.TryGetValue(squadId, out SquadMoves s) ? s.Current : null;

        /// <summary>When this squad's current move was chosen (its signal), for the debug view.</summary>
        public float StartedAtOf(int squadId) => squads.TryGetValue(squadId, out SquadMoves s) && s.Current != null ? s.StartedAt : -1f;

        /// <summary>Is the move past its signal and changing orders?</summary>
        public bool IsActive(int squadId, float now) => squads.TryGetValue(squadId, out SquadMoves s) && s.Current != null && now >= s.ActiveAt;

        public int RunningCount
        {
            get
            {
                int n = 0;
                foreach (SquadMoves s in squads.Values)
                    if (s.Current != null)
                        n++;
                return n;
            }
        }

        internal void BeginTick()
        {
            signals.Clear();
            foreach (SquadMoves s in squads.Values)
                s.Used = false;
        }

        internal void Run(TeamMoveContext c)
        {
            if (!squads.TryGetValue(c.SquadId, out SquadMoves s))
                squads[c.SquadId] = s = new SquadMoves();
            s.Used = true;
            SquadTuning tuning = c.Tuning;

            if (s.Current != null)
            {
                string stop = WhyStop(c, s);
                if (stop == null && c.Now >= s.ActiveAt && !s.Current.Tick(c))
                    stop = "done";
                if (stop != null)
                    End(c.SquadId, s, c.Now, stop);
                return;
            }

            if (c.Now < s.EndedAt + tuning.teamMoveGap)
                return;
            for (int k = 0; k < s.Moves.Length; k++)
            {
                // The answers first, then the others in turn (starting after the last one used), so the same move doesn't always win.
                int inTurn = s.Moves.Length - FirstTakenInTurn;
                int i = k < FirstTakenInTurn ? k : FirstTakenInTurn + (s.Next - FirstTakenInTurn + (k - FirstTakenInTurn)) % inTurn;
                TeamMove move = s.Moves[i];
                if (c.Now < s.LastStarted[i] + move.Cooldown(tuning) || !move.TryStart(c))
                    continue;
                s.Current = move;
                s.StartedAt = s.LastStarted[i] = c.Now;
                s.ActiveAt = c.Now + tuning.signalLead;
                if (i >= FirstTakenInTurn)
                    s.Next = i + 1;
                signals.Add(move.Leader);
                brain.Log(SquadLogEntry.Type.MoveStarted, c.SquadId, move.Leader, move.Player, 0, move.Name);
                return;
            }
        }

        string WhyStop(TeamMoveContext c, SquadMoves s)
        {
            if (c.Now - s.StartedAt > c.Tuning.teamMoveTimeout)
                return "timed out";
            int p = c.PlayerIndex(s.Current.Player);
            if (p < 0 || c.Players[p].Down)
                return "player down";
            foreach (int id in s.Current.Participants)
            {
                int m = c.Find(id);
                if (m < 0 || !c.Members[m].Alive)
                    return "member lost";
                if (c.Members[m].Disabled)
                    return "member stunned";
            }
            return null;
        }

        void End(int squadId, SquadMoves s, float now, string why)
        {
            brain.Log(SquadLogEntry.Type.MoveStopped, squadId, s.Current.Leader, s.Current.Player, 0, $"{s.Current.Name}: {why}");
            s.Current = null;
            s.EndedAt = now;
        }

        /// <summary>Squads that no longer exist stop their move.</summary>
        internal void EndTick(float now)
        {
            gone.Clear();
            foreach (KeyValuePair<int, SquadMoves> s in squads)
                if (!s.Value.Used)
                    gone.Add(s.Key);
            foreach (int id in gone)
            {
                if (squads[id].Current != null)
                    End(id, squads[id], now, "squad broke");
                squads.Remove(id);
            }
        }

        public void Clear() => squads.Clear();
    }
}
