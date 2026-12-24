using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// How hits feel (GDD section 5, "juice"): hit-stop, camera shake, sparks and sound.
    /// One asset for the whole game so every hit is consistent; tune it in the Inspector.
    /// "Heavy" hits are ones dealing more than 1 damage (e.g. Forge's light attack).
    /// </summary>
    [CreateAssetMenu(menuName = "Metroidvania/Hit Feedback Settings", fileName = "SO_HitFeedback")]
    public class HitFeedbackSettings : ScriptableObject
    {
        [Header("Hit-stop (seconds the game freezes on a hit)")]
        [Tooltip("Normal hit. The GDD suggests 2 to 4 frames: 0.033 to 0.067 s at 60 fps.")]
        [Min(0f)] public float hitStop = 0.05f;
        [Tooltip("Added per point of damage above 1, so heavy hits freeze longer.")]
        [Min(0f)] public float hitStopPerExtraDamage = 0.02f;
        [Tooltip("When a player gets hurt.")]
        [Min(0f)] public float hitStopPlayerHurt = 0.1f;
        [Tooltip("A blocked hit (Shield Brace): a tiny freeze so the block registers.")]
        [Min(0f)] public float hitStopBlock = 0.03f;
        [Tooltip("Upper limit, so stacked hits never freeze the game noticeably long.")]
        [Min(0f)] public float maxHitStop = 0.15f;

        [Header("Camera shake")]
        [Min(0f)] public float shake = 0.12f;
        [Min(0f)] public float shakePerExtraDamage = 0.06f;
        [Min(0f)] public float shakePlayerHurt = 0.3f;
        [Min(0.01f)] public float shakeDuration = 0.15f;
        [Tooltip("Global multiplier. 0 turns shake off (the GDD's screen-shake toggle will set this).")]
        [Range(0f, 1f)] public float shakeAmount = 1f;

        [Header("Sparks")]
        public Material sparkMaterial;
        [Min(0)] public int sparkCount = 10;
        [Min(0)] public int sparkCountPerExtraDamage = 6;
        public Color sparkColor = new(1f, 0.85f, 0.45f);
        public Color playerHurtSparkColor = new(1f, 0.35f, 0.3f);
        public Color blockSparkColor = new(0.6f, 0.85f, 1f);

        [Header("Sound")]
        public AudioClip hitClip;
        public AudioClip heavyHitClip;
        public AudioClip playerHurtClip;
        public AudioClip swingClip;
        public AudioClip blockClip;
        [Tooltip("Extra crackle on a shock punch (Forge's Charged Fists).")]
        public AudioClip shockClip;
        public Color shockSparkColor = new(0.55f, 0.95f, 1f);
        [Range(0f, 1f)] public float volume = 0.8f;
        [Range(0f, 1f)] public float swingVolume = 0.45f;
        [Tooltip("Random pitch change per sound, so repeated hits don't sound identical.")]
        [Range(0f, 0.3f)] public float pitchVariation = 0.06f;
    }
}
