using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PEETA.ProtectionMachineGuards
{
    /// <summary>Single HMI/door command authority for the virtual cell. Not a real safety PLC.</summary>
    [DisallowMultipleComponent]
    public sealed class PEETACellController : MonoBehaviour
    {
        public enum CellState { Ready, Running, Stopped, DoorOpen, ResetRequired, Emergency, Starting, NotConnected }
        // Preserve the original prefab's serialized fields and input API.
        [Header("Prefab references (preserve existing assignments)")]
        public Transform doorPivot;
        public Renderer redLens, amberLens, greenLens; // legacy serialized references; beacon is now sole writer
        public Transform screenAnchor;
        public GameObject previewStatus;
        public Transform previewStatusPosition;
        public PEETACellInput emergencyInput;
        [Range(1f, 110f)] public float doorOpenDegrees = 95f;
        [Min(1f)] public float doorSpeed = 100f;
        [HideInInspector] public float lampEmission = 2.5f;
        [Header("Scene integration")]
        public PMGRobotBridge robotBridge;
        public PMGStartupBuzzer startupBuzzer;
        [Tooltip("Play a short warning before START or RESUME. With no buzzer assigned, no sound is played.")]
        public bool waitForStartupWarning = true;
        [Header("Notification events - do not connect robot commands a second time")]
        public UnityEvent onStartRequested = new UnityEvent();
        public UnityEvent onStopRequested = new UnityEvent();
        public UnityEvent onResetAccepted = new UnityEvent();
        public UnityEvent onEmergencyEngaged = new UnityEvent();
        public UnityEvent onEmergencyReleased = new UnityEvent();
        public UnityEvent<bool> onRunPermissionChanged = new UnityEvent<bool>();
        public UnityEvent<string> onStatusChanged = new UnityEvent<string>();
        [SerializeField] private CellState state = CellState.NotConnected;
        public static PEETACellController Active { get; private set; }
        public static bool ExternalStartPermitted => !Active || Active.RunPermitted ||
            (Active.resetDispatch && Active.DoorClosed && !Active.DoorHold && !Active.hmiEmergencyPressed);
        public CellState State => state;
        public bool EmergencyLatched => hmiEmergencyPressed; // visual position of the HMI mushroom only
        public bool ManualEmergencyActive => hmiEmergencyPressed || legacyEmergency || manualResetRequired;
        public bool DoorClosed => initialised && !targetOpen && Mathf.Abs(angle) < .1f;
        public bool DoorHold => doorHold;
        public bool Running => robotBridge && robotBridge.IsCycleActive && !doorHold && !ManualEmergencyActive;
        public bool RunPermitted => initialised && robotBridge && robotBridge.IsConfigured && DoorClosed && !doorHold && !ManualEmergencyActive;
        public bool DispatchingLegacyAction { get; private set; }
        public bool HasRobotBridge => robotBridge != null;
        public string DisplayStatus { get; private set; } = "NOT CONNECTED";
        public string OperatorMessage { get; private set; } = "";
        public RobotBeaconController Beacon => robotBridge ? robotBridge.beacon : null;
        private bool targetOpen, doorHold, hmiEmergencyPressed, legacyEmergency, manualResetRequired, stopped, initialised, lastPermission;
        private bool pendingStart, previousCycleActive, resetDispatch;
        private int lastResetFrame = -1;
        private float angle;
        private Quaternion closedRotation;
        private Coroutine startupRoutine;
        private string lastStatus="";
        private void Awake()
        {
            if (Active && Active != this) { Debug.LogError("Only one PMG controller per simulated robot is supported.",this); enabled=false; return; }
            if (!doorPivot) { Debug.LogError("ProtectionMachineGuards: DOOR_Pivot missing.",this); enabled=false; return; }
            Active=this; closedRotation=doorPivot.localRotation; angle=0f; initialised=true;
            if (!robotBridge) robotBridge=GetComponent<PMGRobotBridge>();
            if (!startupBuzzer) startupBuzzer=GetComponentInChildren<PMGStartupBuzzer>(true);
        }
        private void Start()
        {
            if (robotBridge) robotBridge.ResolveReferences();
            previousCycleActive = robotBridge && robotBridge.IsCycleActive;
            Refresh(true);
        }
        private void OnDestroy() { if (Active == this) Active=null; if (Beacon) Beacon.SetGuardOverride(false, RobotBeaconController.RobotCyclePhase.ReadyIdle); }
        private void Update()
        {
            if (!initialised) return;
            angle=Mathf.MoveTowards(angle,targetOpen?doorOpenDegrees:0f,doorSpeed*Time.deltaTime);
            doorPivot.localRotation=closedRotation*Quaternion.AngleAxis(angle,Vector3.up);
            bool cycle=robotBridge && robotBridge.AnyOperationActive;
            if (cycle && !previousCycleActive && RunPermitted) { stopped=false; OperatorMessage=""; }
            previousCycleActive=cycle;
            Refresh(false);
        }
        private void Message(string text) { OperatorMessage=text; Debug.LogWarning("[ProtectionMachineGuards] "+text,this); Refresh(true); }
        private bool ReadyBridge()
        {
            if (robotBridge) robotBridge.ResolveReferences();
            if (robotBridge && robotBridge.IsConfigured) return true;
            Message("ROBOT NOT CONNECTED"); return false;
        }
        public void ToggleDoor() => SetDoorOpen(!targetOpen);
        public void SetDoorOpen(bool open)
        {
            if (!initialised || targetOpen==open) return;
            if (!open) { targetOpen=false; OperatorMessage=""; Refresh(true); return; }
            CancelStartup();
            if (!ReadyBridge()) return;
            // The door may move only AFTER true pause has been confirmed. Existing E-STOP resets the batch,
            // therefore never call it here. A missing adapter leaves the door closed instead of faking a stop.
            if (!robotBridge.TryDoorHold()) { Message("DOOR PAUSE ADAPTER REQUIRED"); return; }
            doorHold=true; targetOpen=true; OperatorMessage=""; Refresh(true);
        }
        public float PlayNewCycleWarning()
        {
            if (!RunPermitted || !startupBuzzer) return 0f;
            startupBuzzer.PlayWarning();
            return waitForStartupWarning ? startupBuzzer.Duration : 0f;
        }
        [ContextMenu("Test / START")]
        public void RequestStart()
        {
            if (!initialised || !ReadyBridge() || pendingStart) return;
            if (!DoorClosed) { Message("CLOSE SAFETY DOOR"); return; }
            if (ManualEmergencyActive || robotBridge.robotMotion.IsEmergencyStopped) { Message("RELEASE E-STOP / RESET REQUIRED"); return; }
            if (doorHold)
            {
                if (robotBridge.HasInterruptedCycle)
                {
                    pendingStart=true;OperatorMessage="";
                    startupRoutine=StartCoroutine(ResumeAfterWarning()); Refresh(true);return;
                }
                if (!robotBridge.TryResumeDoorHold()) { Message("RESUME NOT ACCEPTED"); return; }
                doorHold=false; stopped=false;
            }
            if (robotBridge.AnyOperationActive) { Message("CYCLE ALREADY ACTIVE"); return; }
            if (!robotBridge.InvokeStart()) { Message("SELECT CAPSULE AND QUANTITY / CHECK ORDER"); return; }
            stopped=false;OperatorMessage="";onStartRequested.Invoke();Refresh(true);
        }
        private IEnumerator ResumeAfterWarning()
        {
            yield return null;
            if (startupBuzzer) startupBuzzer.PlayWarning();
            if (startupBuzzer && waitForStartupWarning) yield return new WaitForSecondsRealtime(startupBuzzer.Duration);
            if (!DoorClosed || ManualEmergencyActive || !robotBridge.TryResumeDoorHold())
            { pendingStart=false; startupRoutine=null; Message("RESUME NOT ACCEPTED"); yield break; }
            // Never call InvokeStart here: the original program / batch / voice coroutine continues.
            doorHold=false;pendingStart=false;startupRoutine=null;stopped=false;OperatorMessage="";
            onStartRequested.Invoke();Refresh(true);
        }
        private void CancelStartup()
        {
            if (startupRoutine!=null) StopCoroutine(startupRoutine);
            startupRoutine=null;pendingStart=false;
            if (startupBuzzer) startupBuzzer.CancelWarning();
        }
        [ContextMenu("Test / STOP")]
        public void RequestStop()
        {
            if (!ReadyBridge()) return;
            if (doorHold || ManualEmergencyActive) { Message("SAFETY HOLD ACTIVE"); return; }
            CancelStartup(); if (!robotBridge.Halt(false)) return;
            stopped=true; OperatorMessage="";
            if (Beacon) Beacon.SetWaitingOrWarning();
            onStopRequested.Invoke(); Refresh(true);
        }
        [ContextMenu("Test / RESET")]
        public void RequestReset() => RequestResetFromLegacy(robotBridge ? robotBridge.oldResetButton : null);
        public void RequestResetFromLegacy(ResetCubeButton source)
        {
            if (!initialised || !ReadyBridge() || lastResetFrame==Time.frameCount) return;
            if (!DoorClosed) { Message("RESET BLOCKED: DOOR OPEN"); return; }
            if (hmiEmergencyPressed) { Message("RELEASE HMI E-STOP FIRST"); return; }
            CancelStartup();
            if (!source) source=robotBridge.oldResetButton;
            if (!source) { Message("ASSIGN RESET BUTTON"); return; }
            if (doorHold)
            {
                if (!manualResetRequired) { Message("PRESS START TO RESUME THE PAUSED CYCLE"); return; }
                if (!robotBridge.TryDiscardDoorHoldAfterAbort()) { Message("DOOR HOLD NOT RELEASED"); return; }
                doorHold=false;
            }
            lastResetFrame=Time.frameCount;
            resetDispatch=true;
            try { Dispatch(()=>source.TriggerReset()); } finally { resetDispatch=false; }
            legacyEmergency=false; manualResetRequired=false; stopped=false; OperatorMessage="";
            onResetAccepted.Invoke(); Refresh(true);
        }
        [ContextMenu("Test / E-STOP")]
        public void EngageEmergency()
        {
            if (hmiEmergencyPressed) return;
            if (!ReadyBridge()) return;
            if (!PerformEmergency(robotBridge.oldEmergencyButton)) return;
            hmiEmergencyPressed=true; manualResetRequired=true; Refresh(true);
        }
        public bool RequestEmergencyFromLegacy(EmergencyStop source)
        {
            if (!ReadyBridge() || !PerformEmergency(source)) return false;
            legacyEmergency=true; manualResetRequired=true; Refresh(true); return true;
        }
        private bool PerformEmergency(EmergencyStop source)
        {
            CancelStartup(); if (!source) source=robotBridge.oldEmergencyButton;
            if (!source) { Message("ASSIGN EMERGENCY BUTTON"); return false; }
            if (doorHold) robotBridge.InvalidateDoorCheckpoint();
            bool previous=source.lockUntilReset;
            source.lockUntilReset=true;
            try { Dispatch(()=>source.TriggerEmergencyStop()); }
            finally { source.lockUntilReset=previous; }
            manualResetRequired=true; stopped=true; OperatorMessage="";
            onEmergencyEngaged.Invoke(); onStopRequested.Invoke(); return true;
        }
        [ContextMenu("Test / RELEASE E-STOP")]
        public void ReleaseEmergency()
        {
            if (!hmiEmergencyPressed) return;
            hmiEmergencyPressed=false; manualResetRequired=true;
            // Physical release does not unlock robot motion. RESET performs the actual release.
            onEmergencyReleased.Invoke(); Refresh(true);
        }
        public bool BlocksExternalEmergencyRelease => doorHold || !DoorClosed || ManualEmergencyActive;
        private void Dispatch(Action action)
        {
            DispatchingLegacyAction=true;
            try { action(); } finally { DispatchingLegacyAction=false; }
        }
        [ContextMenu("Test / OPEN OR CLOSE DOOR")]
        public void TestToggleDoor()=>ToggleDoor();
        private void Refresh(bool force)
        {
            if (!initialised) return;
            var beacon=Beacon; bool connected=robotBridge && robotBridge.IsConfigured;
            if (ManualEmergencyActive) { state=hmiEmergencyPressed||legacyEmergency?CellState.Emergency:CellState.ResetRequired; DisplayStatus=state==CellState.Emergency?"EMERGENCY STOP":"RESET REQUIRED"; }
            else if (!DoorClosed) { state=CellState.DoorOpen; DisplayStatus="DOOR OPEN / EMERGENCY"; }
            else if (pendingStart) { state=CellState.Starting; DisplayStatus=doorHold?"RESUME WARNING":"START WARNING"; }
            else if (doorHold) { state=CellState.Stopped; DisplayStatus="DOOR CLOSED - PRESS START"; }
            else if (!connected) { state=CellState.NotConnected; DisplayStatus="ROBOT NOT CONNECTED"; }
            else if (robotBridge.IsPreparing) { state=CellState.Starting; DisplayStatus="PREPARING ORDER"; }
            else if (robotBridge.batchPickAndPlace.IsBatchRunning && robotBridge.batchPickAndPlace.BatchStage=="START WARNING") { state=CellState.Starting; DisplayStatus="START WARNING"; }
            else if (robotBridge.robotProgram.IsRunning && robotBridge.robotProgram.CurrentStep=="PREPARING") { state=CellState.Starting; DisplayStatus="START WARNING"; }
            else if (robotBridge.robotMotion.IsEmergencyStopped || (beacon && beacon.currentPhase==RobotBeaconController.RobotCyclePhase.ErrorState)) { state=CellState.Emergency; DisplayStatus="ROBOT ALARM"; }
            else if (Running) { state=CellState.Running; DisplayStatus=robotBridge.robotProgram.IsRunning?robotBridge.robotProgram.CurrentStep:robotBridge.batchPickAndPlace.IsBatchRunning?robotBridge.batchPickAndPlace.BatchStage:"ROBOT MOVING"; }
            else if (stopped) { state=CellState.Stopped; DisplayStatus="STOPPED"; }
            else if (beacon && beacon.currentPhase==RobotBeaconController.RobotCyclePhase.WaitingOrWarning) { state=CellState.Ready; DisplayStatus="WAITING"; }
            else { state=CellState.Ready; DisplayStatus="SYSTEM READY"; }
            if (beacon)
            {
                bool red=!DoorClosed || ManualEmergencyActive || (connected && robotBridge.robotMotion.IsEmergencyStopped) || (!doorHold && beacon.currentPhase==RobotBeaconController.RobotCyclePhase.ErrorState);
                bool amber=doorHold || pendingStart || state==CellState.Starting || stopped || !connected || (connected && robotBridge.batchPickAndPlace.IsBatchRunning && !robotBridge.robotProgram.IsRunning && !robotBridge.robotMotion.IsMoving);
                beacon.SetGuardOverride(red||amber,red?RobotBeaconController.RobotCyclePhase.ErrorState:RobotBeaconController.RobotCyclePhase.WaitingOrWarning);
            }
            bool permit=RunPermitted;
            if (force||permit!=lastPermission) { lastPermission=permit; onRunPermissionChanged.Invoke(permit); }
            if (force||lastStatus!=DisplayStatus) { lastStatus=DisplayStatus; onStatusChanged.Invoke(DisplayStatus); }
        }
    }
}
