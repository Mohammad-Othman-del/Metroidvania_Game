using Unity.Cinemachine;
using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// Plays the "juice" for every hit in the scene: hit-stop, camera shake, sparks and sound.
    /// It listens to <see cref="DamageSystem.Applied"/>, so new attacks and enemies get it for free.
    /// One per scene (later: in the Persistent scene). Without it, hits still work, just silently.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class CombatFeedback : MonoBehaviour
    {
        [SerializeField] HitFeedbackSettings settings;

        static CombatFeedback instance;
        static bool silent;

        /// <summary>Null while there is none in the scene, or while something is done <see cref="Silently"/>.</summary>
        public static CombatFeedback Instance => silent ? null : instance;

        /// <summary>Does something without sparks or sound, e.g. putting a room back the way the players left it.</summary>
        public static void Silently(System.Action action)
        {
            bool before = silent;
            silent = true;
            try { action(); }
            finally { silent = before; }
        }

        CinemachineImpulseSource impulse;
        AudioSource audioSource;
        ParticleSystem sparks;

        bool frozen;
        float resumeAt;
        float timeScaleBeforeFreeze = 1f;

        void Awake()
        {
            if (settings == null)
                settings = ScriptableObject.CreateInstance<HitFeedbackSettings>();

            impulse = gameObject.AddComponent<CinemachineImpulseSource>();
            impulse.ImpulseDefinition.ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform;
            impulse.ImpulseDefinition.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump;
            impulse.ImpulseDefinition.ImpulseDuration = settings.shakeDuration;
            // Keep shaking while hit-stop has frozen the game.
            CinemachineImpulseManager.Instance.IgnoreTimeScale = true;

            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f; // 2D: the camera is far from the action, distance shouldn't mute hits

            sparks = CreateSparks();
        }

        void OnEnable()
        {
            instance = this;
            DamageSystem.Applied += OnDamageApplied;
            DamageSystem.BlockedHit += OnHitBlocked;
        }

        void OnDisable()
        {
            DamageSystem.Applied -= OnDamageApplied;
            DamageSystem.BlockedHit -= OnHitBlocked;
            if (frozen)
                Unfreeze();
            if (instance == this)
                instance = null;
        }

        void Update()
        {
            if (frozen && Time.unscaledTime >= resumeAt)
                Unfreeze();
        }

        // ------------------------------------------------------------------ hits

        void OnDamageApplied(Hurtbox target, DamageInfo info)
        {
            bool playerHurt = target.Team == Team.Players;
            // The big "you got hurt" freeze and shake only for my own character; a partner's hit plays like a normal one.
            bool iGotHurt = playerHurt && DamageSystem.IsLocallyControlled(target.OwnerObject);
            int extra = Mathf.Max(0, info.Amount - 1);

            // A player attack can set its own hit-stop and shake (heavies, finishers, the slam); -1 = the shared values.
            AttackDefinition attack = info.Attack;
            float hitStop = attack != null && attack.hitStop >= 0f ? attack.hitStop : settings.hitStop + extra * settings.hitStopPerExtraDamage;
            float shake = attack != null && attack.cameraShake >= 0f ? attack.cameraShake : settings.shake + extra * settings.shakePerExtraDamage;
            Freeze(iGotHurt ? settings.hitStopPlayerHurt : hitStop);
            Shake(info.Direction, iGotHurt ? settings.shakePlayerHurt : shake);

            Vector3 point = HitPoint(target, info.Direction);
            int count = settings.sparkCount + extra * settings.sparkCountPerExtraDamage;
            EmitSparks(point, info.Direction, playerHurt ? settings.playerHurtSparkColor : settings.sparkColor, count);

            AudioClip clip = playerHurt ? settings.playerHurtClip
                : attack != null && attack.hitClip != null ? attack.hitClip
                : extra > 0 ? settings.heavyHitClip : settings.hitClip;
            PlaySound(clip, settings.volume, 1f);

            if (info.Shock) // Charged Fists: a burst of electric sparks and a crackle on top
            {
                EmitSparks(point, info.Direction, settings.shockSparkColor, settings.sparkCount * 2);
                PlaySound(settings.shockClip, settings.volume, 1.1f);
            }
        }

        /// <summary>A blocked hit: clang, blue-white sparks, a tiny freeze and a light kick.</summary>
        void OnHitBlocked(Hurtbox target, DamageInfo info)
        {
            Freeze(settings.hitStopBlock);
            Shake(info.Direction, settings.shake * 0.5f);
            EmitSparks(HitPoint(target, info.Direction), -info.Direction, settings.blockSparkColor, settings.sparkCount);
            PlaySound(settings.blockClip, settings.volume, 1f);
        }

        /// <summary>
        /// The air slam hitting the floor: strong hit-stop and shake (the attack's own, or the strongest shared
        /// values), dust both ways along the floor and a heavy thud. Plays even if it hit nothing.
        /// </summary>
        public void PlaySlamLanding(Vector3 feet, AttackDefinition attack, bool freeze)
        {
            float shake = attack != null && attack.cameraShake >= 0f ? attack.cameraShake : settings.shakePlayerHurt;
            if (freeze) // the attacker's own slam; a partner's slam only shakes a little
                Freeze(attack != null && attack.hitStop >= 0f ? attack.hitStop : settings.maxHitStop);
            Shake(Vector2.zero, freeze ? shake : shake * 0.4f);
            var dust = new Color(0.75f, 0.7f, 0.62f);
            Vector3 point = feet + Vector3.up * 0.1f;
            EmitSparks(point, Vector2.right, dust, settings.sparkCount);
            EmitSparks(point, Vector2.left, dust, settings.sparkCount);
            AudioClip clip = attack != null && attack.hitClip != null ? attack.hitClip : settings.heavyHitClip;
            PlaySound(clip, settings.volume, 0.75f);
        }

        /// <summary>A camera kick of the given strength (scaled by the shake setting), e.g. a Ground Slam landing.</summary>
        public void ShakeCamera(float strength) => Shake(Vector2.zero, strength);

        /// <summary>Sparks at a point, e.g. where an ability's projectile hits a wall.</summary>
        public void PlayImpact(Vector3 point, Vector2 direction, Color color, int count) =>
            EmitSparks(point, direction, color, count);

        /// <summary>A one-off sound through the same 2D audio as hits (e.g. an ability firing).</summary>
        public void PlaySfx(AudioClip clip, float volume = 0.8f, float pitch = 1f) => PlaySound(clip, volume, pitch);

        /// <summary>
        /// Whoosh when an attack starts: the attack's own sound if it has one. Longer wind-ups (heavies,
        /// finishers) sound lower, quick lights higher.
        /// </summary>
        public void PlaySwing(AttackDefinition attack)
        {
            float windUp = attack != null ? attack.startup : 0.1f;
            float pitch = Mathf.Lerp(1.15f, 0.72f, Mathf.InverseLerp(0.06f, 0.35f, windUp));
            AudioClip clip = attack != null && attack.swingClip != null ? attack.swingClip : settings.swingClip;
            PlaySound(clip, settings.swingVolume, pitch);
        }

        /// <summary>An enemy was just shocked by Spark: the electric crackle. Its blue sparks come from StunSparks.</summary>
        public void PlayStun() => PlaySound(settings.shockClip, settings.volume, 1f);

        // ------------------------------------------------------------------ effects

        /// <summary>Freezes the game for a moment. Overlapping freezes extend each other up to the max.</summary>
        public void Freeze(float seconds)
        {
            seconds = Mathf.Min(seconds, settings.maxHitStop);
            if (seconds <= 0f)
                return;

            if (!frozen)
            {
                timeScaleBeforeFreeze = Time.timeScale; // respects the debug panel's slow motion
                Time.timeScale = 0f;
                frozen = true;
                resumeAt = Time.unscaledTime + seconds;
            }
            else
            {
                resumeAt = Mathf.Max(resumeAt, Time.unscaledTime + seconds);
            }
        }

        void Unfreeze()
        {
            frozen = false;
            Time.timeScale = timeScaleBeforeFreeze;
        }

        void Shake(Vector2 direction, float strength)
        {
            strength *= settings.shakeAmount;
            if (strength <= 0f)
                return;
            impulse.ImpulseDefinition.ImpulseDuration = settings.shakeDuration;
            var kick = new Vector3(direction.x, -0.5f, 0f).normalized * strength;
            impulse.GenerateImpulseWithVelocity(kick);
        }

        /// <summary>The side of the target facing the attacker, slightly above its middle.</summary>
        static Vector3 HitPoint(Hurtbox target, Vector2 direction)
        {
            Bounds b = target.TryGetComponent(out Collider col) ? col.bounds : new Bounds(target.transform.position, Vector3.one);
            float side = direction.x >= 0f ? -1f : 1f;
            return new Vector3(b.center.x + side * b.extents.x * 0.7f, b.center.y + b.extents.y * 0.15f, b.center.z);
        }

        void EmitSparks(Vector3 point, Vector2 direction, Color color, int count)
        {
            if (sparks == null || count <= 0)
                return;

            var emit = new ParticleSystem.EmitParams
            {
                position = point,
                startColor = color,
                applyShapeToPosition = false,
            };
            var forward = new Vector3(direction.x >= 0f ? 1f : -1f, 0f, 0f);
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, 0f, Random.Range(-65f, 65f)) * forward;
                emit.velocity = dir * Random.Range(4f, 11f) + Vector3.up * Random.Range(0.5f, 3f);
                sparks.Emit(emit, 1);
            }
        }

        void PlaySound(AudioClip clip, float volume, float pitch)
        {
            if (clip == null)
                return;
            audioSource.pitch = pitch * (1f + Random.Range(-settings.pitchVariation, settings.pitchVariation));
            audioSource.PlayOneShot(clip, volume);
        }

        ParticleSystem CreateSparks()
        {
            if (settings.sparkMaterial == null)
                return null;

            var go = new GameObject("HitSparks");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.useUnscaledTime = true; // sparks fly even during hit-stop
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 300;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.gravityModifier = 1.5f;

            var emission = ps.emission;
            emission.rateOverTime = 0f; // only bursts from EmitSparks
            var shape = ps.shape;
            shape.enabled = false;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 1.5f;
            renderer.velocityScale = 0.04f;
            renderer.sharedMaterial = settings.sparkMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            ps.Play();
            return ps;
        }
    }
}
