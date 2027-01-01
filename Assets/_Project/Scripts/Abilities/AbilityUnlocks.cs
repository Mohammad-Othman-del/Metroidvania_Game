using System;
using System.Collections.Generic;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Which abilities each character slot has unlocked: the progression that gates check
    /// ("is ability X unlocked?") and that the save file will store. Kept separate from the character
    /// objects, so it survives respawning and doesn't care who is playing which character.
    /// One per scene, created on demand. Online, the host owns the unlocks: other machines mirror
    /// them (<see cref="ApplyFromNetwork"/>) and send their unlock requests to the host.
    /// </summary>
    public class AbilityUnlocks : MonoBehaviour
    {
        static AbilityUnlocks instance;

        readonly Dictionary<CharacterSlot, HashSet<string>> unlocked = new();
        readonly Dictionary<string, AbilityDefinition> known = new();
        bool receivedFirstSync;

        /// <summary>
        /// Set by the network layer during a session. Sends (ability id, unlock?) to the host; returns true
        /// if it was sent, meaning the change arrives later through <see cref="ApplyFromNetwork"/>.
        /// </summary>
        public static Func<string, bool, bool> RequestFromHost;

        /// <summary>Raised with the ability whenever something is unlocked or locked again. Null = everything was replaced (a save).</summary>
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

        /// <summary>Makes an ability findable by id (for network messages). Characters, shrines and doors register theirs.</summary>
        public void Register(AbilityDefinition ability)
        {
            if (ability != null)
                known[ability.id] = ability;
        }

        public AbilityDefinition Find(string id) => id != null && known.TryGetValue(id, out var ability) ? ability : null;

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
            Register(ability);
            // Starting abilities are the same on every machine, so they're applied locally even online.
            if (announce && !DamageSystem.IsAuthority && RequestFromHost != null && RequestFromHost(ability.id, true))
                return false;
            if (!Add(ability.owner, ability.id))
                return false;
            Changed?.Invoke(ability);
            if (announce)
                Announced?.Invoke(ability);
            return true;
        }

        /// <summary>Locks it again (debug and testing; the real game never takes abilities away).</summary>
        public bool Lock(AbilityDefinition ability)
        {
            if (ability == null)
                return false;
            if (!DamageSystem.IsAuthority && RequestFromHost != null && RequestFromHost(ability.id, false))
                return false;
            if (!unlocked.TryGetValue(ability.owner, out var set) || !set.Remove(ability.id))
                return false;
            Changed?.Invoke(ability);
            return true;
        }

        /// <summary>Every unlocked (slot, id) pair, for syncing and saving.</summary>
        public IEnumerable<(CharacterSlot slot, string id)> AllUnlocked()
        {
            foreach (var pair in unlocked)
                foreach (string id in pair.Value)
                    yield return (pair.Key, id);
        }

        /// <summary>
        /// Replaces every unlock, without announcing anything: a save was loaded, or the players are back at the title.
        /// Starting abilities are always unlocked.
        /// </summary>
        public void Restore(IEnumerable<(CharacterSlot slot, string id)> entries)
        {
            unlocked.Clear();
            foreach (var (slot, id) in entries)
                Add(slot, id);
            foreach (AbilityDefinition ability in known.Values)
                if (ability.startsUnlocked)
                    Add(ability.owner, ability.id);
            receivedFirstSync = false;
            Changed?.Invoke(null);
        }

        bool Add(CharacterSlot slot, string id)
        {
            if (!unlocked.TryGetValue(slot, out var set))
                unlocked[slot] = set = new HashSet<string>();
            return set.Add(id);
        }

        /// <summary>
        /// Mirrors the host's unlocks. Raises Changed for every difference, and Announced for abilities newly
        /// unlocked after the first sync (so the client also sees the "learned" message).
        /// </summary>
        public void ApplyFromNetwork(IEnumerable<(CharacterSlot slot, string id)> entries)
        {
            var fresh = new Dictionary<CharacterSlot, HashSet<string>>();
            foreach (var (slot, id) in entries)
            {
                if (!fresh.TryGetValue(slot, out var set))
                    fresh[slot] = set = new HashSet<string>();
                set.Add(id);
            }

            var added = new List<string>();
            var removed = new List<string>();
            foreach (var pair in fresh)
                foreach (string id in pair.Value)
                    if (!unlocked.TryGetValue(pair.Key, out var old) || !old.Contains(id))
                        added.Add(id);
            foreach (var pair in unlocked)
                foreach (string id in pair.Value)
                    if (!fresh.TryGetValue(pair.Key, out var now) || !now.Contains(id))
                        removed.Add(id);

            unlocked.Clear();
            foreach (var pair in fresh)
                unlocked[pair.Key] = pair.Value;

            foreach (string id in added)
            {
                AbilityDefinition ability = Find(id);
                if (ability == null)
                    continue;
                Changed?.Invoke(ability);
                if (receivedFirstSync && !ability.startsUnlocked)
                    Announced?.Invoke(ability);
            }
            foreach (string id in removed)
            {
                AbilityDefinition ability = Find(id);
                if (ability != null)
                    Changed?.Invoke(ability);
            }
            receivedFirstSync = true;
        }

        /// <summary>Unlocked ability ids for a slot (for the save file).</summary>
        public IReadOnlyCollection<string> UnlockedIds(CharacterSlot slot) =>
            unlocked.TryGetValue(slot, out var set) ? set : (IReadOnlyCollection<string>)Array.Empty<string>();
    }
}
