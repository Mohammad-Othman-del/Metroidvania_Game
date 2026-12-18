using System;
using Metroidvania.Abilities;
using Metroidvania.Combat;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// The ability pickup (GDD Phase 4): a pedestal with a glowing orb. Walking into it unlocks the
    /// ability for its owner character (abilities belong to the slot, so either player can collect it).
    /// The orb is orange for Forge's abilities and cyan for Spark's. Needs a trigger collider on this object.
    /// Online, a client's touch asks the host, which unlocks the ability for everyone.
    /// </summary>
    public class AbilityShrine : MonoBehaviour, INetworkedGate
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] AbilityDefinition ability;
        [SerializeField] Transform orb;
        [SerializeField] Color forgeColor = new(1f, 0.6f, 0.25f);
        [SerializeField] Color sparkColor = new(0.4f, 0.9f, 1f);
        [SerializeField] AudioClip takeClip;

        Vector3 orbRest;

        public AbilityDefinition Ability => ability;
        public bool Taken { get; private set; }

        public event Action NetworkStateChanged;
        public int NetworkState => Taken ? 1 : 0;
        public double NetworkTime => 0d;

        void Awake()
        {
            AbilityUnlocks.Instance.Register(ability);
            if (orb == null)
                return;
            orbRest = orb.localPosition;
            if (orb.TryGetComponent(out Renderer orbRenderer))
            {
                var block = new MaterialPropertyBlock();
                block.SetColor(BaseColorId, ability != null && ability.owner == CharacterSlot.Spark ? sparkColor : forgeColor);
                orbRenderer.SetPropertyBlock(block);
            }
        }

        void Start()
        {
            // Already have it (e.g. a starting ability, or loaded from a save later): show the shrine as used.
            if (ability != null && AbilityUnlocks.Instance.IsUnlocked(ability))
                ShowTaken();
        }

        void OnTriggerEnter(Collider other)
        {
            if (Taken || ability == null)
                return;
            var player = other.GetComponentInParent<PlayerController>();
            if (player == null || !player.isActiveAndEnabled)
                return; // only the machine controlling that character collects it
            Take();
        }

        /// <summary>Unlocks the ability and empties the shrine.</summary>
        public void Take()
        {
            if (Taken || GateNetwork.TryForward(this, 0))
                return;
            AbilityUnlocks.Instance.Unlock(ability);
            PlayTakeEffects(); // before hiding the orb: the burst starts from it
            ShowTaken();
            NetworkStateChanged?.Invoke();
        }

        public void PerformNetworkAction(int action) => Take();

        public void ApplyNetworkState(int state, double time)
        {
            if (state == 1 && !Taken)
            {
                PlayTakeEffects();
                ShowTaken();
            }
        }

        void PlayTakeEffects()
        {
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null && orb != null && orb.gameObject.activeSelf)
            {
                Color color = ability.owner == CharacterSlot.Spark ? sparkColor : forgeColor;
                feedback.PlayImpact(orb.position, Vector2.up, color, 30);
                feedback.PlaySfx(takeClip, 0.9f, 1f);
            }
        }

        void ShowTaken()
        {
            Taken = true;
            if (orb != null)
                orb.gameObject.SetActive(false);
        }

        void Update()
        {
            if (orb == null || Taken)
                return;
            // A gentle bob so the orb reads as something to collect.
            orb.localPosition = orbRest + Vector3.up * (Mathf.Sin(Time.time * 2f) * 0.12f);
        }
    }
}
