using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Hauler: a big, heavy loader. It lines up with a player, glows orange, then charges in a straight line. It can't turn
    /// or stop once it runs, so make it run into a wall: that dazes it, which is the big opening. If it hits nothing it
    /// stops by itself after a while, or at a ledge. Too heavy to be launched, pushed or made to flinch.
    /// Walking is in <see cref="GroundEnemy"/>; everything else it shares is in <see cref="EnemyBase"/>.
    /// </summary>
    public class Hauler : GroundEnemy
    {
        [Header("Charge")]
        [Tooltip("Starts the warning when the player is at most this far away.")]
        [SerializeField, Min(0f)] float chargeRange = 9f;
        [Tooltip("Looks at the player at least this long before each warning.")]
        [SerializeField, Min(0f)] float settleTime = 0.35f;
        [SerializeField, Min(1f)] float chargeSpeed = 12f;
        [Tooltip("Stops by itself after this many metres if it meets no wall.")]
        [SerializeField, Min(1f)] float chargeDistance = 18f;
        [Tooltip("Seconds it is dazed after running into a wall.")]
        [SerializeField, Min(0f)] float wallDazeTime = 2.2f;
        [SerializeField] AudioClip crashClip;

        float startX;
        State shown;

        protected override void Think()
        {
            switch (state)
            {
                case State.Chase:
                {
                    if (HasLost(target))
                    {
                        Enter(State.Patrol);
                        break;
                    }
                    FaceTarget();
                    Vector2 offset = target.transform.position - transform.position;
                    if (stateTime >= settleTime && IsGrounded && Mathf.Abs(offset.x) <= chargeRange && Mathf.Abs(offset.y) <= verticalRange)
                        Enter(State.Telegraph); // from here on it no longer turns: step aside or jump over it
                    break;
                }

                case State.Telegraph:
                    startX = transform.position.x;
                    base.Think();
                    break;

                case State.Attack:
                    if (WallAhead())
                        Daze(wallDazeTime);
                    else if (LedgeAhead() || Mathf.Abs(transform.position.x - startX) >= chargeDistance)
                        Enter(State.Recover);
                    else
                        base.Think(); // safety limit: the attack's active time
                    break;

                default:
                    base.Think();
                    break;
            }
        }

        protected override float DesiredSpeed() => state == State.Attack ? facing * chargeSpeed : base.DesiredSpeed();

        // Runs on every machine, so both players see and hear the crash.
        protected override void ShowState(State s)
        {
            bool crashed = s == State.Dazed && shown == State.Attack;
            shown = s;
            CombatFeedback feedback = CombatFeedback.Instance;
            if (!crashed || feedback == null || !AttackWarning.IsNearCamera(transform.position, 20f))
                return;
            feedback.ShakeCamera(0.35f);
            feedback.PlayImpact(transform.position + new Vector3(facing * 0.7f, 1f, 0f), new Vector2(-facing, 0f), new Color(0.8f, 0.75f, 0.65f), 18);
            feedback.PlaySfx(crashClip, 0.9f, 0.7f);
        }
    }
}
