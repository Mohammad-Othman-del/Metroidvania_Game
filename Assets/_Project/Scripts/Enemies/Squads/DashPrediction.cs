using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>Which way a player dashed, compared with the enemy attacking them and with how they were moving.</summary>
    public enum DashClass : byte { Away, Towards, Against }

    /// <summary>
    /// The last few dashes of each player (Air Dash included), the way an opponent would remember them. Plain C#.
    /// With fewer than <see cref="SquadTuning.dashesToTrust"/> remembered, it assumes the player dashes away from the attacker.
    /// </summary>
    public sealed class DashMemory
    {
        readonly int size;
        readonly Dictionary<int, DashClass[]> dashes = new();
        readonly Dictionary<int, int> counts = new();
        readonly Dictionary<int, int> next = new();

        public DashMemory(int size) => this.size = Mathf.Max(1, size);

        /// <summary>
        /// Away: from the attacker. Against: back the way they were moving. Towards: at the attacker (or on, with nobody near).
        /// </summary>
        /// <param name="dashDirection">-1 left, 1 right.</param>
        /// <param name="attackerSide">Side the attacker is on (-1 left, 1 right), 0 = nobody.</param>
        /// <param name="moveDirection">How they were moving just before (-1, 0 standing, 1).</param>
        public static DashClass Classify(int dashDirection, int attackerSide, int moveDirection)
        {
            if (attackerSide != 0 && dashDirection == -attackerSide)
                return DashClass.Away;
            if (moveDirection != 0 && dashDirection == -moveDirection)
                return DashClass.Against;
            return attackerSide != 0 ? DashClass.Towards : DashClass.Away;
        }

        /// <summary>Turns a kind of dash back into a direction, for where the player is now.</summary>
        public static int DirectionOf(DashClass kind, int attackerSide, int moveDirection, int facing) => kind switch
        {
            DashClass.Towards => attackerSide != 0 ? attackerSide : facing,
            DashClass.Against => moveDirection != 0 ? -moveDirection : -facing,
            _ => attackerSide != 0 ? -attackerSide : moveDirection != 0 ? moveDirection : facing,
        };

        public void Remember(int player, DashClass kind)
        {
            if (!dashes.TryGetValue(player, out DashClass[] ring))
            {
                dashes[player] = ring = new DashClass[size];
                counts[player] = 0;
                next[player] = 0;
            }
            ring[next[player]] = kind;
            next[player] = (next[player] + 1) % size;
            counts[player] = Mathf.Min(counts[player] + 1, size);
        }

        public int Count(int player) => counts.TryGetValue(player, out int n) ? n : 0;

        /// <summary>How often each kind is in the memory (for the debug view).</summary>
        public int CountOf(int player, DashClass kind)
        {
            if (!dashes.TryGetValue(player, out DashClass[] ring))
                return 0;
            int n = 0;
            for (int i = 0; i < counts[player]; i++)
                if (ring[i] == kind)
                    n++;
            return n;
        }

        /// <summary>The kind of dash this player does most; Away until enough are remembered, and on a tie.</summary>
        public DashClass Likely(int player, int dashesToTrust)
        {
            if (Count(player) < Mathf.Max(1, dashesToTrust))
                return DashClass.Away;
            int away = CountOf(player, DashClass.Away), towards = CountOf(player, DashClass.Towards), against = CountOf(player, DashClass.Against);
            if (towards > away && towards >= against)
                return DashClass.Towards;
            if (against > away && against > towards)
                return DashClass.Against;
            return DashClass.Away;
        }

        public void Forget(int player)
        {
            dashes.Remove(player);
            counts.Remove(player);
            next.Remove(player);
        }
    }

    /// <summary>What is around a point, for the predictions: walls and the ends of floors. The game uses physics; tests use fakes.</summary>
    public interface ILandingProbe
    {
        /// <summary>
        /// How far (at most <paramref name="max"/>) a character at <paramref name="feet"/> can go sideways in <paramref name="direction"/>
        /// before a wall stops them, or, if <paramref name="onGround"/>, before their floor ends.
        /// </summary>
        float Clear(Vector2 feet, int direction, float max, bool onGround);

        /// <summary>The top of the floor below a point, at most <paramref name="maxDrop"/> down.</summary>
        bool FloorBelow(Vector2 point, float maxDrop, out float floorY);
    }

    /// <summary>An open floor that never ends: for tests, and when there is nothing better.</summary>
    public sealed class OpenFloor : ILandingProbe
    {
        public float FloorY;

        public float Clear(Vector2 feet, int direction, float max, bool onGround) => max;

        public bool FloorBelow(Vector2 point, float maxDrop, out float floorY)
        {
            floorY = FloorY;
            return point.y >= FloorY && point.y - FloorY <= maxDrop;
        }
    }

    /// <summary>Where a player will be (plain C#): after a dash, a moment from now, or when they touch down.</summary>
    public static class LandingPredictor
    {
        /// <summary>Where a dash ends: stopped by walls, and on the ground by the end of the floor.</summary>
        public static Vector2 DashLanding(Vector2 feet, int direction, float distance, bool onGround, ILandingProbe probe)
        {
            float clear = probe != null ? probe.Clear(feet, direction, distance, onGround) : distance;
            return feet + new Vector2(direction * Mathf.Clamp(clear, 0f, distance), 0f);
        }

        /// <summary>Where they will be after <paramref name="time"/> seconds at this speed, sideways only, stopped by walls.</summary>
        public static Vector2 Lead(Vector2 feet, Vector2 velocity, float time, ILandingProbe probe)
        {
            float dx = velocity.x * time;
            if (Mathf.Abs(dx) < 0.01f)
                return feet;
            int direction = dx > 0f ? 1 : -1;
            float clear = probe != null ? probe.Clear(feet, direction, Mathf.Abs(dx), false) : Mathf.Abs(dx);
            return feet + new Vector2(direction * clear, 0f);
        }

        /// <summary>Where and when a falling player touches the floor below (no steering assumed). False if no floor is found.</summary>
        public static bool Touchdown(Vector2 feet, Vector2 velocity, float gravity, ILandingProbe probe, out Vector2 point, out float time)
        {
            point = feet;
            time = 0f;
            if (probe == null || !probe.FloorBelow(feet, 30f, out float floorY))
                return false;
            float drop = feet.y - floorY;
            if (drop <= 0.05f)
                return true; // already there
            // y(t) = y0 + vy t - g t^2 / 2 reaches floorY:  g/2 t^2 - vy t - drop = 0
            float g = Mathf.Max(1f, gravity);
            float vy = velocity.y;
            time = (vy + Mathf.Sqrt(vy * vy + 2f * g * drop)) / g;
            Vector2 sideways = Lead(feet, velocity, time, probe);
            point = new Vector2(sideways.x, floorY);
            return true;
        }
    }

    /// <summary>
    /// Whether a turret shot aims at the predicted landing point: about <see cref="SquadTuning.predictionChance"/> of the time, and
    /// never twice in a row on the same player (so a player who varies their dashes is never punished twice running).
    /// </summary>
    public sealed class PredictionChooser
    {
        readonly Dictionary<int, bool> lastWasPrediction = new();

        public bool LastWasPrediction(int player) => lastWasPrediction.TryGetValue(player, out bool was) && was;

        /// <param name="roll">A random number from 0 to 1.</param>
        public bool Decide(int player, float chance, float roll)
        {
            bool predict = !LastWasPrediction(player) && roll < chance;
            lastWasPrediction[player] = predict;
            return predict;
        }
    }
}
