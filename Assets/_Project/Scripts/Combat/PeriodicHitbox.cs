using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// Fires its hitbox on a fixed rhythm: rest → telegraph (orange glow) → hit → rest…
    /// Used now as a hazard to test dodging; later the base for steam vents and similar traps.
    /// Follows the GDD rule that orange means "dangerous hit incoming".
    /// The rhythm follows <see cref="DamageSystem.SharedTime"/>, so online every machine shows the
    /// warning at the same moment the host's hit lands.
    /// </summary>
    [RequireComponent(typeof(Hitbox))]
    public class PeriodicHitbox : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        enum Phase { None, Rest, Telegraph, Active }

        [Tooltip("Seconds of rest between hits.")]
        [SerializeField, Min(0f)] float restTime = 1.2f;
        [Tooltip("Warning time before each hit. The GDD asks for at least 0.4 s.")]
        [SerializeField, Min(0f)] float telegraphTime = 0.5f;
        [Tooltip("How long each hit stays dangerous.")]
        [SerializeField, Min(0.01f)] float activeTime = 0.3f;
        [Tooltip("Shifts this hazard's rhythm so several hazards don't all fire together.")]
        [SerializeField, Min(0f)] float offset;

        [Header("Look")]
        [SerializeField] Renderer indicator;
        [SerializeField] Color restColor = new(0.35f, 0.35f, 0.38f);
        [SerializeField] Color telegraphColor = new(1f, 0.55f, 0.1f);
        [SerializeField] Color activeColor = new(1f, 0.15f, 0.1f);

        Hitbox hitbox;
        MaterialPropertyBlock block;
        Phase phase = Phase.None;

        void Awake()
        {
            hitbox = GetComponent<Hitbox>();
            block = new MaterialPropertyBlock();
        }

        void Update()
        {
            float cycle = restTime + telegraphTime + activeTime;
            float t = (float)((DamageSystem.SharedTime + offset) % cycle);

            Phase want = t < restTime ? Phase.Rest
                : t < restTime + telegraphTime ? Phase.Telegraph
                : Phase.Active;
            if (want == phase)
                return;

            phase = want;
            switch (phase)
            {
                case Phase.Rest:
                    SetColor(restColor);
                    break;
                case Phase.Telegraph:
                    SetColor(telegraphColor);
                    break;
                case Phase.Active:
                    SetColor(activeColor);
                    hitbox.Activate(cycle - t); // only the rest of this hit window
                    break;
            }
        }

        void SetColor(Color color)
        {
            if (indicator == null)
                return;
            block.SetColor(BaseColorId, color);
            indicator.SetPropertyBlock(block);
        }
    }
}
