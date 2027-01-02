using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// A target for testing attacks: recoils when hit, shows its health and combo count,
    /// and never stays dead. It refills after "dying" or after a few seconds without being hit.
    /// The white hit flash comes from <see cref="HitFlash"/> on the same object.
    /// With a <see cref="CharacterMotor"/> and <see cref="AirborneBody"/> (Combat > Setup Launchable Enemies) it can
    /// be launched, held and slammed like a light enemy; afterwards it walks back to where it was placed.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class TrainingDummy : MonoBehaviour
    {
        [Tooltip("Child that holds the visuals; it is pushed back when hit and springs back.")]
        [SerializeField] Transform visual;
        [Tooltip("Recoil distance in metres for a hit with 6 m/s knockback; scales with knockback.")]
        [SerializeField, Min(0f)] float recoilDistance = 0.25f;
        [SerializeField, Min(0.01f)] float recoilReturnTime = 0.15f;
        [Tooltip("Seconds after reaching zero health before refilling.")]
        [SerializeField, Min(0f)] float refillAfterDeath = 1f;
        [Tooltip("Seconds without being hit before refilling and resetting the combo count.")]
        [SerializeField, Min(0.5f)] float refillWhenIdle = 3f;
        [Tooltip("Walking speed back to its spot after being launched (needs a CharacterMotor).")]
        [SerializeField, Min(0f)] float returnSpeed = 2.5f;
        [Tooltip("Seconds without being hit before it walks back.")]
        [SerializeField, Min(0f)] float returnDelay = 1f;
        [SerializeField, Min(0f)] float gravity = 35f;

        Health health;
        CharacterMotor motor;
        AirborneBody airborne;
        Vector3 home;
        Vector2 velocity;
        Vector3 visualRest;
        float recoil;
        float lastHitTime = float.NegativeInfinity;
        float refillAt = float.PositiveInfinity;
        int comboHits;
        int comboDamage;

        void Awake()
        {
            health = GetComponent<Health>();
            motor = GetComponent<CharacterMotor>();
            airborne = GetComponent<AirborneBody>();
            home = transform.position;
            if (visual != null)
                visualRest = visual.localPosition;
        }

        void OnEnable()
        {
            health.Damaged += OnDamaged;
            health.Died += OnDied;
        }

        void OnDisable()
        {
            health.Damaged -= OnDamaged;
            health.Died -= OnDied;
        }

        void OnDamaged(DamageInfo info)
        {
            lastHitTime = Time.time;
            comboHits++;
            comboDamage += info.Amount;
            recoil = Mathf.Sign(info.Direction.x) * recoilDistance * Mathf.Clamp(info.Knockback / 6f, 0.5f, 2f);
            Debug.Log($"[TrainingDummy] {info}. Health {health.Current}/{health.Max}, combo {comboHits} hits / {comboDamage} dmg", this);
        }

        void OnDied(DamageInfo info) => refillAt = Time.time + refillAfterDeath;

        void Update()
        {
            if (HitStop.IsPaused(gameObject))
                return; // hit-stop: it holds still with the attacker
            if (visual != null)
            {
                recoil = Mathf.MoveTowards(recoil, 0f, recoilDistance * 2f / recoilReturnTime * Time.deltaTime);
                visual.localPosition = visualRest + new Vector3(recoil, 0f, 0f);
            }

            bool idle = Time.time - lastHitTime > refillWhenIdle;
            if (Time.time >= refillAt || (idle && (comboHits > 0 || health.Current < health.Max)))
                Refill();

            StandOrWalkHome();
        }

        /// <summary>Not in a combo's hands: stays on the floor and, after a quiet moment, walks back to its spot.</summary>
        void StandOrWalkHome()
        {
            if (motor == null || (airborne != null && airborne.IsBusy) || !DamageSystem.IsAuthority)
                return;
            float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            if (dt <= 0f)
                return;

            float dx = home.x - transform.position.x;
            bool walk = Time.time - lastHitTime > returnDelay && Mathf.Abs(dx) > 0.05f;
            velocity.x = walk ? Mathf.Sign(dx) * Mathf.Min(returnSpeed, Mathf.Abs(dx) / dt) : 0f;
            velocity.y = motor.IsGrounded && velocity.y <= 0f ? 0f : Mathf.Max(velocity.y - gravity * dt, -25f);
            velocity = motor.Move(velocity, dt);
        }

        void Refill()
        {
            if (!health.IsMirror) // online, the host refills it and the value syncs to everyone
                health.RestoreFull();
            refillAt = float.PositiveInfinity;
            comboHits = 0;
            comboDamage = 0;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        GUIStyle labelStyle;

        // Small readout above the dummy, visible in the Game view while testing.
        void OnGUI()
        {
            Camera cam = Camera.main;
            if (cam == null || health == null)
                return;

            Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * 2.4f);
            if (screen.z < 0f)
                return;

            labelStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(18 * Screen.height / 1080f),
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
            };

            string text = health.IsDead ? "KO" : $"{health.Current}/{health.Max}";
            if (comboHits > 0)
                text += $"   combo {comboHits}";
            GUI.Label(new Rect(screen.x - 120f, Screen.height - screen.y - 15f, 240f, 30f), text, labelStyle);
        }
#endif
    }
}
