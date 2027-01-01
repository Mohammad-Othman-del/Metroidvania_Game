using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>
    /// Where each member of a squad stands and who may start an attack (plain C#). Per player:
    /// - Front: one goes in (the one with the turn, or the next in line: healthy, nearest, not the one that just attacked).
    ///   The others wait <see cref="SquadTuning.frontWaitDistance"/> away on their own side (so nobody walks through the player),
    ///   at least <see cref="SquadTuning.frontSpacing"/> apart, swaying a little. A front below half health doesn't go in and
    ///   steps back behind another front.
    /// - Ranged: 6-9 m away with a front alive (behind it), 4-6 m without; it backs away facing the player.
    /// - Flyer: hovers on the side away from the front, and may only dive just after the player dashed or attacked someone else.
    /// - Trapper: waits 2-3 m behind the player, on the side they are being pushed towards (away from the front going in).
    /// - Charger: may only charge when no friend stands in its lane.
    /// - Turret: stays put (its aim comes from the dash prediction).
    /// </summary>
    public sealed class SquadPositions
    {
        readonly SquadTuning tuning;
        readonly Dictionary<long, int> goer = new();       // (squad, player) -> the front going in
        readonly Dictionary<int, float> lastAttack = new(); // enemy id -> when it last got a turn
        readonly List<int> fronts = new();
        readonly List<int> waiting = new();
        readonly List<long> stale = new();
        readonly HashSet<long> used = new();
        readonly System.Comparison<int> nearerFirst;
        IReadOnlyList<SquadMemberView> sortMembers;
        Vector2 sortFrom;

        public SquadPositions(SquadTuning tuning)
        {
            this.tuning = tuning;
            nearerFirst = (a, b) =>
            {
                float da = Mathf.Abs(sortMembers[a].Position.x - sortFrom.x), db = Mathf.Abs(sortMembers[b].Position.x - sortFrom.x);
                return da != db ? da.CompareTo(db) : sortMembers[a].Id.CompareTo(sortMembers[b].Id);
            };
        }

        /// <summary>A member just got a turn: the next front in line will be somebody else.</summary>
        public void NoteAttack(int enemyId, float now) => lastAttack[enemyId] = now;

        /// <summary>The front chosen to go in at this player, or -1.</summary>
        public int GoerOf(int squadId, int playerId) => goer.TryGetValue(Key(squadId, playerId), out int id) ? id : -1;

        public void BeginTick() => used.Clear();

        /// <summary>Forgets goers of squads and players that are gone. Call after every squad has been planned.</summary>
        public void EndTick()
        {
            stale.Clear();
            foreach (long key in goer.Keys)
                if (!used.Contains(key))
                    stale.Add(key);
            foreach (long key in stale)
                goer.Remove(key);
        }

        /// <summary>Fills in MayAttack, the place to stand and the hover side for every member of one squad.</summary>
        public void Plan(float now, int squadId, IReadOnlyList<SquadMemberView> members, List<int> squad,
            IReadOnlyList<SquadPlayerView> players, List<SquadOrder> orders, AttackTurns turns)
        {
            bool anyFront = false;
            foreach (int m in squad)
                anyFront |= members[m].Role == SquadRole.Front && !members[m].Busy;

            for (int p = 0; p < players.Count; p++)
            {
                SquadPlayerView player = players[p];
                fronts.Clear();
                foreach (int m in squad)
                    if (orders[m].Target == player.Id && members[m].Role == SquadRole.Front)
                        fronts.Add(m);
                int goerIndex = ChooseGoer(now, squadId, player, members, turns);
                int frontSide = goerIndex >= 0 ? SideOf(members[goerIndex].Position.x, player.Position.x, -1) : 0;
                PlaceFronts(now, player, members, orders, goerIndex);

                foreach (int m in squad)
                {
                    if (orders[m].Target != player.Id)
                        continue;
                    SquadMemberView me = members[m];
                    SquadOrder order = orders[m];
                    switch (me.Role)
                    {
                        case SquadRole.Ranged:
                        {
                            float near = anyFront ? tuning.rangedNearWithFront : tuning.rangedNearAlone;
                            float far = anyFront ? tuning.rangedFarWithFront : tuning.rangedFarAlone;
                            int side = SideOf(me.Position.x, player.Position.x, me.Facing > 0 ? -1 : 1);
                            float distance = Mathf.Clamp(Mathf.Abs(me.Position.x - player.Position.x), near, far);
                            order.HasGoal = true;
                            order.GoalX = player.Position.x + side * distance + Sway(now, me.Id);
                            break;
                        }

                        case SquadRole.Flyer:
                            order.HoverSide = frontSide != 0 ? -frontSide : 0; // the side away from the front
                            order.MayAttack = !anyFront || HasOpening(player, members, me);
                            break;

                        case SquadRole.Trapper:
                            if (frontSide != 0)
                            {
                                // Waits where the front is pushing the player: behind them, on the far side.
                                order.HasGoal = true;
                                // As far as their dash carries them away from the front, within 2-3 m.
                                order.GoalX = player.Position.x - frontSide * Mathf.Clamp(player.DashDistance, tuning.trapperNear, tuning.trapperFar);
                            }
                            break;

                        case SquadRole.Charger:
                            order.MayAttack = LaneIsClear(me, player, members, squad);
                            break;
                    }
                    orders[m] = order;
                }
            }
        }

        // ------------------------------------------------------------------ fronts

        int ChooseGoer(float now, int squadId, in SquadPlayerView player, IReadOnlyList<SquadMemberView> members, AttackTurns turns)
        {
            long key = Key(squadId, player.Id);
            used.Add(key);
            if (fronts.Count == 0)
            {
                goer.Remove(key);
                return -1;
            }

            // Whoever holds a close turn on this player is the one going in.
            foreach (int m in fronts)
                if (turns.TryGet(members[m].Id, out AttackTurns.Turn t) && t.Player == player.Id)
                {
                    goer[key] = members[m].Id;
                    return m;
                }

            int best = -1;
            float bestScore = float.MaxValue;
            int previous = goer.TryGetValue(key, out int was) ? was : -1;
            foreach (int m in fronts)
            {
                SquadMemberView me = members[m];
                if (me.Busy || !me.Alive)
                    continue;
                float score = Mathf.Abs(me.Position.x - player.Position.x);
                if (me.HealthShare < tuning.lowHealthShare)
                    score += 100f; // only if no healthy front is left
                if (lastAttack.TryGetValue(me.Id, out float at))
                    score += Mathf.Max(0f, 6f - (now - at)); // the one that just attacked waits its turn
                if (me.Id == previous)
                    score -= 1.5f; // don't swap while it is on its way in
                if (score < bestScore)
                {
                    bestScore = score;
                    best = m;
                }
            }
            if (best < 0)
                goer.Remove(key);
            else
                goer[key] = members[best].Id;
            return best;
        }

        void PlaceFronts(float now, in SquadPlayerView player, IReadOnlyList<SquadMemberView> members, List<SquadOrder> orders, int goerIndex)
        {
            foreach (int m in fronts)
            {
                SquadOrder order = orders[m];
                order.MayAttack = m == goerIndex;
                order.HasGoal = false;
                orders[m] = order;
            }

            for (int side = -1; side <= 1; side += 2)
            {
                // The ones waiting on this side, nearest first: the nearest takes the first spot, and so on.
                waiting.Clear();
                foreach (int m in fronts)
                    if (m != goerIndex && SideOf(members[m].Position.x, player.Position.x, -members[m].Facing) == side)
                        waiting.Add(m);
                sortMembers = members;
                sortFrom = player.Position;
                waiting.Sort(nearerFirst);

                int spot = 0;
                foreach (int m in waiting)
                    if (members[m].HealthShare >= tuning.lowHealthShare)
                        Place(now, m, spot++, side, player.Position.x, members, orders);
                foreach (int m in waiting) // hurt ones step back behind the others
                    if (members[m].HealthShare < tuning.lowHealthShare)
                        Place(now, m, spot++ + 1, side, player.Position.x, members, orders);
            }
        }

        /// <summary>Waiting spot <paramref name="index"/> on one side of the player (0 is the nearest).</summary>
        void Place(float now, int m, int index, int side, float playerX, IReadOnlyList<SquadMemberView> members, List<SquadOrder> orders)
        {
            SquadOrder order = orders[m];
            order.HasGoal = true;
            float sway = Sway(now, members[m].Id) * (index == 0 ? 1f : 0.5f);
            float step = tuning.frontSpacing + tuning.swayDistance * 2f; // at least frontSpacing apart, even mid-sway
            order.GoalX = playerX + side * (tuning.frontWaitDistance + index * step) + sway;
            orders[m] = order;
        }

        // ------------------------------------------------------------------ the others

        /// <summary>
        /// The player just dashed (and it has had time to see it), or is attacking somebody else in front of them.
        /// </summary>
        bool HasOpening(in SquadPlayerView player, IReadOnlyList<SquadMemberView> members, in SquadMemberView flyer)
        {
            if (player.SinceDash >= tuning.reactionTime && player.SinceDash <= tuning.reactionTime + tuning.openingTime)
                return true;
            if (!player.Attacking || player.AttackTime < tuning.reactionTime)
                return false;
            foreach (SquadMemberView other in members)
            {
                if (other.Id == flyer.Id || !other.Alive)
                    continue;
                float dx = other.Position.x - player.Position.x;
                if (dx * player.Facing > 0f && Mathf.Abs(dx) < 3f && Mathf.Abs(other.Position.y - player.Position.y) < 2f)
                    return true; // swinging at someone else
            }
            return false;
        }

        /// <summary>No friend on the ground between the charger and just past the player.</summary>
        bool LaneIsClear(in SquadMemberView charger, in SquadPlayerView player, IReadOnlyList<SquadMemberView> members, List<int> squad)
        {
            float dir = player.Position.x >= charger.Position.x ? 1f : -1f;
            float from = charger.Position.x, to = player.Position.x + dir; // up to just past the player
            float min = Mathf.Min(from, to) - tuning.chargerLaneWidth, max = Mathf.Max(from, to) + tuning.chargerLaneWidth;
            foreach (int m in squad)
            {
                SquadMemberView other = members[m];
                if (other.Id == charger.Id || !other.Alive || other.Role is SquadRole.Flyer or SquadRole.Turret or SquadRole.Trapper)
                    continue;
                if (other.Position.x > min && other.Position.x < max && Mathf.Abs(other.Position.y - charger.Position.y) < 1.5f
                    && (other.Position.x - from) * dir > 0f)
                    return false;
            }
            return true;
        }

        /// <summary>-1 left of the player, 1 right; straight above: <paramref name="otherwise"/>.</summary>
        static int SideOf(float x, float playerX, int otherwise) => x > playerX + 0.1f ? 1 : x < playerX - 0.1f ? -1 : otherwise;

        /// <summary>A slow sway around a spot, different for each enemy, so waiting enemies never stand frozen.</summary>
        float Sway(float now, int id) => Mathf.Sin(now * 1.3f + (id & 255) * 0.7f) * tuning.swayDistance;

        static long Key(int squadId, int playerId) => ((long)squadId << 32) | (uint)playerId;
    }
}
