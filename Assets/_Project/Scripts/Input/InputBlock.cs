using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Input
{
    /// <summary>
    /// Stops the human player's input while something is in front of the game: the map, a menu, the black screen between
    /// rooms. Each of them blocks and unblocks for itself, so two at once don't get in each other's way.
    /// </summary>
    public static class InputBlock
    {
        static readonly HashSet<object> blockers = new();

        public static bool Active => blockers.Count > 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => blockers.Clear();

        public static void Set(object blocker, bool blocked)
        {
            if (blocked)
                blockers.Add(blocker);
            else
                blockers.Remove(blocker);
        }
    }
}
