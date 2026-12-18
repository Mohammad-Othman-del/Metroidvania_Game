using Metroidvania.Input;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Base for what an ability actually does (Shield Brace, Ground Slam...). One component per ability
    /// on the character. <see cref="AbilityController"/> handles unlocks, cooldowns and cost, and asks
    /// each behaviour whether the current input should trigger it.
    /// </summary>
    [RequireComponent(typeof(AbilityController))]
    public abstract class AbilityBehaviour : MonoBehaviour
    {
        [SerializeField] AbilityDefinition definition;

        protected AbilityController Abilities { get; private set; }
        protected PlayerController Player { get; private set; }

        public AbilityDefinition Definition => definition;

        protected virtual void Awake()
        {
            Abilities = GetComponent<AbilityController>();
            Player = GetComponent<PlayerController>();
        }

        /// <summary>
        /// Does this input mean "use me" right now? E.g. Forge's Ability button is Shield Brace on
        /// the ground and Ground Slam in the air. Unlock, cooldown and cost are checked separately.
        /// </summary>
        public abstract bool WantsActivation(in PlayerInputFrame input);

        /// <summary>Starts the ability. Cooldown and charge have already been taken.</summary>
        public abstract void Activate(in PlayerInputFrame input);

        /// <summary>Called every step while the character is controlled here (for held or ongoing abilities).</summary>
        public virtual void Tick(in PlayerInputFrame input, float dt) { }
    }
}
