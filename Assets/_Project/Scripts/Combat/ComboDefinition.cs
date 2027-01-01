using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>Which list of the combo a step comes from.</summary>
    public enum ComboStepKind : byte { Ground, Launcher, Air }

    /// <summary>
    /// One step of a character's combo: the attack it plays, the list it is in and its place there. Built from the
    /// <see cref="ComboDefinition"/> lists (nothing to edit here). <see cref="Index"/> is what goes over the network.
    /// </summary>
    public sealed class ComboStep
    {
        public ComboStep(int index, AttackDefinition attack, ComboStepKind kind, int number, bool isLast)
        {
            Index = index;
            Attack = attack;
            Kind = kind;
            Number = number;
            IsLast = isLast;
        }

        /// <summary>Position in <see cref="ComboDefinition.AllSteps"/> (ground hits, the launcher, air hits).</summary>
        public int Index { get; }
        public AttackDefinition Attack { get; }
        public ComboStepKind Kind { get; }

        /// <summary>1 for the first hit of its list (the launcher is 1 too).</summary>
        public int Number { get; }

        /// <summary>The last ground hit or the last air hit: the finisher that ends the combo.</summary>
        public bool IsLast { get; }

        public string Name => Kind == ComboStepKind.Launcher ? "Launcher" : $"{Kind} {Number}";

        public override string ToString() => Name;
    }

    /// <summary>
    /// A character's combo as data: the ground hits in order, the launcher (up + attack on the ground) and the air hits in
    /// order. Pressing attack again plays the next hit of the list; the last one is the finisher. Timings, reach, damage
    /// and clips live on each <see cref="AttackDefinition"/>, so new animations only change the assets, never the code.
    /// </summary>
    [CreateAssetMenu(menuName = "Metroidvania/Combo Definition", fileName = "SO_Combo_New")]
    public class ComboDefinition : ScriptableObject
    {
        [Tooltip("Ground hits in order. The last one knocks the enemy back and ends the combo.")]
        public List<AttackDefinition> groundHits = new();
        [Tooltip("Up + attack on the ground: throws a launchable enemy up and rises with it. It can take the place of the next "
                 + "ground hit, but doesn't start during the last one.")]
        public AttackDefinition launcher;
        [Tooltip("Air hits in order, after a launcher or a normal jump. Every hit but the last holds attacker and enemy up; "
                 + "the last knocks the enemy away, and there are no more air attacks until landing.")]
        public List<AttackDefinition> airHits = new();

        [Header("Charge meter")]
        [Tooltip("Charge a swing gives when it lands (once, however many enemies it hits). Set so a full ground combo gives "
                 + "both characters the same.")]
        [Min(0)] public int chargePerHit = 6;

        readonly List<ComboStep> steps = new();
        ComboStep firstGround, firstAir, launcherStep;
        bool built;

        /// <summary>Every step: ground hits, then the launcher, then air hits. A step's index is its network id.</summary>
        public IReadOnlyList<ComboStep> AllSteps
        {
            get
            {
                Build();
                return steps;
            }
        }

        public ComboStep FirstGround
        {
            get
            {
                Build();
                return firstGround;
            }
        }

        public ComboStep Launcher
        {
            get
            {
                Build();
                return launcherStep;
            }
        }

        public ComboStep FirstAir
        {
            get
            {
                Build();
                return firstAir;
            }
        }

        /// <summary>The hit after <paramref name="step"/> in the same list, or null after the last one and after the launcher.</summary>
        public ComboStep Next(ComboStep step)
        {
            Build();
            if (step == null || step.IsLast || step.Kind == ComboStepKind.Launcher)
                return null;
            ComboStep next = At(step.Index + 1);
            return next != null && next.Kind == step.Kind ? next : null;
        }

        public int IndexOf(ComboStep step) => step != null ? step.Index : -1;

        public ComboStep At(int index)
        {
            Build();
            return index >= 0 && index < steps.Count ? steps[index] : null;
        }

        /// <summary>Is this the last hit of a list (the ground or air finisher)?</summary>
        public bool IsFinisher(AttackDefinition attack)
        {
            Build();
            foreach (ComboStep step in steps)
                if (step.Attack == attack && step.IsLast)
                    return true;
            return false;
        }

        /// <summary>Charge a full ground combo gives (one swing = one gain).</summary>
        public int FullGroundComboCharge => chargePerHit * groundHits.Count;

        /// <summary>Problems that would break the combo: empty lists, missing attacks, attacks of the wrong kind. Empty = fine.</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            if (groundHits.Count == 0)
                problems.Add("There are no ground hits.");
            if (airHits.Count == 0)
                problems.Add("There are no air hits.");
            if (launcher == null)
                problems.Add("There is no launcher.");
            else if (launcher.kind != AttackKind.Launcher)
                problems.Add($"The launcher '{launcher.name}' is not of kind Launcher.");
            for (int i = 0; i < groundHits.Count; i++)
            {
                if (groundHits[i] == null)
                    problems.Add($"Ground hit {i + 1} has no attack.");
                else if (groundHits[i].kind != AttackKind.Normal)
                    problems.Add($"Ground hit {i + 1} '{groundHits[i].name}' should be of kind Normal.");
            }
            for (int i = 0; i < airHits.Count; i++)
            {
                AttackKind wanted = i == airHits.Count - 1 ? AttackKind.AirKnockAway : AttackKind.AirHold;
                if (airHits[i] == null)
                    problems.Add($"Air hit {i + 1} has no attack.");
                else if (airHits[i].kind != wanted)
                    problems.Add($"Air hit {i + 1} '{airHits[i].name}' should be of kind {wanted}.");
            }
            return problems;
        }

        void Build()
        {
            if (built)
                return;
            steps.Clear();
            firstGround = firstAir = launcherStep = null;
            for (int i = 0; i < groundHits.Count; i++)
                steps.Add(new ComboStep(steps.Count, groundHits[i], ComboStepKind.Ground, i + 1, i == groundHits.Count - 1));
            if (launcher != null)
                steps.Add(new ComboStep(steps.Count, launcher, ComboStepKind.Launcher, 1, false));
            for (int i = 0; i < airHits.Count; i++)
                steps.Add(new ComboStep(steps.Count, airHits[i], ComboStepKind.Air, i + 1, i == airHits.Count - 1));
            foreach (ComboStep step in steps)
            {
                if (step.Kind == ComboStepKind.Ground && step.Number == 1)
                    firstGround = step;
                else if (step.Kind == ComboStepKind.Air && step.Number == 1)
                    firstAir = step;
                else if (step.Kind == ComboStepKind.Launcher)
                    launcherStep = step;
            }
            built = true;
        }

        /// <summary>Call after changing the lists from code (the editor tools do), so the steps are built again.</summary>
        public void RefreshSteps() => built = false;

        void OnEnable() => built = false;

        void OnValidate()
        {
            built = false; // edited in the Inspector (also while playing): rebuild the steps
            foreach (string problem in Validate())
                Debug.LogWarning($"[{name}] {problem}", this);
        }
    }
}
