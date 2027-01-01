using Metroidvania.Input;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Spark's Air Dash (GDD section 4): one long dash through the air per jump, for wide gaps.
    /// Once unlocked, pressing Dodge in the air does an Air Dash instead of the short air dodge
    /// (the dodge on the ground is unchanged). Refreshed by landing or grabbing a wall.
    /// Unlike the dodge it has no invulnerability: it is for getting across, not for avoiding hits.
    /// Spark's AirDash clip: held still for a short wind-up, then the dash.
    /// </summary>
    public class AirDashAbility : AbilityBehaviour
    {
        [SerializeField, Min(1f)] float speed = 30f;
        [Tooltip("Seconds the dash lasts. Distance = speed x duration (default 7.2 m).")]
        [SerializeField, Min(0.05f)] float duration = 0.24f;
        [Tooltip("Seconds held still in the air before the dash (the clip's wind-up: 0.12).")]
        [SerializeField, Min(0f)] float windup = 0.12f;
        [Tooltip("Afterimage shown while dashing (also on the partner's screen).")]
        [SerializeField] TrailRenderer trail;

        /// <summary>Metres one Air Dash carries Spark (enemy squads use it to guess where she lands).</summary>
        public float Distance => speed * duration;

        public override bool WantsActivation(in PlayerInputFrame input) => input.DodgePressed && Player.CanStartAirDash;

        public override void Activate(in PlayerInputFrame input)
        {
            int direction = Mathf.Abs(input.Move.x) > 0.1f ? (input.Move.x > 0f ? 1 : -1) : Player.Facing;
            Player.EnterAirDash(direction, speed, duration, windup);
        }

        float airDashTimer;

        void LateUpdate()
        {
            airDashTimer = Player != null && Player.ObservedState == PlayerStateId.AirDash ? airDashTimer + Time.deltaTime : 0f;
            if (trail != null)
                trail.emitting = Player != null && Player.ObservedState == PlayerStateId.AirDash && airDashTimer >= windup;
        }
    }
}
