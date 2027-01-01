using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>
    /// Who fights whom inside one squad (plain C#). Each enemy takes the nearest known player, but every enemy already on a
    /// player makes that player <see cref="SquadTuning.splitPenalty"/> metres "further away", so with two players the squad
    /// splits its attention. Close fighters choose first; fixed enemies (turrets, claw) keep the player they can see.
    /// Nobody but the claw that holds a player picks the held player while their partner is free.
    /// </summary>
    public static class SquadTargets
    {
        static readonly int[] ChooseOrder = { (int)SquadRole.Front, (int)SquadRole.Charger, (int)SquadRole.Flyer, (int)SquadRole.Ranged, (int)SquadRole.Trapper, (int)SquadRole.Turret };

        /// <param name="members">Everybody; only indices in <paramref name="squad"/> are used.</param>
        /// <param name="squad">Indices of this squad's members.</param>
        /// <param name="known">Indices (into <paramref name="players"/>) of the players the squad knows about.</param>
        /// <param name="previous">Each member's target last time (player id, -1 = none), by member index.</param>
        /// <param name="targets">Filled in: the chosen player id for each member index of the squad.</param>
        /// <param name="load">Scratch, one entry per player.</param>
        public static void Assign(SquadTuning tuning, IReadOnlyList<SquadMemberView> members, List<int> squad,
            IReadOnlyList<SquadPlayerView> players, List<int> known, IReadOnlyList<int> previous, int[] targets, int[] load)
        {
            for (int p = 0; p < players.Count; p++)
                load[p] = 0;
            if (known.Count == 0)
            {
                foreach (int m in squad)
                    targets[m] = -1;
                return;
            }

            bool someoneFree = false;
            foreach (int p in known)
                someoneFree |= !players[p].Held;

            foreach (int role in ChooseOrder)
                foreach (int m in squad) // squad is in id order, so the choice never depends on list order
                {
                    if ((int)members[m].Role != role)
                        continue;
                    int best = SquadRoles.IsFixed(members[m].Role) ? FixedChoice(members[m], players, known) : -1;
                    if (best < 0)
                    {
                        float bestCost = float.MaxValue;
                        foreach (int p in known)
                        {
                            SquadPlayerView player = players[p];
                            if (someoneFree && player.Held && members[m].Holding != player.Id)
                                continue; // nobody hits the held player; go for the partner instead
                            float cost = Vector2.Distance(members[m].Position, player.Position) + tuning.splitPenalty * load[p];
                            if (previous[m] == player.Id)
                                cost -= tuning.targetStickiness;
                            if (cost < bestCost - 1e-4f || (Mathf.Abs(cost - bestCost) <= 1e-4f && best >= 0 && player.Id < players[best].Id))
                            {
                                bestCost = cost;
                                best = p;
                            }
                        }
                    }
                    if (best < 0)
                        best = known[0];
                    targets[m] = players[best].Id;
                    load[best]++;
                }
        }

        /// <summary>A turret or the claw keeps the player it sees itself; otherwise the nearest one.</summary>
        static int FixedChoice(in SquadMemberView member, IReadOnlyList<SquadPlayerView> players, List<int> known)
        {
            int nearest = -1;
            float nearestDistance = float.MaxValue;
            foreach (int p in known)
            {
                if (players[p].Id == member.Sensed)
                    return p;
                float d = Vector2.Distance(member.Position, players[p].Position);
                if (d < nearestDistance)
                {
                    nearestDistance = d;
                    nearest = p;
                }
            }
            return nearest;
        }
    }
}
