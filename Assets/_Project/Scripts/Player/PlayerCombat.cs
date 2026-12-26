using System;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Player
{
    /// <summary>
    /// A character's attacks and the hitbox they use. Forge and Spark assign different
    /// <see cref="AttackDefinition"/> assets and combo trees (<see cref="ComboDefinition"/>) here;
    /// the Attack state does the timing.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    [DisallowMultipleComponent]
    public class PlayerCombat : MonoBehaviour
    {
        const float HitboxDepth = 2f; // generous along Z so nothing on the gameplay plane slips past

        [SerializeField] AttackDefinition lightAttack;
        [Tooltip("Ground and air combos (Light/Heavy trees, launcher). Empty = only the single light attack above.")]
        [SerializeField] ComboDefinition combo;
        [Tooltip("Shared combo, launch and slam values (SO_CombatTuning).")]
        [SerializeField] CombatTuning tuning;
        [Tooltip("Hitbox under the mirrored Visual child, so it faces the same way as the character.")]
        [SerializeField] Hitbox hitbox;

        public AttackDefinition LightAttack => lightAttack;
        public ComboDefinition Combo => combo;
        public CombatTuning Tuning => tuning;
        public bool HasCombos => combo != null && tuning != null && hitbox != null;
        public Hitbox Hitbox => hitbox;
        public bool CanAttack => lightAttack != null && hitbox != null;

        /// <summary>An attack began (wind-up starts). For sound, animation and effects later.</summary>
        public event Action<AttackDefinition> AttackStarted;

        /// <summary>
        /// Play this attack clip, fitted to this many seconds (0 = loop until the next request). Normal attacks
        /// ask once; the air slam asks for its _Start, _Loop and _Land parts. The model's animator listens.
        /// </summary>
        public event Action<string, float> AnimationRequested;

        PlayerController player;
        Abilities.ChargedFistsAbility chargedFists;

        void Awake()
        {
            player = GetComponent<PlayerController>();
            chargedFists = GetComponent<Abilities.ChargedFistsAbility>();
        }

        void OnEnable()
        {
            if (hitbox != null)
                hitbox.Hit += OnHitLanded;
        }

        void OnDisable()
        {
            if (hitbox != null)
                hitbox.Hit -= OnHitLanded;
        }

        internal void RequestAnimation(string clip, float duration)
        {
            if (!string.IsNullOrEmpty(clip))
                AnimationRequested?.Invoke(clip, duration);
        }

        // ------------------------------------------------------------------ what combo hits do to bodies

        /// <summary>How far in front of the target the attacker should be for air attacks to connect.</summary>
        float AirHitDistance
        {
            get
            {
                ComboStep first = combo != null ? combo.FirstStep(ComboButton.Light, air: true) : null;
                return first != null && first.attack != null ? first.attack.hitboxCenter.x : 1f;
            }
        }

        /// <summary>Online, the host keeps an airborne enemy up a little longer so lag never drops it mid-combo.</summary>
        float HoldExtra => tuning != null && DamageSystem.Network != null ? tuning.hostHoldExtra : 0f;

        /// <summary>
        /// One of this character's hits landed (detected on this machine). Launchers launch, air lights hold,
        /// the air finisher knocks away, the slam carries down. Enemies that can't be launched just take the damage.
        /// </summary>
        void OnHitLanded(Hurtbox target, DamageInfo info)
        {
            AttackDefinition attack = info.Attack;
            ComboRunner runner = player != null ? player.ComboRunner : null;
            if (attack == null || runner == null || tuning == null || runner.Current == null || runner.Current.attack != attack)
                return;

            AirborneBody body = target.OwnerObject != null ? target.OwnerObject.GetComponent<AirborneBody>() : null;
            switch (attack.kind)
            {
                case AttackKind.Launcher:
                {
                    if (body == null || runner.IsLauncherRising)
                        return; // can't be launched: the attacker stays on the ground
                    float height = Mathf.Min(tuning.launchHeight, player.Settings.jumpHeight); // never above a full jump
                    float sideX = player.transform.position.x + player.Facing * AirHitDistance;
                    if (!body.Launch(height, tuning.launchRiseTime, sideX, tuning.comboResetDelay + HoldExtra, player))
                        return;
                    runner.OnLauncherHit();
                    player.BeginLauncherRise(height, tuning.launchRiseTime);
                    break;
                }

                case AttackKind.AirHold:
                    if (runner.OnAirHoldHit())
                    {
                        if (body != null)
                            body.Hold(runner.WindowLeft + HoldExtra, player);
                        player.FollowHeldTarget(target.OwnerObject.transform.position.x, AirHitDistance, tuning.airFollowMax);
                    }
                    break;

                case AttackKind.AirKnockAway:
                    if (body != null)
                        body.KnockAway(info.Direction, attack.knockback, attack.knockbackUp, gameObject);
                    break;

                case AttackKind.AirSlam:
                    if (body != null && !player.IsGrounded)
                        body.Slam(tuning.airSlamSpeed, gameObject);
                    break;
            }
        }

        /// <summary>The air slam touched down: hitbox off, the big impact, then its landing clip during recovery.</summary>
        internal void OnAirSlamLanded(AttackDefinition attack)
        {
            hitbox.Deactivate();
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
                feedback.PlaySlamLanding(transform.position, attack, freeze: true);
            RequestAnimation(attack.animationClip + "_Land", attack.recovery);
            SlamLanded?.Invoke();
        }

        /// <summary>This character's air slam landed (the network tells the partner).</summary>
        public event Action SlamLanded;

        /// <summary>
        /// The combo step playing right now, as its network id (index in the combo), or -1. The host uses it to
        /// check a client's hit and to read the damage from its own data.
        /// </summary>
        public int CurrentStepIndex
        {
            get
            {
                ComboRunner runner = player != null ? player.ComboRunner : null;
                return runner != null && runner.Current != null && combo != null ? combo.IndexOf(runner.Current) : -1;
            }
        }

        // ------------------------------------------------------------------ the partner's copy (online)

        AttackDefinition remoteAttack;
        float remoteStrikeAt;
        bool remoteStruck;

        /// <summary>
        /// Online, on machines that only display this character: show combo step <paramref name="index"/> (its slash at
        /// the right moment and its clip). Its hitbox never deals damage here.
        /// </summary>
        public void PlayRemoteStep(int index)
        {
            ComboStep step = combo != null ? combo.At(index) : null;
            if (step == null || step.attack == null || hitbox == null)
                return;
            remoteAttack = step.attack;
            remoteStrikeAt = Time.time + remoteAttack.startup;
            remoteStruck = false;
            BeginSwing(remoteAttack);
            if (remoteAttack.kind == AttackKind.AirSlam)
                RequestAnimation(remoteAttack.animationClip + "_Start", remoteAttack.startup);
            else
                RequestAnimation(remoteAttack.animationClip, remoteAttack.TotalTime);
        }

        /// <summary>Online: the partner's air slam landed. Dust and thud here (the freeze is only for the attacker).</summary>
        public void PlayRemoteSlamLanding()
        {
            if (hitbox != null)
                hitbox.Deactivate();
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null && remoteAttack != null)
                feedback.PlaySlamLanding(transform.position, remoteAttack, freeze: false);
            if (remoteAttack != null)
                RequestAnimation(remoteAttack.animationClip + "_Land", remoteAttack.recovery);
            remoteAttack = null;
        }

        void Update()
        {
            // Partner's copy: switch the slash on when the remote attack's wind-up is over.
            if (remoteAttack == null || remoteStruck || Time.time < remoteStrikeAt)
                return;
            remoteStruck = true;
            hitbox.Activate(remoteAttack);
            if (remoteAttack.kind == AttackKind.AirSlam)
                RequestAnimation(remoteAttack.animationClip + "_Loop", 0f);
        }

        /// <summary>The hitbox just switched on.</summary>
        public event Action<AttackDefinition> AttackStruck;

        /// <summary>Starts a swing: shapes the hitbox for this attack.</summary>
        internal void BeginSwing(AttackDefinition attack)
        {
            hitbox.Deactivate();
            hitbox.SetShape(
                new Vector3(attack.hitboxCenter.x, attack.hitboxCenter.y, 0f),
                new Vector3(attack.hitboxSize.x, attack.hitboxSize.y, HitboxDepth));
            AttackStarted?.Invoke(attack);

            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
                feedback.PlaySwing(attack);
        }

        /// <summary>The wind-up is over: the hitbox goes live for the attack's active time.</summary>
        internal void Strike(AttackDefinition attack)
        {
            // Forge's Charged Fists: a charged punch is a shock punch (bonus damage, harder knockback, breaks shields).
            if (chargedFists != null && chargedFists.TryConsumeShock())
                hitbox.ActivateShock(attack, chargedFists.BonusDamage, chargedFists.KnockbackScale);
            else
                hitbox.Activate(attack);
            AttackStruck?.Invoke(attack);
        }

        /// <summary>The swing ended or was cancelled.</summary>
        internal void EndSwing() => hitbox.Deactivate();
    }
}
