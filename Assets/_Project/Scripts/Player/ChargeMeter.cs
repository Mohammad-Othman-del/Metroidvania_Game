using System;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Player
{
    /// <summary>
    /// The charge meter (GDD section 5): fills when your attacks land on enemies, and pays for healing (abilities can cost
    /// charge too, through their chargeCost). Each swing gives charge once, however many enemies it hits; how much comes
    /// from the character's combo (<see cref="ComboDefinition.chargePerHit"/>), so a full combo fills both characters the same.
    /// Belongs to the machine that controls the character (like movement); spending it on a heal still
    /// goes through the host, because health is host-owned.
    /// </summary>
    [RequireComponent(typeof(PlayerCombat))]
    [DisallowMultipleComponent]
    public class ChargeMeter : MonoBehaviour
    {
        [SerializeField, Min(1)] int maxCharge = 99;
        [Tooltip("Charge per landed swing for a character without a combo (the test capsule). With a combo, its chargePerHit is used.")]
        [SerializeField, Min(0)] int gainPerHit = 11;

        [Header("Heal")]
        [Tooltip("Charge spent per heal.")]
        [SerializeField, Min(1)] int healCost = 33;
        [Tooltip("Pips restored per heal.")]
        [SerializeField, Min(1)] int healAmount = 1;
        [Tooltip("Seconds Heal must be held (standing still) before it completes.")]
        [SerializeField, Min(0.1f)] float healTime = 1f;

        PlayerCombat combat;
        PlayerController controller;
        Hitbox hitbox;
        int lastChargedSwing = -1;

        public int Current { get; private set; }
        public int Max => maxCharge;
        public int HealCost => healCost;
        public int HealAmount => healAmount;
        public float HealTime => healTime;
        public bool CanAffordHeal => Current >= healCost;

        /// <summary>(current, max) after any change.</summary>
        public event Action<int, int> Changed;

        void Awake()
        {
            combat = GetComponent<PlayerCombat>();
            controller = GetComponent<PlayerController>();
        }

        void OnEnable()
        {
            hitbox = combat.Hitbox;
            if (hitbox != null)
                hitbox.Hit += OnHitLanded;
        }

        void OnDisable()
        {
            if (hitbox != null)
                hitbox.Hit -= OnHitLanded;
        }

        /// <summary>Charge one landed swing gives.</summary>
        public int GainPerSwing => combat != null && combat.Combo != null ? combat.Combo.chargePerHit : gainPerHit;

        void OnHitLanded(Hurtbox target, DamageInfo info)
        {
            if (target.Team != Team.Enemies || controller == null || !controller.isActiveAndEnabled)
                return; // only enemies fill it, and only on the machine that controls this character
            if (hitbox.SwingNumber == lastChargedSwing)
                return; // this swing already gave its charge (it hit several enemies)
            lastChargedSwing = hitbox.SwingNumber;
            Add(GainPerSwing);
        }

        public void Add(int amount)
        {
            int next = Mathf.Clamp(Current + amount, 0, maxCharge);
            if (next == Current)
                return;
            Current = next;
            Changed?.Invoke(Current, maxCharge);
        }

        public bool TrySpend(int amount)
        {
            if (amount <= 0 || Current < amount)
                return false;
            Current -= amount;
            Changed?.Invoke(Current, maxCharge);
            return true;
        }

        /// <summary>Fills the meter (debug panel).</summary>
        public void Fill() => Add(maxCharge);
    }
}
