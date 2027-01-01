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

        [Header("Getting hit")]
        [Tooltip("Share of a hit's push it takes. 1 = normal, 0 = too heavy to move.")]
        [SerializeField, Range(0f, 1f)] float knockbackTaken = 1f;
        [Tooltip("Flinches for a moment when hit (never during its warning or attack). Off for heavy enemies.")]
        [SerializeField] bool flinches = true;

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

        [Header("Squads")]
        [Tooltip("What it does in a squad of 3 or more enemies. None = it always fights on its own.")]
        [SerializeField] Squads.SquadRole squadRole = Squads.SquadRole.None;
        [Tooltip("Seconds its attack can hurt after the warning, for the squad's gap between hits. Below 0 = its role's default.")]
        [SerializeField] float squadHurtTime = -1f;

        [Header("Scrap")]
        [Tooltip("Scrap it drops when it is destroyed.")]
        [SerializeField, Min(0)] int scrap = 3;
        [Tooltip("What a dropped piece looks like. Empty = it drops nothing.")]
        [SerializeField] World.ScrapPiece scrapPrefab;

        public int MaxHealth => maxHealth;
        public float PatrolSpeed => patrolSpeed;
        public float ChaseSpeed => chaseSpeed;
        public float TelegraphTime => Mathf.Max(telegraphTime, AttackWarning.MinSeconds); // never shorter than the GDD's 0.4 s
        public float RecoverTime => recoverTime;
        public int AttackDamage => attackDamage;
        public float AttackKnockback => attackKnockback;
        public float KnockbackTaken => knockbackTaken;
        public bool Flinches => flinches;
        public int Scrap => scrap;
        public World.ScrapPiece ScrapPrefab => scrapPrefab;
        public float StunTime => stunTime;
        public float StunImmunity => stunImmunity;
        public bool CanBeLaunched => canBeLaunched;
        public bool Flying => flying;
        public Squads.SquadRole SquadRole => squadRole;
        public float SquadHurtTime => squadHurtTime;
    }
}
