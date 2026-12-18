using Metroidvania.Abilities;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// An ability gate (GDD section 3): opens, and stays open, when a character who has the required
    /// ability unlocked walks up to it. Anyone else gets a red "locked" flash. Needs a trigger collider
    /// on this object (the area in front of the door where players are checked).
    /// </summary>
    [RequireComponent(typeof(SlidingDoor))]
    public class AbilityDoor : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] AbilityDefinition requiredAbility;
        [SerializeField] Renderer indicator;
        [SerializeField] Color forgeColor = new(0.9f, 0.5f, 0.2f);
        [SerializeField] Color sparkColor = new(0.3f, 0.85f, 1f);
        [SerializeField] Color deniedColor = new(1f, 0.2f, 0.15f);
        [SerializeField, Min(0f)] float deniedFlashTime = 0.4f;

        SlidingDoor door;
        MaterialPropertyBlock block;
        float deniedUntil;
        bool showingDenied;

        public AbilityDefinition RequiredAbility => requiredAbility;

        void Awake()
        {
            door = GetComponent<SlidingDoor>();
            block = new MaterialPropertyBlock();
            ShowColor(false);
        }

        void OnTriggerEnter(Collider other)
        {
            if (door.IsOpen || requiredAbility == null)
                return;
            AbilityController abilities = other.GetComponentInParent<AbilityController>();
            if (abilities == null)
                return;

            if (abilities.IsUnlocked(requiredAbility))
            {
                door.SetOpen(true);
            }
            else
            {
                deniedUntil = Time.time + deniedFlashTime;
                ShowColor(true);
            }
        }

        void Update()
        {
            if (showingDenied && Time.time >= deniedUntil)
                ShowColor(false);
        }

        void ShowColor(bool denied)
        {
            showingDenied = denied;
            if (indicator == null)
                return;
            Color owner = requiredAbility != null && requiredAbility.owner == CharacterSlot.Spark ? sparkColor : forgeColor;
            block.SetColor(BaseColorId, denied ? deniedColor : owner);
            indicator.SetPropertyBlock(block);
        }
    }
}
