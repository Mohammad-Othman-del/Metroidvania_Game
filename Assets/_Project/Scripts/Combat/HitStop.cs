using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// Hit-stop without freezing the game: only the bodies a hit involves (attacker and target) pause for a moment. Their
    /// movement, attack timing, hitbox time, air timers and animation wait; the camera, everyone else, effects and the
    /// network keep running. Each machine pauses its own copies of the two when it plays the hit's feedback, so every
    /// screen pauses the same bodies for the same time. Measured in game time, so the debug panel's slow motion slows it too.
    /// </summary>
    public static class HitStop
    {
        static readonly Dictionary<GameObject, float> pausedUntil = new();
        static readonly List<GameObject> done = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => pausedUntil.Clear();

        /// <summary>Pauses <paramref name="body"/> for <paramref name="seconds"/>. Overlapping pauses end at the later end, never add up.</summary>
        public static void Pause(GameObject body, float seconds)
        {
            if (body == null || seconds <= 0f)
                return;
            ForgetFinished();
            float until = Time.time + seconds;
            if (!pausedUntil.TryGetValue(body, out float current) || current < until)
                pausedUntil[body] = until;
        }

        public static bool IsPaused(GameObject body) => body != null && pausedUntil.TryGetValue(body, out float until) && Time.time < until;

        static void ForgetFinished()
        {
            float now = Time.time;
            foreach (KeyValuePair<GameObject, float> pair in pausedUntil)
                if (pair.Value <= now || pair.Key == null)
                    done.Add(pair.Key);
            foreach (GameObject body in done)
                pausedUntil.Remove(body);
            done.Clear();
        }
    }
}
