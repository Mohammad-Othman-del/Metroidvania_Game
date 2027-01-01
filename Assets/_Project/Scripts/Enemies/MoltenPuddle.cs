using Metroidvania.Abilities;
using Metroidvania.Combat;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Molten metal on the floor. It spreads first (its own warning: harmless, dark, growing), then burns every player who
    /// touches it until it cools down. Jump over it, or cross it with Forge's Heat Shield. It is on the floor, so Shield
    /// Brace doesn't block it. Online only the host's puddle burns; a show-only copy just looks the same.
    /// </summary>
    public class MoltenPuddle : MonoBehaviour
    {
        const int PlayerLayer = 8;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly Collider[] Overlaps = new Collider[8];

        [Tooltip("Width, and how high above the floor it burns.")]
        [SerializeField] Vector2 size = new(1.8f, 0.3f);
        [Tooltip("Seconds it spreads before it burns.")]
        [SerializeField, Min(0.4f)] float spreadTime = 0.5f;
        [Tooltip("Seconds it burns.")]
        [SerializeField, Min(0.1f)] float burnTime = 4f;
        [Tooltip("Seconds it takes to cool and disappear.")]
        [SerializeField, Min(0.1f)] float coolTime = 0.5f;
        [SerializeField, Min(0f)] float knockback = 5f;
        [SerializeField] Transform surface;
        [SerializeField] Renderer surfaceRenderer;
        [SerializeField] Color coldColor = new(0.35f, 0.12f, 0.05f);
        [SerializeField] Color hotColor = new(1f, 0.5f, 0.1f);

        MaterialPropertyBlock block;
        float age;
        int damage = 1;
        bool visualOnly;

        /// <summary>It burns right now (not while it is still spreading or already cooling).</summary>
        public bool IsBurning => age >= spreadTime && age < spreadTime + burnTime;

        /// <param name="showOnly">A copy on the partner's machine: it burns nobody.</param>
        public void Spill(int burnDamage, bool showOnly)
        {
            damage = burnDamage;
            visualOnly = showOnly;
        }

        void Awake()
        {
            block = new MaterialPropertyBlock();
            Look();
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= spreadTime + burnTime + coolTime)
            {
                Destroy(gameObject);
                return;
            }
            Look();
            if (IsBurning && !visualOnly)
                Burn();
        }

        void Look()
        {
            float spread = Mathf.Clamp01(age / spreadTime);
            float cooling = Mathf.Clamp01((age - spreadTime - burnTime) / coolTime);
            if (surface != null)
                surface.localScale = new Vector3(size.x * Mathf.Lerp(0.25f, 1f, spread) * (1f - 0.5f * cooling), 0.08f, 1.4f);
            if (surfaceRenderer == null)
                return;
            block.SetColor(BaseColorId, IsBurning ? hotColor : coldColor); // the jump in colour says: now it burns
            surfaceRenderer.SetPropertyBlock(block);
        }

        void Burn()
        {
            var center = transform.position + Vector3.up * (size.y * 0.5f);
            int count = Physics.OverlapBoxNonAlloc(center, new Vector3(size.x * 0.5f, size.y * 0.5f, 1f), Overlaps, Quaternion.identity,
                1 << PlayerLayer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                PlayerController player = Overlaps[i].GetComponentInParent<PlayerController>();
                if (player == null || (player.TryGetComponent(out HeatShieldAbility shield) && shield.IsActive))
                    continue;
                // No side: it burns from below, so a raised shield doesn't help. Health's own pause after a hit keeps it
                // from burning every frame.
                DamageSystem.Apply(player.GetComponentInChildren<Hurtbox>(),
                    new DamageInfo(damage, Vector2.zero, knockback, Team.Enemies, null));
            }
        }
    }
}
