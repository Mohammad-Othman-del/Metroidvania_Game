using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// How hits feel (GDD section 5, "juice"): hit-stop, camera shake, sparks and sound.
    /// One asset for the whole game so every hit is consistent; tune it in the Inspector.
    /// Hit-stop pauses only the attacker and the target (see HitStop), never the whole game.
    /// "Heavy" hits are ones dealing more than 1 damage, for their sound and sparks.
    /// </summary>
    [CreateAssetMenu(menuName = "Metroidvania/Hit Feedback Settings", fileName = "SO_HitFeedback")]
    public class HitFeedbackSettings : ScriptableObject
    {
        [Header("Hit-stop (seconds attacker and target pause on a hit)")]
        [Tooltip("A normal hit (and projectiles and abilities). About 2 to 3 frames.")]
        [Min(0f)] public float hitStop = 0.04f;
        [Tooltip("The last hit of a combo (the ground or air finisher).")]
        [Min(0f)] public float lastHitStop = 0.09f;
        [Tooltip("When a player gets hurt.")]
        [Min(0f)] public float hitStopPlayerHurt = 0.1f;
        [Tooltip("A blocked hit (Shield Brace): a tiny pause so the block registers.")]
        [Min(0f)] public float hitStopBlock = 0.03f;
        [Tooltip("Upper limit for any single pause.")]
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
