using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>One enemy, as the forming rules see it.</summary>
    public struct SquadCandidate
    {
        /// <summary>Stays the same while it lives (the enemy's instance id).</summary>
        public int Id;
        public Vector2 Position;
        /// <summary>Room or <see cref="SquadZone"/>: only enemies in the same one form a squad.</summary>
        public int Zone;
        /// <summary>It has noticed a player (and hasn't given up since).</summary>
        public bool Alerted;
        public bool Alive;
        /// <summary>Its role is not <see cref="SquadRole.None"/>.</summary>
        public bool CanJoin;
    }

    public struct SquadEvent
    {
        public enum Type : byte { Formed, Broken }

        public Type Kind;
        public int Squad;
        public int Size;
        /// <summary>Broken because members were killed (the survivors hesitate).</summary>
        public bool Killed;
    }

    /// <summary>
    /// Who is in a squad: plain C#, so the rules can be tested without a scene.
    /// A squad is a chain of at least <see cref="SquadTuning.minSquadSize"/> alerted enemies in the same zone, each within
    /// <see cref="SquadTuning.formRadius"/> of the next. A squad keeps its number while most of it stays together.
    /// Killed down below the size it breaks, and the survivors hesitate for <see cref="SquadTuning.breakHesitation"/>.
    /// </summary>
    public sealed class SquadForming
    {
        readonly SquadTuning tuning;
        int[] squadOf = new int[16];
        int[] groupOf = new int[16];
        int[] parent = new int[16];
        int[] size = new int[16];
        int count;
        int nextSquad = 1;

        readonly Dictionary<int, int> previousSquad = new();    // enemy id -> squad id, last update
        readonly Dictionary<int, int> currentSquad = new();
        readonly Dictionary<int, float> hesitation = new();     // enemy id -> hesitating until
        readonly HashSet<int> aliveNow = new();
        readonly HashSet<int> claimed = new();
        readonly Dictionary<int, int> votes = new();
        readonly List<SquadEvent> events = new();
        readonly List<int> squadIds = new();
        readonly List<int> scratch = new();
        readonly List<int> roots = new();
        readonly System.Comparison<int> biggerFirst;

        public SquadForming(SquadTuning tuning)
        {
            this.tuning = tuning;
            biggerFirst = (a, b) => size[b] != size[a] ? size[b].CompareTo(size[a]) : a.CompareTo(b);
        }

        /// <summary>What changed in the last <see cref="Update"/>.</summary>
        public IReadOnlyList<SquadEvent> Events => events;

        /// <summary>Squad number of candidate <paramref name="index"/> from the last update; -1 = fights on its own.</summary>
        public int SquadOf(int index) => index < count ? squadOf[index] : -1;

        /// <summary>
        /// The chain of living enemies (alerted or not) candidate <paramref name="index"/> belongs to: when one of them notices a
        /// player, the rest of it is told. -1 = dead or not a squad enemy.
        /// </summary>
        public int GroupOf(int index) => index < count ? groupOf[index] : -1;

        /// <summary>Squads that exist right now.</summary>
        public IReadOnlyList<int> Squads => squadIds;

        public bool IsHesitating(int enemyId, float now) => hesitation.TryGetValue(enemyId, out float until) && now < until;

        public void Update(IReadOnlyList<SquadCandidate> candidates, float now)
        {
            events.Clear();
            count = candidates.Count;
            Grow(count);

            // Groups for passing on alerts: every living squad enemy, alerted or not.
            Link(candidates, alertedOnly: false);
            for (int i = 0; i < count; i++)
                groupOf[i] = Usable(candidates[i], false) ? Find(i) : -1;

            // Squads: alerted enemies only.
            Link(candidates, alertedOnly: true);
            for (int i = 0; i < count; i++)
                size[i] = 0;
            for (int i = 0; i < count; i++)
                if (Usable(candidates[i], true))
                    size[Find(i)]++;

            aliveNow.Clear();
            for (int i = 0; i < count; i++)
                if (candidates[i].Alive)
                    aliveNow.Add(candidates[i].Id);

            // Each chain that is big enough keeps the number most of its members had, if no bigger chain took it first.
            currentSquad.Clear();
            claimed.Clear();
            squadIds.Clear();
            roots.Clear();
            for (int root = 0; root < count; root++)
                if (parent[root] == root && size[root] >= tuning.minSquadSize && Usable(candidates[root], true))
                    roots.Add(root);
            roots.Sort(biggerFirst); // bigger chains choose first
            foreach (int root in roots)
            {
                int id = ChooseNumber(candidates, root);
                squadIds.Add(id);
                for (int i = 0; i < count; i++)
                    if (Usable(candidates[i], true) && Find(i) == root)
                        currentSquad[candidates[i].Id] = id;
            }
            for (int i = 0; i < count; i++)
                squadOf[i] = currentSquad.TryGetValue(candidates[i].Id, out int id) ? id : -1;

            // Squads that are gone. Killed down: the survivors hesitate.
            scratch.Clear();
            foreach (KeyValuePair<int, int> was in previousSquad)
                if (!claimed.Contains(was.Value) && !scratch.Contains(was.Value))
                    scratch.Add(was.Value);
            foreach (int gone in scratch)
            {
                bool killed = false;
                int survivors = 0;
                foreach (KeyValuePair<int, int> was in previousSquad)
                    if (was.Value == gone)
                    {
                        if (aliveNow.Contains(was.Key))
                            survivors++;
                        else
                            killed = true;
                    }
                if (killed)
                    foreach (KeyValuePair<int, int> was in previousSquad)
                        if (was.Value == gone && aliveNow.Contains(was.Key))
                            hesitation[was.Key] = now + tuning.breakHesitation;
                events.Add(new SquadEvent { Kind = SquadEvent.Type.Broken, Squad = gone, Size = survivors, Killed = killed });
            }

            previousSquad.Clear();
            foreach (KeyValuePair<int, int> member in currentSquad)
                previousSquad[member.Key] = member.Value;
            ForgetOld(now);
        }

        int ChooseNumber(IReadOnlyList<SquadCandidate> candidates, int root)
        {
            votes.Clear();
            for (int i = 0; i < count; i++)
                if (Usable(candidates[i], true) && Find(i) == root && previousSquad.TryGetValue(candidates[i].Id, out int was) && !claimed.Contains(was))
                    votes[was] = votes.TryGetValue(was, out int n) ? n + 1 : 1;
            int best = -1, bestVotes = 0;
            foreach (KeyValuePair<int, int> vote in votes)
                if (vote.Value > bestVotes || (vote.Value == bestVotes && vote.Key < best))
                {
                    best = vote.Key;
                    bestVotes = vote.Value;
                }
            if (best < 0)
            {
                best = nextSquad++;
                events.Add(new SquadEvent { Kind = SquadEvent.Type.Formed, Squad = best, Size = size[root] });
            }
            claimed.Add(best);
            return best;
        }

        void ForgetOld(float now)
        {
            scratch.Clear();
            foreach (KeyValuePair<int, float> h in hesitation)
                if (now >= h.Value)
                    scratch.Add(h.Key);
            foreach (int id in scratch)
                hesitation.Remove(id);
        }

        static bool Usable(in SquadCandidate c, bool alertedOnly) => c.Alive && c.CanJoin && (!alertedOnly || c.Alerted);

        void Link(IReadOnlyList<SquadCandidate> candidates, bool alertedOnly)
        {
            for (int i = 0; i < count; i++)
                parent[i] = i;
            float reach = tuning.formRadius * tuning.formRadius;
            for (int i = 0; i < count; i++)
            {
                if (!Usable(candidates[i], alertedOnly))
                    continue;
                for (int j = i + 1; j < count; j++)
                {
                    if (!Usable(candidates[j], alertedOnly) || candidates[j].Zone != candidates[i].Zone)
                        continue;
                    float dx = candidates[j].Position.x - candidates[i].Position.x;
                    float dy = candidates[j].Position.y - candidates[i].Position.y;
                    if (dx * dx + dy * dy <= reach)
                        parent[Find(i)] = Find(j);
                }
            }
        }

        int Find(int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }
            return i;
        }

        void Grow(int needed)
        {
            if (squadOf.Length >= needed)
                return;
            int n = Mathf.Max(needed, squadOf.Length * 2);
            squadOf = new int[n];
            groupOf = new int[n];
            parent = new int[n];
            size = new int[n];
        }
    }
}
