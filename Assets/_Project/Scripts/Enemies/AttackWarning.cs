using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// The warning before an enemy attacks (GDD: orange glow and a sound, at least 0.4 s). Put it next to any
    /// <see cref="EnemyBase"/>: it is on exactly while the enemy is in its Telegraph state.
    /// It needs no network code of its own: online, NetworkEnemy already gives every machine the host's state,
    /// so the partner's copy glows and sounds too.
    /// </summary>
    [RequireComponent(typeof(EnemyBase))]
    [DisallowMultipleComponent]
    public class AttackWarning : MonoBehaviour
    {
        /// <summary>The shortest warning any enemy may give. EnemyData never goes below it.</summary>
        public const float MinSeconds = 0.4f;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("Shown only during the warning. Empty if the enemy already shows its own glow (the Walker).")]
        [SerializeField] GameObject glow;
        [Tooltip("Parts that turn orange during the warning (scan beam, barrel). Don't also list them in HitFlash.")]
        [SerializeField] Renderer[] tinted;
        [SerializeField] Color warningColor = new(1f, 0.55f, 0.1f);

        [Header("Sound")]
        [SerializeField] AudioClip clip;
        [SerializeField, Range(0f, 1f)] float volume = 0.7f;
        [SerializeField, Range(0.5f, 2f)] float pitch = 1f;
        [Tooltip("Only heard if the enemy is this close to the middle of your screen, in metres. 0 = always.")]
        [SerializeField, Min(0f)] float hearDistance = 20f;

        EnemyBase enemy;
        MaterialPropertyBlock block;
        bool showing;

        void Awake()
        {
            enemy = GetComponent<EnemyBase>();
            block = new MaterialPropertyBlock();
            block.SetColor(BaseColorId, warningColor);
            if (glow != null)
                glow.SetActive(false);
        }

        // After the enemy (host) or the network (client) has set this frame's state.
        void LateUpdate() => Show(enemy.CurrentState == EnemyBase.State.Telegraph);

        void OnDisable() => Show(false);

        void Show(bool on)
        {
            if (on == showing)
                return;
            showing = on;

            if (glow != null)
                glow.SetActive(on);
            if (tinted != null)
                foreach (Renderer r in tinted)
                    if (r != null)
                        r.SetPropertyBlock(on ? block : null);

            CombatFeedback feedback = CombatFeedback.Instance;
            if (on && clip != null && feedback != null && IsNearCamera(transform.position, hearDistance))
                feedback.PlaySfx(clip, volume, pitch);
        }

        /// <summary>Game sounds are 2D, so without this an enemy at the other end of the level would sound right next to you.</summary>
        internal static bool IsNearCamera(Vector3 point, float distance)
        {
            Camera cam = Camera.main;
            return cam == null || distance <= 0f || Vector2.Distance(cam.transform.position, point) <= distance;
        }
    }
}
