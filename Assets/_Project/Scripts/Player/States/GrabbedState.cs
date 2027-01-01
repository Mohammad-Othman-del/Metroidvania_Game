using Metroidvania.Input;

namespace Metroidvania.Player.States
{
    /// <summary>
    /// Held by a Cargo Claw: carried along with it and unable to act. Ends when the claw lets go, because the partner hit
    /// it, it was shocked or destroyed, or it squeezed and dropped him (see PlayerController.EnterGrab and LeaveGrab).
    /// </summary>
    public class GrabbedState : PlayerState
    {
        public GrabbedState(PlayerController player) : base(player) { }

        public override PlayerStateId Id => PlayerStateId.Grabbed;

        public override void Exit() => Player.EndGrab();

        // The claw disappeared without letting go (e.g. the arena was reset): fall.
        public override PlayerStateId? CheckTransitions(in PlayerInputFrame input) =>
            Player.GrabPoint == null ? PlayerStateId.Fall : null;

        public override void Tick(in PlayerInputFrame input, float dt) => Player.GrabbedMovement(dt);
    }
}
