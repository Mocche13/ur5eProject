using System.Collections;
using UnityEngine;
using PEETA.ProtectionMachineGuards;

/// <summary>MoveJ in joint space; a guard hold preserves the target and coroutine.</summary>
[RequireComponent(typeof(UR5eRobotModel))]
public class RobotMotionController : MonoBehaviour
{
    public UR5eRobotModel robot;
    [Header("Torretta Andon / Semaforo")]
    public RobotBeaconController beacon;
    [Header("MoveJ (spazio dei giunti)")]
    public float jointSpeedDeg = 60f;
    public float jointAccelDeg = 120f;
    [Header("Cinematica inversa")]
    public IKSettings ikSettings = new IKSettings();
    public bool IsMoving { get; private set; }
    public bool LastMoveSucceeded { get; private set; } = true;
    public bool IsEmergencyStopped { get; private set; }
    public bool IsGuardPaused { get; private set; }
    public bool HasActiveMove { get; private set; }
    public bool BlocksNewMotion => IsEmergencyStopped || IsGuardPaused || !PEETACellController.ExternalStartPermitted;
    private int runId, pauseVersion;

    private void Awake()
    {
        if (!robot) robot=GetComponent<UR5eRobotModel>();
        if (!beacon) beacon=FindAnyObjectByType<RobotBeaconController>();
    }
    private bool Ready()
    {
        if (robot && robot.Initialize()) return true;
        Debug.LogError("[RobotMotionController] UR5eRobotModel mancante o non configurato.",this); beacon?.SetError(); return false;
    }
    // DOOR HOLD: neither runId nor LastMoveSucceeded nor any coroutine is invalidated.
    public bool BeginGuardPause()
    {
        if (IsGuardPaused) return true;
        if (!Ready() || !robot.BeginGuardPoseHold()) return false;
        IsGuardPaused=true; pauseVersion++; IsMoving=false;
        return true;
    }
    public void EndGuardPause()
    {
        if (!IsGuardPaused) return;
        if (robot) robot.EndGuardPoseHold();
        IsGuardPaused=false; IsMoving=HasActiveMove && !IsEmergencyStopped;
        if (IsMoving) beacon?.SetRobotMoving();
    }
    public IEnumerator WaitForGuardRelease()
    {
        while (IsGuardPaused && !IsEmergencyStopped) yield return null;
    }
    public IEnumerator GuardDelay(float seconds)
    {
        float elapsed=0f;
        while (elapsed<Mathf.Max(0f,seconds))
        {
            yield return null;
            if (IsEmergencyStopped) yield break;
            if (!IsGuardPaused) elapsed+=Time.deltaTime;
        }
        while (IsGuardPaused && !IsEmergencyStopped) yield return null;
    }
    // MANUAL E-STOP: intentionally destructive. The independent door hold stays active.
    public void SetEmergencyStop(bool active)
    {
        if (!active && IsGuardPaused) { Debug.LogWarning("[RobotMotionController] Door hold active: release blocked.",this); return; }
        IsEmergencyStopped=active;
        if (active)
        {
            runId++; HasActiveMove=false; IsMoving=false; LastMoveSucceeded=false;
            StopAllCoroutines(); if (robot) robot.FreezeAtCurrentPose(); beacon?.SetError();
        }
    }
    public void Stop()
    {
        runId++; HasActiveMove=false; IsMoving=false; LastMoveSucceeded=false;
        if (robot) robot.FreezeAtCurrentPose(); beacon?.SetWaitingOrWarning();
    }
    private void Finish(int id,bool success)
    {
        if(id!=runId)return;
        LastMoveSucceeded=success; HasActiveMove=false; IsMoving=false;
        if(success)beacon?.SetReadyIdle();else beacon?.SetError();
    }
    public bool TrySolveIK(Vector3 worldPos, Quaternion worldRot, out float[] anglesDeg)
    {
        anglesDeg=null;if(!Ready())return false;
        IKResult r=DampedLeastSquaresIK.Solve(robot,worldPos,worldRot,robot.GetAngles(),ikSettings);anglesDeg=r.angles;return r.success;
    }
    // Original external APIs: reject a new command while the safety hold is active.
    public IEnumerator MoveJ(Vector3 worldPos,Quaternion worldRot,float speedDeg=-1f)=>MoveJImpl(worldPos,worldRot,speedDeg,false);
    public IEnumerator MoveJToAngles(float[] targetAnglesDeg,float speedDeg=-1f)=>MoveAnglesImpl(targetAnglesDeg,speedDeg,false);
    // A coroutine already accepted by RobotProgram may reach a nested yield on the same frame the door opens.
    // In that case wait, rather than mark the previous step as failed or restart it.
    public IEnumerator MoveJForProgram(Vector3 worldPos,Quaternion worldRot,float speedDeg=-1f)=>MoveJImpl(worldPos,worldRot,speedDeg,true);
    public IEnumerator MoveJToAnglesForProgram(float[] targetAnglesDeg,float speedDeg=-1f)=>MoveAnglesImpl(targetAnglesDeg,speedDeg,true);
    private IEnumerator MoveJImpl(Vector3 worldPos,Quaternion worldRot,float speedDeg,bool existingProgram)
    {
        if(!existingProgram && BlocksNewMotion){Debug.LogWarning("[RobotMotionController] New MoveJ blocked.",this);yield break;}
        if(IsEmergencyStopped){LastMoveSucceeded=false;yield break;}
        while(IsGuardPaused && !IsEmergencyStopped) yield return null;
        if(IsEmergencyStopped||!Ready()){LastMoveSucceeded=false;yield break;}
        IKResult r=DampedLeastSquaresIK.Solve(robot,worldPos,worldRot,robot.GetAngles(),ikSettings);
        if(!r.success)
        {
            Debug.LogWarning("[RobotMotionController] MoveJ annullato: target irraggiungibile. Errore residuo: "+(r.positionError*1000f).ToString("F1")+" mm, "+r.rotationErrorDeg.ToString("F1")+"°",this);
            LastMoveSucceeded=false;beacon?.SetError();yield break;
        }
        yield return MoveAnglesImpl(r.angles,speedDeg,true);
    }
    private TrapezoidalProfile MakeProfile(float[] start,float[] goal,float speedDeg)
    {
        float maxDelta=0f;for(int i=0;i<UR5eRobotModel.JointCount;i++)maxDelta=Mathf.Max(maxDelta,Mathf.Abs(goal[i]-start[i]));
        return new TrapezoidalProfile(maxDelta,Mathf.Max(.01f,speedDeg>0f?speedDeg:jointSpeedDeg),Mathf.Max(.01f,jointAccelDeg));
    }
    private IEnumerator MoveAnglesImpl(float[] targetAnglesDeg,float speedDeg,bool existingProgram)
    {
        if(!existingProgram && BlocksNewMotion){Debug.LogWarning("[RobotMotionController] New joint move blocked.",this);yield break;}
        if(IsEmergencyStopped){LastMoveSucceeded=false;yield break;}
        while(IsGuardPaused && !IsEmergencyStopped) yield return null;
        if(IsEmergencyStopped||!Ready()||targetAnglesDeg==null||targetAnglesDeg.Length<UR5eRobotModel.JointCount){LastMoveSucceeded=false;yield break;}
        int myId=++runId; HasActiveMove=true; IsMoving=true; LastMoveSucceeded=false; beacon?.SetRobotMoving();
        int n=UR5eRobotModel.JointCount;
        float[] start=robot.GetAngles(), goal=robot.ClampToLimits(targetAnglesDeg),cur=new float[n];
        TrapezoidalProfile profile=MakeProfile(start,goal,speedDeg);
        YieldInstruction wait=robot.useArticulationBodies?new WaitForFixedUpdate():null;
        int observedPause=pauseVersion;float t=0f;
        while(true)
        {
            if(myId!=runId||IsEmergencyStopped)yield break;
            if(IsGuardPaused){yield return null;continue;}
            if(observedPause!=pauseVersion)
            {
                // FreezeAtCurrentPose captured the physical angles. Reprofile ONLY the remaining
                // move to the SAME goal, keeping the program/batch/gripper phase and target intact.
                observedPause=pauseVersion;start=robot.GetAngles();profile=MakeProfile(start,goal,speedDeg);t=0f;IsMoving=true;
            }
            if(t>=profile.Duration)break;
            t=Mathf.Min(profile.Duration,t+(robot.useArticulationBodies?Time.fixedDeltaTime:Time.deltaTime));
            float s=profile.EvaluateNormalized(t);
            for(int i=0;i<n;i++)cur[i]=Mathf.LerpUnclamped(start[i],goal[i],s);
            robot.SetJointAngles(cur,false);yield return wait;
        }
        if(myId!=runId||IsEmergencyStopped)yield break;
        robot.SetJointAngles(goal,false);Finish(myId,true);
    }
}
