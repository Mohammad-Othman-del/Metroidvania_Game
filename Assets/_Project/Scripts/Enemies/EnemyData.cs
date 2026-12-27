using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// The numbers that make one enemy type different from another (GDD Phase 5). One asset per enemy.
    /// Speeds, timings and damage are read while playing, so edits show at once; health and the launch
    /// rules are applied when the enemy appears.
    /// </summary>
    [CreateAssetMenu(fileName = "SO_Enemy_", menuName = "Metroidvania/Enemy Data")]
    public class EnemyData : ScriptableObject
    {
        [Header("Health")]
        [SerializeField, Min(1)] int maxHealth = 4;

        [Header("Movement")]
        [SerializeField, Min(0f)] float patrolSpeed = 2f;
        [SerializeField, Min(0f)] float chaseSpeed = 3.2f;

        [Header("Attack")]
        [Tooltip("Wind-up with the orange glow. The GDD asks for at least 0.4 s.")]
        [SerializeField, Min(0.4f)] float telegraphTime = 0.5f;
        [Tooltip("Standing still after attacking: the player's chance to punish.")]
        [SerializeField, Min(0f)] float recoverTime = 0.6f;
        [SerializeField, Min(1)] int attackDamage = 1;
        [SerializeField, Min(0f)] float attackKnockback = 7f;

        [Header("Shock (Spark's Power Surge and Cut Through)")]
        [Tooltip("Seconds a shocked enemy is frozen and can't attack.")]
        [SerializeField, Min(0f)] float stunTime = 1f;
        [Tooltip("Seconds after the stun ends before it can be shocked again.")]
        [SerializeField, Min(0f)] float stunImmunity = 3f;

        [Header("Combos")]
        [Tooltip("Can combos launch, hold and slam it? Off for turrets, wall/ceiling and heavy enemies.")]
        [SerializeField] bool canBeLaunched = true;
        [Tooltip("Flies by itself: no gravity once released. Air lights hold it, the slam drops it.")]
        [SerializeField] bool flying;

        public int MaxHealth => maxHealth;
        public float PatrolSpeed => patrolSpeed;
        public float ChaseSpeed => chaseSpeed;
        public float TelegraphTime => Mathf.Max(telegraphTime, AttackWarning.MinSeconds); // never shorter than the GDD's 0.4 s
        public float RecoverTime => recoverTime;
        public int AttackDamage => attackDamage;
        public float AttackKnockback => attackKnockback;
        public float StunTime => stunTime;
        public float StunImmunity => stunImmunity;
        public bool CanBeLaunched => canBeLaunched;
        public bool Flying => flying;
    }
}
