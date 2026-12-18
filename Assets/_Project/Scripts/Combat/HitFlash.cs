using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// Colours a character to show what is happening to it:
    /// a short white flash when hit, then (optionally) blinking while it can't be hurt
    /// (dodge i-frames, immunity after a hit). One component owns the colour, so the two
    /// effects never fight over it. Uses unscaled time so the flash shows during hit-stop.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class HitFlash : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        enum Look { Normal, Flash, Blink }

        [Tooltip("Renderers to colour. Leave the attack slash out of this list.")]
        [SerializeField] Renderer[] renderers;
        [SerializeField] Color flashColor = Color.white;
        [SerializeField, Min(0f)] float flashTime = 0.08f;

        [Header("Invulnerability blink")]
        [SerializeField] bool blinkWhileInvulnerable = true;
        [SerializeField] Color blinkColor = new(0.55f, 0.9f, 1f);
        [Tooltip("Blinks per second.")]
        [SerializeField, Min(1f)] float blinkRate = 14f;

        Health health;
        MaterialPropertyBlock flashBlock;
        MaterialPropertyBlock blinkBlock;
        float flashUntil = float.NegativeInfinity;
        Look shown = Look.Normal;

        void Awake()
        {
            health = GetComponent<Health>();
            flashBlock = new MaterialPropertyBlock();
            flashBlock.SetColor(BaseColorId, flashColor);
            blinkBlock = new MaterialPropertyBlock();
            blinkBlock.SetColor(BaseColorId, blinkColor);
        }

        void OnEnable() => health.Damaged += OnDamaged;

        void OnDisable()
        {
            health.Damaged -= OnDamaged;
            Show(Look.Normal);
        }

        void OnDamaged(DamageInfo info) => flashUntil = Time.unscaledTime + flashTime;

        void LateUpdate()
        {
            Look want = Look.Normal;
            if (Time.unscaledTime < flashUntil)
                want = Look.Flash;
            else if (blinkWhileInvulnerable && !health.IsDead && health.IsInvulnerable
                     && Mathf.Repeat(Time.unscaledTime * blinkRate, 1f) < 0.5f)
                want = Look.Blink;
            Show(want);
        }

        void Show(Look look)
        {
            if (look == shown)
                return;
            shown = look;

            MaterialPropertyBlock block = look switch
            {
                Look.Flash => flashBlock,
                Look.Blink => blinkBlock,
                _ => null,
            };
            foreach (Renderer r in renderers)
                if (r != null)
                    r.SetPropertyBlock(block);
        }
    }
}
