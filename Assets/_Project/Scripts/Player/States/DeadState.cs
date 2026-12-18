using Metroidvania.Input;
using UnityEngine;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Out of health: flung back by the final hit, collapsed, no control. Stays here until
    /// <see cref="PlayerController.Teleport"/> (respawn) moves the character on.
    /// </summary>
    public class DeadState : PlayerState
    {
        const float GroundFriction = 25f; // slides to a stop once it lands

        public DeadState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.Dead;

        public override void Enter()
        {
            Player.BeginHurt();
            Player.SetCollapsed(true);
        }

        public override void Exit() => Player.SetCollapsed(false);

        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input) => null;

        public override void Tick(in PlayerInputFrame input, float dt)
        {
            if (Player.Motor.IsGrounded)
            {
                Vector2 v = Player.Velocity;
                Player.Velocity = new Vector2(Mathf.MoveTowards(v.x, 0f, GroundFriction * dt), v.y);
            }
            Player.UncontrolledMovement(dt);
        }
    }
}
