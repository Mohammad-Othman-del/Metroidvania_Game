using Metroidvania.Input;
using Metroidvania.World;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Spark's Wall Cling (GDD section 4): in the air, push toward a marked wall to stick to it and slide
    /// down slowly; jump to wall-jump away. Only walls with a <see cref="ClimbableSurface"/> work.
    /// No button: it triggers by pushing into a marked wall, like most metroidvania wall grabs.
    /// </summary>
    public class WallClingAbility : AbilityBehaviour
    {
        const float GrabInput = 0.5f; // how hard the stick must push toward the wall to grab it

        [Tooltip("Speed (m/s) Spark slides down while clinging.")]
        [SerializeField, Min(0f)] float slideSpeed = 2f;
        [Tooltip("Sideways speed (m/s) of a wall jump, away from the wall.")]
        [SerializeField, Min(0f)] float wallJumpPush = 7f;
        [Tooltip("Seconds steering is ignored after a wall jump, so the push actually carries Spark out.")]
        [SerializeField, Min(0f)] float wallJumpSteerLock = 0.15f;

        public override bool WantsActivation(in PlayerInputFrame input)
        {
            int wall = Player.Motor.WallDirection;
            return wall != 0
                   && input.Move.x * wall >= GrabInput
                   && ClimbableSurface.Is(Player.Motor.WallCollider)
                   && Player.CanStartWallCling(wall);
        }

        public override void Activate(in PlayerInputFrame input) =>
            Player.EnterWallCling(Player.Motor.WallDirection, slideSpeed, wallJumpPush, wallJumpSteerLock);
    }
}
