using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>A player, as the turn rules see them.</summary>
    public struct TurnTarget
    {
        public int Id;
        /// <summary>Least seconds between two attacks reaching them: their dash time + dash cooldown (+ margin).</summary>
        public float Gap;
        /// <summary>Standing next to a downed partner: only one attacker at a time.</summary>
        public bool Reviving;
        /// <summary>Held by a claw: nobody else attacks them.</summary>
        public bool Held;
        /// <summary>Downed or gone: nobody attacks them.</summary>
        public bool Down;
    }

    /// <summary>
    /// The fairness rules of a squad (plain C#, tested without a scene). An enemy in a squad needs a turn before it starts its
    /// warning, and gives it back when it has recovered, or is staggered, stunned, dazed, launched or dies. A turn nobody gives
    /// back is taken away after <see cref="SquadTuning.turnTimeout"/>.
    /// Per standing player: one close and one ranged attack at a time, never more than <see cref="SquadTuning.maxTurnsTotal"/>
    /// in all; one attacker on a player who is reviving; none on a player a claw holds; and two attacks never reach the same
    /// player closer together than their dash time + dash cooldown, so the dash is always back in time for the next one.
    /// </summary>
    public sealed class AttackTurns
    {
        public enum Refusal : byte { None, NotAllowed, CloseTaken, RangedTaken, TooMany, TooSoon, Reviving, Held, Down }

        public struct Turn
        {
            public int Enemy;
            public int Player;
            public AttackKind Kind;
            public float GivenAt;
            /// <summary>When the attack can first hurt (the end of its warning).</summary>
            public float HurtFrom;
            /// <summary>When it can no longer hurt (flight time included).</summary>
            public float HurtUntil;
        }

        struct Window
        {
            public int Player;
            public float From, Until;
        }

        readonly SquadTuning tuning;
        readonly List<Turn> turns = new();
        readonly List<Window> past = new(); // attacks that happened, for the gap rule

        public AttackTurns(SquadTuning tuning) => this.tuning = tuning;

        public IReadOnlyList<Turn> Active => turns;

        /// <summary>The least time between two attacks reaching a player, from their movement numbers.</summary>
        public static float GapFor(float dashTime, float dashCooldown, float margin = 0f) => dashTime + dashCooldown + margin;

        public bool Holds(int enemy) => IndexOf(enemy) >= 0;

        public bool TryGet(int enemy, out Turn turn)
        {
            int i = IndexOf(enemy);
            turn = i >= 0 ? turns[i] : default;
            return i >= 0;
        }

        public int CountOn(int player)
        {
            int n = 0;
            foreach (Turn t in turns)
                if (t.Player == player)
                    n++;
            return n;
        }

        public int CountOn(int player, AttackKind kind)
        {
            int n = 0;
            foreach (Turn t in turns)
                if (t.Player == player && t.Kind == kind)
                    n++;
            return n;
        }

        /// <summary>
        /// Asks for a turn to attack <paramref name="target"/>; the attack can hurt from <paramref name="hurtFrom"/> until
        /// <paramref name="hurtUntil"/>. Asking again while holding a turn just says yes.
        /// </summary>
        public bool Request(int enemy, AttackKind kind, in TurnTarget target, float now, float hurtFrom, float hurtUntil, out Refusal refusal)
        {
            Expire(now);
            refusal = Check(enemy, kind, target, hurtFrom, hurtUntil);
            if (refusal != Refusal.None)
                return false;
            if (!Holds(enemy))
                turns.Add(new Turn { Enemy = enemy, Player = target.Id, Kind = kind, GivenAt = now, HurtFrom = hurtFrom, HurtUntil = hurtUntil });
            return true;
        }

        /// <summary>Would a turn be given right now? Changes nothing.</summary>
        public Refusal Check(int enemy, AttackKind kind, in TurnTarget target, float hurtFrom, float hurtUntil)
        {
            if (Holds(enemy))
                return Refusal.None;
            if (target.Down)
                return Refusal.Down;
            if (target.Held)
                return Refusal.Held;
            int onPlayer = CountOn(target.Id);
            if (target.Reviving && onPlayer >= tuning.maxOnReviver)
                return Refusal.Reviving;
            if (kind == AttackKind.Close && CountOn(target.Id, AttackKind.Close) >= tuning.closePerPlayer)
                return Refusal.CloseTaken;
            if (kind == AttackKind.Ranged && CountOn(target.Id, AttackKind.Ranged) >= tuning.rangedPerPlayer)
                return Refusal.RangedTaken;
            if (turns.Count >= tuning.maxTurnsTotal)
                return Refusal.TooMany;
            foreach (Turn t in turns)
                if (t.Player == target.Id && TooClose(hurtFrom, hurtUntil, t.HurtFrom, t.HurtUntil, target.Gap))
                    return Refusal.TooSoon;
            foreach (Window w in past)
                if (w.Player == target.Id && TooClose(hurtFrom, hurtUntil, w.From, w.Until, target.Gap))
                    return Refusal.TooSoon;
            return Refusal.None;
        }

        /// <summary>Two attacks overlap, or one ends less than <paramref name="gap"/> before the other starts.</summary>
        static bool TooClose(float fromA, float untilA, float fromB, float untilB, float gap) =>
            !(fromA >= untilB + gap || untilA + gap <= fromB);

        /// <summary>The enemy gives its turn back. If its attack had started, it still counts for the gap rule.</summary>
        public bool Release(int enemy, float now)
        {
            int i = IndexOf(enemy);
            if (i < 0)
                return false;
            Remember(turns[i], now);
            turns.RemoveAt(i);
            return true;
        }

        /// <summary>A player is gone (left, downed): their turns go. Their attackers ask again for someone else.</summary>
        public void ForgetPlayer(int player)
        {
            for (int i = turns.Count - 1; i >= 0; i--)
                if (turns[i].Player == player)
                    turns.RemoveAt(i);
        }

        /// <summary>Takes away turns held too long. Returns how many.</summary>
        public int Expire(float now)
        {
            int removed = 0;
            for (int i = turns.Count - 1; i >= 0; i--)
                if (now - turns[i].GivenAt >= tuning.turnTimeout)
                {
                    Remember(turns[i], now);
                    turns.RemoveAt(i);
                    removed++;
                }
            // Attacks that are long over can't be too close to a new one any more.
            for (int i = past.Count - 1; i >= 0; i--)
                if (past[i].Until < now - 5f)
                    past.RemoveAt(i);
            return removed;
        }

        /// <summary>Forgets every turn and past attack (teamwork switched off, level reset).</summary>
        public void Clear()
        {
            turns.Clear();
            past.Clear();
        }

        void Remember(in Turn t, float now)
        {
            if (now < t.HurtFrom)
                return; // cancelled during its warning: it never reached anybody
            past.Add(new Window { Player = t.Player, From = t.HurtFrom, Until = Mathf.Max(t.HurtFrom, t.HurtUntil) });
        }

        int IndexOf(int enemy)
        {
            for (int i = 0; i < turns.Count; i++)
                if (turns[i].Enemy == enemy)
                    return i;
            return -1;
        }
    }
}
