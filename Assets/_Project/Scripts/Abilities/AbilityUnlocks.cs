using System;
using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Which abilities each character slot has unlocked: the progression that gates check
    /// ("is ability X unlocked?") and that the save file will store. Kept separate from the character
    /// objects, so it survives respawning and doesn't care who is playing which character.
    /// One per scene, created on demand. (Online syncing comes with the host task in Phase 4.)
    /// </summary>
    public class AbilityUnlocks : MonoBehaviour
    {
        static AbilityUnlocks instance;

        readonly Dictionary<CharacterSlot, HashSet<string>> unlocked = new();

        /// <summary>Raised with the ability whenever something is unlocked or locked again.</summary>
        public event Action<AbilityDefinition> Changed;

        /// <summary>A newly found ability (shrine, boss reward), for the "ability unlocked" message. Not raised for starting abilities.</summary>
        public event Action<AbilityDefinition> Announced;

        public static AbilityUnlocks Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindFirstObjectByType<AbilityUnlocks>();
                    if (instance == null)
                        instance = new GameObject("AbilityUnlocks").AddComponent<AbilityUnlocks>();
                }
                return instance;
            }
        }

        void Awake()
        {
            if (instance == null)
                instance = this;
        }

        void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        public bool IsUnlocked(AbilityDefinition ability) =>
            ability != null && unlocked.TryGetValue(ability.owner, out var set) && set.Contains(ability.id);

        /// <summary>
        /// Unlocks the ability for its owner slot. Returns true if it wasn't unlocked before.
        /// <paramref name="announce"/>: show the "ability unlocked" message (off for starting abilities).
        /// </summary>
        public bool Unlock(AbilityDefinition ability, bool announce = true)
        {
            if (ability == null)
                return false;
            if (!unlocked.TryGetValue(ability.owner, out var set))
                unlocked[ability.owner] = set = new HashSet<string>();
            if (!set.Add(ability.id))
                return false;
            Changed?.Invoke(ability);
            if (announce)
                Announced?.Invoke(ability);
            return true;
        }

        /// <summary>Locks it again (debug and testing; the real game never takes abilities away).</summary>
        public bool Lock(AbilityDefinition ability)
        {
            if (ability == null || !unlocked.TryGetValue(ability.owner, out var set) || !set.Remove(ability.id))
                return false;
            Changed?.Invoke(ability);
            return true;
        }

        /// <summary>Unlocked ability ids for a slot (for the save file).</summary>
        public IReadOnlyCollection<string> UnlockedIds(CharacterSlot slot) =>
            unlocked.TryGetValue(slot, out var set) ? set : (IReadOnlyCollection<string>)Array.Empty<string>();
    }
}
