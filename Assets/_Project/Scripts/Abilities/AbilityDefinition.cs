using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// One ability's data (GDD section 7: name, owner, cooldown, cost). What the ability actually does
    /// lives in an <see cref="AbilityBehaviour"/> on the character; gates and the save system only
    /// need this asset (or its <see cref="id"/>).
    /// </summary>
    [CreateAssetMenu(menuName = "Metroidvania/Ability Definition", fileName = "SO_Ability_New")]
    public class AbilityDefinition : ScriptableObject
    {
        [Tooltip("Stable id used by save files and network messages. Never change it once players have saves.")]
        public string id = "new_ability";
        public string displayName = "New Ability";
        [TextArea] public string description;
        public Sprite icon;

        [Tooltip("The character that can use it. The other character can never copy it (GDD section 4).")]
        public CharacterSlot owner = CharacterSlot.Forge;
        [Tooltip("Starting signature ability: unlocked from the beginning (Shield Brace, Wall Cling).")]
        public bool startsUnlocked;

        [Header("Use")]
        [Tooltip("Seconds before it can be used again.")]
        [Min(0f)] public float cooldown;
        [Tooltip("Charge-meter cost per use. 0 = free.")]
        [Min(0)] public int chargeCost;
    }
}
