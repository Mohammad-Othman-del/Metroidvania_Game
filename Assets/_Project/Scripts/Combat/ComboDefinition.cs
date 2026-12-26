using System;
using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>The two attack buttons.</summary>
    public enum ComboButton : byte { Light, Heavy }

    /// <summary>
    /// One step of a combo: the attack it plays and which step a Light or Heavy press leads to next.
    /// Several steps can share an attack asset; give a step its own asset at any time.
    /// </summary>
    [Serializable]
    public class ComboStep
    {
        [Tooltip("Unique name, e.g. \"LLH\" or \"Air LH\". Other steps point to it by this name.")]
        public string id = "";
        public AttackDefinition attack;
        [Tooltip("Step that follows on Light. Empty = Light is not part of this combo: after this attack's recovery it starts a new combo.")]
        public string nextOnLight = "";
        [Tooltip("Step that follows on Heavy. Empty = Heavy is not part of this combo: after this attack's recovery it starts a new combo.")]
        public string nextOnHeavy = "";
        [Tooltip("A finisher: plays its full recovery, and the next press starts a new combo (its next steps are ignored).")]
        public bool endsCombo;
        [Tooltip("Counts as a completed combo even though it can continue (L H L, which can go on to L H L L).")]
        public bool completesCombo;

        public string Next(ComboButton button) => endsCombo ? "" : button == ComboButton.Light ? nextOnLight : nextOnHeavy;

        public override string ToString() => id;
    }

    /// <summary>
    /// A character's combos as data (no combo is written in code): a ground tree and an air tree of
    /// <see cref="ComboStep"/>s, plus where each button starts and the launcher (W+H) step.
    /// Change a combo, a timing or an attack by editing the asset.
    /// Step ids are unique across both trees; a step's position in <see cref="AllSteps"/> is its network id.
    /// </summary>
    [CreateAssetMenu(menuName = "Metroidvania/Combo Definition", fileName = "SO_Combo_New")]
    public class ComboDefinition : ScriptableObject
    {
        [Header("Ground")]
        public string groundLightStart = "L";
        public string groundHeavyStart = "H";
        [Tooltip("Up + Heavy on the ground. On a hit it switches to the air tree.")]
        public string launcher = "W+H";
        public List<ComboStep> groundSteps = new();

        [Header("Air (after a launcher or a normal jump)")]
        public string airLightStart = "Air L";
        public string airHeavyStart = "Air H";
        public List<ComboStep> airSteps = new();

        readonly Dictionary<string, ComboStep> byId = new();
        readonly List<ComboStep> all = new();
        bool cached;

        /// <summary>Every step, ground first, then air. A step's index here is what goes over the network.</summary>
        public IReadOnlyList<ComboStep> AllSteps
        {
            get
            {
                BuildCache();
                return all;
            }
        }

        public ComboStep Find(string id)
        {
            BuildCache();
            return !string.IsNullOrEmpty(id) && byId.TryGetValue(id, out ComboStep step) ? step : null;
        }

        /// <summary>The step a button starts with, on the ground or in the air.</summary>
        public ComboStep FirstStep(ComboButton button, bool air) =>
            Find(air ? (button == ComboButton.Light ? airLightStart : airHeavyStart)
                     : (button == ComboButton.Light ? groundLightStart : groundHeavyStart));

        public ComboStep Launcher => Find(launcher);

        /// <summary>The step this press leads to from <paramref name="current"/>, or null if it isn't part of the combo.</summary>
        public ComboStep Next(ComboStep current, ComboButton button) => current == null ? null : Find(current.Next(button));

        public bool IsAirStep(ComboStep step)
        {
            BuildCache();
            return step != null && airSteps.Contains(step);
        }

        public int IndexOf(ComboStep step)
        {
            BuildCache();
            return step == null ? -1 : all.IndexOf(step);
        }

        public ComboStep At(int index)
        {
            BuildCache();
            return index >= 0 && index < all.Count ? all[index] : null;
        }

        /// <summary>Problems that would break a combo: missing attacks, unknown or duplicate ids. Empty = fine.</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            var seen = new HashSet<string>();
            foreach (ComboStep step in Steps())
            {
                if (string.IsNullOrEmpty(step.id))
                    problems.Add("A step has no id.");
                else if (!seen.Add(step.id))
                    problems.Add($"Step id '{step.id}' is used twice.");
                if (step.attack == null)
                    problems.Add($"Step '{step.id}' has no attack.");
            }
            foreach (ComboStep step in Steps())
            {
                if (step.endsCombo)
                    continue;
                foreach (string next in new[] { step.nextOnLight, step.nextOnHeavy })
                    if (!string.IsNullOrEmpty(next) && !seen.Contains(next))
                        problems.Add($"Step '{step.id}' leads to '{next}', which doesn't exist.");
            }
            foreach (string start in new[] { groundLightStart, groundHeavyStart, launcher, airLightStart, airHeavyStart })
                if (!seen.Contains(start))
                    problems.Add($"Start step '{start}' doesn't exist.");
            return problems;
        }

        IEnumerable<ComboStep> Steps()
        {
            foreach (ComboStep step in groundSteps)
                if (step != null)
                    yield return step;
            foreach (ComboStep step in airSteps)
                if (step != null)
                    yield return step;
        }

        void BuildCache()
        {
            if (cached)
                return;
            byId.Clear();
            all.Clear();
            foreach (ComboStep step in Steps())
            {
                all.Add(step);
                if (!string.IsNullOrEmpty(step.id))
                    byId.TryAdd(step.id, step);
            }
            cached = true;
        }

        void OnEnable() => cached = false;

        void OnValidate()
        {
            cached = false; // edited in the Inspector (also while playing): rebuild the lookups
            foreach (string problem in Validate())
                Debug.LogWarning($"[{name}] {problem}", this);
        }
    }
}
