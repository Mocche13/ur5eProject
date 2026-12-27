using UnityEngine;
using UnityEngine.Events;

namespace PEETA.ProtectionMachineGuards
{
    /// <summary>Adapter for the existing simulated UR5e. Do not use for real machinery.</summary>
    [DisallowMultipleComponent]
    public sealed class PMGRobotBridge : MonoBehaviour
    {
        [Header("Assign the existing scene objects, not new robot scripts")]
        public RobotProgram robotProgram;
        public RobotMotionController robotMotion;
        public UR5eRobotModel robotModel;
        public BatchPickAndPlace batchPickAndPlace;
        public CapsuleCatalogUI catalogUI;
        public EmergencyStop oldEmergencyButton;
        public ResetCubeButton oldResetButton;
        public RobotBeaconController beacon;
        [Header("Door pause/resume")]
        public PMGPauseResumeAdapter doorPauseAdapter;
        public bool IsCycleActive => (robotProgram && robotProgram.IsRunning) ||
            (batchPickAndPlace && batchPickAndPlace.IsBatchRunning) || (robotMotion && robotMotion.HasActiveMove);
        public bool IsPreparing => catalogUI && (catalogUI.IsPreparingRobotStart || (catalogUI.peetaDirector && catalogUI.peetaDirector.IsLaunching));
        public bool AnyOperationActive => IsCycleActive || IsPreparing;
        public bool IsConfigured => robotProgram && robotMotion && robotModel && batchPickAndPlace && catalogUI &&
            oldEmergencyButton && oldResetButton && beacon &&
            robotProgram.motion == robotMotion && robotMotion.robot == robotModel &&
            batchPickAndPlace.robotProgram == robotProgram && catalogUI.batchPickAndPlace == batchPickAndPlace;
        public void ResolveReferences()
        {
            if (oldEmergencyButton != null)
            {
                if (!robotProgram) robotProgram = oldEmergencyButton.robotProgram;
                if (!robotMotion) robotMotion = oldEmergencyButton.robotMotion;
                if (!robotModel) robotModel = oldEmergencyButton.robotModel;
                if (!batchPickAndPlace) batchPickAndPlace = oldEmergencyButton.batchPickAndPlace;
                if (!catalogUI) catalogUI = oldEmergencyButton.catalogUI;
                if (!beacon) beacon = oldEmergencyButton.beacon;
            }
            if (oldResetButton != null)
            {
                if (!robotProgram) robotProgram = oldResetButton.robotProgram;
                if (!robotMotion) robotMotion = oldResetButton.robotMotion;
                if (!robotModel) robotModel = oldResetButton.robotModel;
                if (!batchPickAndPlace) batchPickAndPlace = oldResetButton.batchPickAndPlace;
                if (!catalogUI) catalogUI = oldResetButton.catalogUI;
                if (!beacon) beacon = oldResetButton.beacon;
            }
            if (!robotMotion && robotProgram) robotMotion = robotProgram.motion;
            if (!robotModel && robotMotion) robotModel = robotMotion.robot;
            if (!beacon && robotProgram) beacon = robotProgram.beacon;
            if (!beacon && robotMotion) beacon = robotMotion.beacon;
            if (!doorPauseAdapter) doorPauseAdapter=GetComponent<PMGExactPauseResumeAdapter>();
            if (!doorPauseAdapter && Application.isPlaying) doorPauseAdapter=gameObject.AddComponent<PMGExactPauseResumeAdapter>();
            if (doorPauseAdapter is PMGExactPauseResumeAdapter exact) exact.bridge=this;
        }
        private bool Check()
        {
            ResolveReferences();
            if (IsConfigured) return true;
            Debug.LogError("[ProtectionMachineGuards] Assign RobotProgram, RobotMotionController, UR5eRobotModel, BatchPickAndPlace and CapsuleCatalogUI on PMGRobotBridge.", this);
            return false;
        }
        // These are the exact stop/reset APIs used by the uploaded EmergencyStop.cs.
        // ForceStopBatch + ForceResetState deliberately terminate the batch; they do NOT preserve a resumable execution point.
        public bool Halt(bool emergencyLock)
        {
            if (!Check()) return false;
            catalogUI.CancelPendingRobotStart();
            if (emergencyLock) robotMotion.SetEmergencyStop(true);
            batchPickAndPlace.ForceStopBatch();
            robotProgram.ForceResetState();
            if (emergencyLock) robotMotion.SetEmergencyStop(true); // retain lock after the program reset
            else { robotMotion.Stop(); robotMotion.StopAllCoroutines(); }
            robotModel.FreezeAtCurrentPose();
            if (robotProgram.grippers != null)
                foreach (Clamping gripper in robotProgram.grippers) if (gripper) gripper.StopGripper();
            if (oldEmergencyButton && oldEmergencyButton.grippers != null)
                foreach (Clamping gripper in oldEmergencyButton.grippers) if (gripper) gripper.StopGripper();
            return true;
        }
        public bool ReleaseMotionLock()
        {
            if (!Check()) return false;
            robotMotion.SetEmergencyStop(false);
            return true;
        }
        public bool TryDoorHold()
        {
            if (!Check() || !doorPauseAdapter)
            {
                Debug.LogWarning("[ProtectionMachineGuards] Door held closed: true robot pause/resume adapter is not configured. Do not use the destructive emergency reset for the door.", this);
                return false;
            }
            // No ForceStopBatch, ForceResetState, StopAllCoroutines or FreezeAtCurrentPose here.
            return doorPauseAdapter.TryPauseForDoor();
        }
        public bool TryResumeDoorHold() => doorPauseAdapter && doorPauseAdapter.TryResumeAfterDoor();
        public bool HasInterruptedCycle => doorPauseAdapter && doorPauseAdapter.HasInterruptedCycle;
        public void InvalidateDoorCheckpoint() { if (doorPauseAdapter) doorPauseAdapter.AbortPreservedCycle(); }
        public bool TryDiscardDoorHoldAfterAbort() => doorPauseAdapter && doorPauseAdapter.TryDiscardDoorHoldAfterAbort();
        public bool InvokeStart()
        {
            if (!Check() || AnyOperationActive) return false;
            return catalogUI.TryStartSelectedOrder();
        }
    }
}
