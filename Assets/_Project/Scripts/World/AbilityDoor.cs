using System;
using Metroidvania.Abilities;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// An ability gate (GDD section 3): opens, and stays open, when a character who has the required
    /// ability unlocked walks up to it. Anyone else gets a red "locked" flash. Needs a trigger collider
    /// on this object (the area around the door where players are checked).
    /// Online, the client asks the host, which checks the unlock itself before opening the door.
    /// </summary>
    [RequireComponent(typeof(SlidingDoor))]
    public class AbilityDoor : MonoBehaviour, ISaveable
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

        public event Action NetworkStateChanged;
        public int NetworkState => door != null && door.IsOpen ? 1 : 0;
        public double NetworkTime => 0d;

        void Awake()
        {
            door = GetComponent<SlidingDoor>();
            block = new MaterialPropertyBlock();
            AbilityUnlocks.Instance.Register(requiredAbility);
            ShowColor(false);
        }

        void OnTriggerEnter(Collider other)
        {
            if (door.IsOpen || requiredAbility == null)
                return;
            AbilityController abilities = other.GetComponentInParent<AbilityController>();
            if (abilities == null || !abilities.TryGetComponent(out PlayerController player) || !player.isActiveAndEnabled)
                return; // only the machine controlling that character checks it

            if (!abilities.IsUnlocked(requiredAbility))
            {
                deniedUntil = Time.time + deniedFlashTime;
                ShowColor(true);
                return;
            }

            if (!GateNetwork.TryForward(this, (int)abilities.Slot))
                Open();
        }

        /// <summary>Host: a client's character reached the door. Opens only if that character really has the ability.</summary>
        public void PerformNetworkAction(int action)
        {
            var slot = (CharacterSlot)action;
            if (requiredAbility != null && requiredAbility.owner == slot && AbilityUnlocks.Instance.IsUnlocked(requiredAbility))
                Open();
        }

        public void ApplyNetworkState(int state, double time) => door.SetOpen(state == 1);

        public bool IsDone => door != null && door.IsOpen;
        public void RestoreDone() => door.SetOpen(true);

        void Open()
        {
            if (door.IsOpen)
                return;
            door.SetOpen(true);
            NetworkStateChanged?.Invoke();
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
