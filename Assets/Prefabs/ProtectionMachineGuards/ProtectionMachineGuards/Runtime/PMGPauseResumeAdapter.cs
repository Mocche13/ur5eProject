using UnityEngine;

namespace PEETA.ProtectionMachineGuards
{
    /// <summary>
    /// Contract for a project-specific non-destructive pause. A concrete adapter must be implemented
    /// using the actual RobotProgram / RobotMotionController / BatchPickAndPlace source.
    /// This abstract class is deliberately NOT a working pause implementation.
    /// </summary>
    public abstract class PMGPauseResumeAdapter : MonoBehaviour
    {
        // True if a cycle was suspended and must continue, not start a second order.
        public abstract bool HasInterruptedCycle { get; }
        // Synchronously freeze motion and inhibit ALL new starts without clearing sequence data.
        // Return true only if the simulated motion has stopped and the hold is established.
        public abstract bool TryPauseForDoor();
        // Release the hold, resume the very same suspended order (if any), or release the idle hold.
        public abstract bool TryResumeAfterDoor();
        // Manual E-STOP explicitly invalidates the paused order, but must keep the door interlocked.
        public abstract void AbortPreservedCycle();
        // Called only when the door is physically closed and the operator explicitly requests RESET after abort.
        public abstract bool TryDiscardDoorHoldAfterAbort();
    }
}
