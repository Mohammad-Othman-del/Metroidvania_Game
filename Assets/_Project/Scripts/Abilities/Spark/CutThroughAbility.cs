using Metroidvania.Combat;
using Metroidvania.Input;
using Metroidvania.Player;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Spark's Cut Through (full game ability), with his sword: hold Ability 3 (F / R3) anywhere on the ground. Spark
    /// stands still and charges for about 0.6 s, then slashes, sending a wave forward along the ground. The wave damages
    /// every enemy it passes through, cuts marked bars, grates and chains it touches (and keeps going), and breaks on
    /// walls. Letting go early or dodging cancels it with no slash.
    /// Online the slasher's machine decides the hits and cuts (the host checks them like other projectiles); the
    /// partner sees the charge and a wave that damages nothing.
    /// </summary>
    public class CutThroughAbility : AbilityBehaviour
    {
        [Tooltip("Seconds of charging before the slash.")]
        [SerializeField, Min(0.05f)] float chargeTime = 0.6f;
        [Tooltip("The wave the sword sends out (Prefabs/Abilities/SlashWave).")]
        [SerializeField] SlashWave wavePrefab;
        [SerializeField, Min(1f)] float waveSpeed = 20f;
        [Tooltip("How far the wave travels, in metres.")]
        [SerializeField, Min(1f)] float waveRange = 10f;
        [Tooltip("Height of the wave, from just above the floor.")]
        [SerializeField, Min(0.3f)] float waveHeight = 1.9f;
        [SerializeField, Min(1)] int damage = 3;
        [SerializeField, Min(0f)] float knockback = 6f;
        [Tooltip("Shown at Spark's hand while charging (a placeholder glow until the sword exists).")]
        [SerializeField] Transform chargeVisual;
        [Tooltip("Where the charge glow sits, from Spark's feet, facing right.")]
        [SerializeField] Vector2 handOffset = new(0.45f, 1.1f);
        [SerializeField] AudioClip chargeClip;
        [SerializeField] AudioClip slashClip;

        float chargeStartedAt = -1f;
        float remoteFireAt = -1f;

        public override bool WantsActivation(in PlayerInputFrame input) => input.Ability3Pressed && Player.CanStartChargedAction;

        public override void Activate(in PlayerInputFrame input)
        {
            if (!Player.EnterChargedAction(chargeTime, AbilityButton.Ability3, OnCharged, null))
                return;
            Play(chargeClip, 1.4f);
        }

        /// <summary>Partner's machine: the slasher started charging. If they're still charging when it's done, show the wave.</summary>
        public override void ActivateRemote() => remoteFireAt = Time.time + chargeTime;

        void OnCharged() => Slash(showOnly: false);

        void Slash(bool showOnly)
        {
            Play(slashClip, 1.25f);
            if (wavePrefab == null)
                return;
            float radius = TryGetComponent(out CapsuleCollider capsule) ? capsule.radius : 0.35f;
            int facing = Player.Facing;
            Vector3 origin = transform.position + new Vector3(facing * (radius + 0.25f), 0.15f + waveHeight * 0.5f, 0f);
            SlashWave wave = Instantiate(wavePrefab, origin, Quaternion.identity);
            wave.Launch(facing, waveSpeed, waveRange, waveHeight, damage, knockback, gameObject, showOnly);
        }

        void Update()
        {
            // Partner's copy: fire the visual wave once the remote charge would be done, if they didn't let go.
            if (remoteFireAt < 0f || Time.time < remoteFireAt)
                return;
            remoteFireAt = -1f;
            if (Player != null && Player.ObservedState == PlayerStateId.Cut)
                Slash(showOnly: true);
        }

        // The charge glow, on every screen: it grows while Spark charges.
        void LateUpdate()
        {
            if (chargeVisual == null || Player == null)
                return;
            bool charging = Player.ObservedState == PlayerStateId.Cut;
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
