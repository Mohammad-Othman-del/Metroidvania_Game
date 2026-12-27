using Metroidvania.Combat;
using Metroidvania.Input;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Forge's Shield Brace (GDD section 4): hold Ability on the ground to raise a shield that blocks
    /// hits and steam coming from the front. Hits from behind still land. Blocked hits push Forge back
    /// a little. Works online: the host judges blocks using Forge's synced state and facing.
    /// </summary>
    public class ShieldBraceAbility : AbilityBehaviour, IDamageFilter
    {
        [Tooltip("Share of run speed while bracing. Low enough to feel heavy, enough to push through steam.")]
        [SerializeField, Range(0f, 1f)] float moveShare = 0.3f;
        [Tooltip("Speed (m/s) Forge slides back when a hit is blocked.")]
        [SerializeField, Min(0f)] float blockPushback = 3f;
        [Tooltip("Seconds after raising the shield before it blocks: the arms have to be up.")]
        [SerializeField, Min(0f)] float blockFrom = 0.2f;
        [Tooltip("Shown while bracing (placeholder shield in front of Forge).")]
        [SerializeField] GameObject shieldVisual;

        Health health;
        float bracingSince = -1f; // when this machine saw the shield go up

        /// <summary>True while the shield is up, on every machine (uses the synced state for remote copies).</summary>
        public bool IsBracing => Player != null && Player.ObservedState == PlayerStateId.Brace;

        protected override void Awake()
        {
            base.Awake();
            health = GetComponent<Health>();
            if (shieldVisual != null)
                shieldVisual.SetActive(false);
        }

        void OnEnable()
        {
            if (health != null)
                health.Blocked += OnBlocked;
        }

        void OnDisable()
        {
            if (health != null)
                health.Blocked -= OnBlocked;
        }

        public override bool WantsActivation(in PlayerInputFrame input) => input.AbilityPressed && Player.CanStartBrace;

        public override void Activate(in PlayerInputFrame input) => Player.EnterBrace(moveShare);

        /// <summary>Blocks hits whose attacker is on the side Forge's shield faces.</summary>
        public bool Blocks(in DamageInfo info)
        {
            if (!IsBracing || bracingSince < 0f || Time.time - bracingSince < blockFrom || Mathf.Abs(info.Direction.x) < 0.01f)
                return false; // hits with no direction (falling into a pit, debug Kill) are never blocked
            float attackerSide = -Mathf.Sign(info.Direction.x); // Direction points from attacker to Forge
            return Mathf.Approximately(attackerSide, Player.Facing);
        }

        void OnBlocked(DamageInfo info)
        {
            if (Player.isActiveAndEnabled) // only the machine that moves Forge pushes him
                Player.Push(Mathf.Sign(info.Direction.x) * blockPushback);
        }

        void LateUpdate()
        {
            bool show = IsBracing;
            if (!show)
                bracingSince = -1f;
            else if (bracingSince < 0f)
                bracingSince = Time.time;
            if (shieldVisual != null && shieldVisual.activeSelf != show)
                shieldVisual.SetActive(show);
        }
    }
}
