using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>
    /// The signal before a team move: the enemy's red chip light blinks twice and one short beep sounds. Never orange (that
    /// means an attack is coming) and never purple. Runs on every machine: online the host sends only "signal now"
    /// (NetworkEnemy), so both players see and hear it. Added by <see cref="SquadAgent"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public class SquadSignal : MonoBehaviour
    {
        const string ChipLightName = "ChipLight"; // made by EnemySetup.AddChipLight on every enemy
        const float Step = 0.09f;                 // off, on, off, on
        const float BeepSeconds = 0.08f;
        const float BeepPitch = 1760f;            // Hz

        static AudioClip beep;

        Renderer chip;
        Vector3 chipScale;
        bool chipShown = true; // false where a 3D model replaced the placeholder: then it only shows while it blinks
        float startedAt = -1f;

        void Awake()
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name == ChipLightName && t.TryGetComponent(out chip))
                {
                    chipScale = t.localScale;
                    break;
                }
        }

        /// <summary>Blinks twice and beeps once.</summary>
        public void Play()
        {
            if (TryGetComponent(out EnemyModelLink model) && model.BlinkLight())
                startedAt = -1f; // the model blinks its own light
            else
            {
                if (startedAt < 0f && chip != null)
                    chipShown = chip.enabled;
                startedAt = Time.time;
            }
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null && AttackWarning.IsNearCamera(transform.position, 20f))
                feedback.PlaySfx(Beep(), 0.55f);
        }

        void LateUpdate()
        {
            if (startedAt < 0f || chip == null)
                return;
            int phase = (int)((Time.time - startedAt) / Step);
            if (phase >= 4)
            {
                Show(chipShown, 1f);
                startedAt = -1f;
                return;
            }
            bool on = phase % 2 == 1;
            Show(on, on ? 1.8f : 1f); // bright and big while on, so it reads from across the room
        }

        void OnDisable()
        {
            if (startedAt >= 0f && chip != null)
                Show(chipShown, 1f);
            startedAt = -1f;
        }

        void Show(bool on, float size)
        {
            chip.enabled = on;
            chip.transform.localScale = chipScale * size;
        }

        /// <summary>A short sine tone, made once in code (there is no beep among the placeholder sounds).</summary>
        static AudioClip Beep()
        {
            if (beep != null)
                return beep;
            const int rate = 44100;
            int samples = Mathf.RoundToInt(rate * BeepSeconds);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / rate;
                float fade = Mathf.Min(1f, Mathf.Min(i, samples - i) / (rate * 0.008f)); // no clicks at the ends
                data[i] = Mathf.Sin(2f * Mathf.PI * BeepPitch * t) * 0.6f * fade;
            }
            beep = AudioClip.Create("SquadSignalBeep", samples, 1, rate, false);
            beep.SetData(data, 0);
            return beep;
        }
    }
}
