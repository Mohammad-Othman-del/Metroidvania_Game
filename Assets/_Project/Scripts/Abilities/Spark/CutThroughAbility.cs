using Metroidvania.Combat;
using Metroidvania.Input;
using Metroidvania.Player;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Spark's Cut Through (full game ability), with his sword: hold Ability 3 (F / R3) anywhere on the ground, with the
    /// sword in hand (not while it is thrown). Spark stands still and charges (0.8 s), then keeps the charge as long as the
    /// button stays held. Letting go slashes: 0.317 s later a 3.2 m tall wave leaves the sword, 2.1 m in front of him, and
    /// flies forward along the ground. The wave damages every enemy it passes through, cuts marked bars, grates and chains
    /// it touches (and keeps going), and breaks on walls. Letting go before the charge is full, or dodging, cancels it with
    /// no slash. With his model the wave leaves on the clip's own moment (SparkAnimator.WaveReleased).
    /// Online the slasher's machine decides the hits and cuts (the host checks them like other projectiles); the
    /// partner sees the charge, the release and a wave that damages nothing.
    /// </summary>
    public class CutThroughAbility : AbilityBehaviour
    {
        const byte ReleasedEvent = 1;

        [Tooltip("Seconds of charging before the slash can be released (Spark's CutThrough_Charge clip: 0.8).")]
        [SerializeField, Min(0.05f)] float chargeTime = 0.8f;
        [Tooltip("Seconds from letting go to the wave leaving the sword (CutThrough_Slash: 0.317).")]
        [SerializeField, Min(0f)] float fireDelay = 0.317f;
        [Tooltip("Seconds after the wave before he moves again (the rest of the 1.30 s slash clip).")]
        [SerializeField, Min(0f)] float afterFire = 0.983f;
        [Tooltip("The wave the sword sends out (Prefabs/Abilities/SlashWave).")]
        [SerializeField] SlashWave wavePrefab;
        [SerializeField, Min(1f)] float waveSpeed = 20f;
        [Tooltip("How far the wave travels, in metres.")]
        [SerializeField, Min(1f)] float waveRange = 10f;
        [Tooltip("Height of the wave (it is centred on its starting point, 1.6 m up).")]
        [SerializeField, Min(0.3f)] float waveHeight = 3.2f;
        [Tooltip("Where the wave starts without a model, from Spark's feet, facing right (the model's WavePosition).")]
        [SerializeField] Vector2 waveStart = new(2.1f, 1.6f);
        [Tooltip("Walls between Spark and the wave's start: it starts in front of the wall instead, so it never cuts through one.")]
        [SerializeField] LayerMask wallLayers;
        [SerializeField, Min(1)] int damage = 3;
        [SerializeField, Min(0f)] float knockback = 6f;
        [Tooltip("Shown at Spark's hand while charging, only when he has no animated model (the model shows its own arc).")]
        [SerializeField] Transform chargeVisual;
        [Tooltip("Where the charge glow sits, from Spark's feet, facing right.")]
        [SerializeField] Vector2 handOffset = new(0.45f, 1.1f);
        [SerializeField] AudioClip chargeClip;
        [SerializeField] AudioClip slashClip;

        SparkAnimator model;
        SpikeThrowAbility spikeThrow;
        float chargeStartedAt = -1f;
        float remoteFireAt = -1f;
        float fallbackAt = -1f;
        bool released, slashed;

        public float ChargeTime => chargeTime;

        protected override void Awake()
        {
            base.Awake();
            model = GetComponentInChildren<SparkAnimator>(true);
            spikeThrow = GetComponent<SpikeThrowAbility>();
            if (wallLayers == 0)
                wallLayers = LayerMask.GetMask("Default", "Ground");
        }

        void OnEnable()
        {
            if (model != null)
                model.WaveReleased += OnWaveReleased;
        }

        void OnDisable()
        {
            if (model != null)
                model.WaveReleased -= OnWaveReleased;
        }

        /// <summary>The sword is in his hand (it can't cut while it is thrown).</summary>
        bool HasSword => spikeThrow == null || spikeThrow.SpikeInHand;

        public override bool WantsActivation(in PlayerInputFrame input) => input.Ability3Pressed && HasSword && Player.CanStartChargedAction;

        public override void Activate(in PlayerInputFrame input)
        {
            if (!Player.EnterChargedAction(chargeTime, AbilityButton.Ability3, true, fireDelay, afterFire,
                    OnReleased, OnCutTime, _ => fallbackAt = -1f))
                return;
            released = slashed = false;
            fallbackAt = -1f;
            if (model != null)
                model.StartCut(Player.Facing);
            Play(chargeClip, 1.4f);
        }

        // The moment the wave is due. With the model its clip says when (WaveReleased); this is the backstop.
        void OnCutTime()
        {
            if (model == null)
                SlashOnce(showOnly: false);
            else
                fallbackAt = Time.time + 0.1f;
        }

        void OnWaveReleased()
        {
            if (Player == null)
                return;
            if (Player.isActiveAndEnabled)
            {
                if (released && Player.State == PlayerStateId.Cut)
                    SlashOnce(showOnly: false);
            }
            else if (remoteFireAt >= 0f)
            {
                remoteFireAt = -1f;
                Slash(showOnly: true);
            }
        }

        void SlashOnce(bool showOnly)
        {
            if (slashed)
                return;
            slashed = true;
            fallbackAt = -1f;
            Slash(showOnly);
        }

        void OnReleased()
        {
            released = true;
            if (model != null)
                model.ReleaseCut();
            SendRemoteEvent(ReleasedEvent);
        }

        /// <summary>Partner's machine: the slasher started charging.</summary>
        public override void ActivateRemote()
        {
            released = false;
            remoteFireAt = -1f;
            if (model != null)
                model.StartCut(Player.Facing);
        }

        /// <summary>Partner's machine: the slasher let go. The cut lands (as a harmless wave) after the same delay.</summary>
        public override void OnRemoteEvent(byte code)
        {
            if (code != ReleasedEvent)
                return;
            released = true;
            if (model != null)
                model.ReleaseCut();
            remoteFireAt = Time.time + fireDelay + 0.1f; // backstop if the clip's moment doesn't come
        }

        void Slash(bool showOnly)
        {
            Play(slashClip, 1.25f);
            if (wavePrefab == null)
                return;
            int facing = Player.Facing;
            Vector3 origin = model != null
                ? model.WavePosition
                : transform.position + new Vector3(facing * waveStart.x, waveStart.y, 0f);
            origin.z = transform.position.z;
            // A wall closer than the start: the wave starts just in front of it (and breaks on it).
            Vector3 from = new(transform.position.x, origin.y, origin.z);
            float ahead = Mathf.Abs(origin.x - from.x);
            if (Physics.Raycast(from, new Vector3(facing, 0f, 0f), out RaycastHit wall, ahead, wallLayers, QueryTriggerInteraction.Ignore))
                origin.x = from.x + facing * Mathf.Max(0.3f, wall.distance - 0.2f);
            SlashWave wave = Instantiate(wavePrefab, origin, Quaternion.identity);
            wave.Launch(facing, waveSpeed, waveRange, waveHeight, damage, knockback, gameObject, showOnly);
        }

        void Update()
        {
            // The clip's moment didn't come (cut short?): the wave leaves anyway while he is still cutting.
            if (fallbackAt >= 0f && Time.time >= fallbackAt)
            {
                fallbackAt = -1f;
                if (Player != null && Player.State == PlayerStateId.Cut)
                    SlashOnce(showOnly: false);
            }

            // Partner's copy: the visual wave once the remote cut lands, if they're still cutting.
            if (remoteFireAt < 0f || Time.time < remoteFireAt)
                return;
            remoteFireAt = -1f;
            if (Player != null && Player.ObservedState == PlayerStateId.Cut)
                Slash(showOnly: true);
        }

        // The placeholder charge glow (no model only), on every screen: it grows while Spark charges.
        void LateUpdate()
        {
            if (chargeVisual == null || Player == null)
                return;
            bool charging = model == null && Player.ObservedState == PlayerStateId.Cut && !released;
            if (charging && chargeStartedAt < 0f)
                chargeStartedAt = Time.time;
            else if (!charging)
                chargeStartedAt = -1f;

            if (chargeVisual.gameObject.activeSelf != charging)
                chargeVisual.gameObject.SetActive(charging);
            if (!charging)
                return;
            float t = Mathf.Clamp01((Time.time - chargeStartedAt) / chargeTime);
            chargeVisual.localPosition = new Vector3(Player.Facing * handOffset.x, handOffset.y, 0f);
            chargeVisual.localScale = Vector3.one * Mathf.Lerp(0.1f, 0.45f, t);
        }

        static void Play(AudioClip clip, float pitch)
        {
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null && clip != null)
                feedback.PlaySfx(clip, 0.7f, pitch);
        }
    }
}
