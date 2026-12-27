using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using PEETA.ProtectionMachineGuards;

public class BatchPickAndPlace : MonoBehaviour
{
    [Header("Riferimenti")]
    public RobotProgram robotProgram;
    public TMP_Text quantityText;
    public DropZoneInspector dropZoneInspector;
    [Header("Impostazioni Sequenza")]
    public float delayBetweenItems=.5f;
    public float inspectionDelay=1.5f;
    private bool isBatchRunning;
    public bool IsBatchRunning=>isBatchRunning;
    public int RequestedCount{get;private set;}
    public int PlannedCount{get;private set;}
    public int CompletedCount{get;private set;}
    public int CurrentItemNumber{get;private set;}
    public bool LastBatchSucceeded{get;private set;}
    public string BatchStage{get;private set;}="IDLE";
    private RobotMotionController Motion=>robotProgram?robotProgram.motion:null;
    public void ForceStopBatch()
    {
        StopAllCoroutines();isBatchRunning=false;LastBatchSucceeded=false;BatchStage="STOPPED";
    }
    public void ResetBatchProgress()
    {
        if(isBatchRunning)return; RequestedCount=PlannedCount=CompletedCount=CurrentItemNumber=0;
        BatchStage="IDLE";LastBatchSucceeded=false;
    }
    public void StartBatchPickAndPlace(){TryStartBatchPickAndPlace();}
    public bool TryStartBatchPickAndPlace()
    {
        if(!robotProgram||!Motion){Debug.LogError("[BatchPickAndPlace] RobotProgram/Motion missing.",this);return false;}
        if(Motion.BlocksNewMotion||!PEETACellController.ExternalStartPermitted){Debug.LogWarning("[BatchPickAndPlace] Start blocked by guard/emergency.",this);return false;}
        if(isBatchRunning||robotProgram.IsRunning||Motion.HasActiveMove){Debug.LogWarning("[BatchPickAndPlace] Cycle already active.",this);return false;}
        int requested=0;if(quantityText)int.TryParse(quantityText.text.Trim(),out requested);
        if(requested<=0||transform.childCount==0){Debug.LogWarning("[BatchPickAndPlace] No quantity/targets.",this);return false;}
        var items=new List<Transform>();
        for(int i=0;i<transform.childCount&&items.Count<requested;i++)
        {Transform c=transform.GetChild(i);if(c.gameObject.activeInHierarchy)items.Add(c);}
        if(items.Count==0)return false;
        RequestedCount=requested;PlannedCount=items.Count;CompletedCount=CurrentItemNumber=0;
        LastBatchSucceeded=false;isBatchRunning=true;BatchStage="START WARNING";
        // The list and the loop index remain in this coroutine across door holds.
        StartCoroutine(BatchRoutine(items,requested));return true;
    }
    private IEnumerator BatchRoutine(List<Transform> items,int requested)
    {
        try
        {
            if(PEETACellController.Active)
            {
                float warning=PEETACellController.Active.PlayNewCycleWarning();
                yield return Motion.GuardDelay(warning);
            }
            while(Motion.IsGuardPaused&&!Motion.IsEmergencyStopped)yield return null;
            if(Motion.IsEmergencyStopped)yield break;
            if(dropZoneInspector)dropZoneInspector.StartInspectionSession(items.Count,requested);
            for(int i=0;i<items.Count;i++)
            {
                while(Motion.IsGuardPaused&&!Motion.IsEmergencyStopped)yield return null;
                if(Motion.IsEmergencyStopped)yield break;
                Transform item=items[i];if(!item){Debug.LogWarning("[BatchPickAndPlace] Saved target no longer exists.",this);continue;}
                CurrentItemNumber=i+1;BatchStage="PICK & PLACE";
                robotProgram.liveTarget=item;
                if(!robotProgram.TryRunPickAndPlaceFromBatch()){BatchStage="FAULT";robotProgram.beacon?.SetError();yield break;}
                while((robotProgram.IsRunning||Motion.IsGuardPaused)&&!Motion.IsEmergencyStopped)yield return null;
                if(Motion.IsEmergencyStopped||!robotProgram.LastCycleSucceeded){BatchStage="FAULT";yield break;}
                // Quality check and completed counter must never advance while held.
                if(dropZoneInspector)
                {
                    BatchStage="QUALITY CHECK";
                    if(inspectionDelay>0f)yield return Motion.GuardDelay(inspectionDelay);
                    while(Motion.IsGuardPaused&&!Motion.IsEmergencyStopped)yield return null;
                    if(Motion.IsEmergencyStopped)yield break;
                    dropZoneInspector.VerifySingleDrop();
                }
                CompletedCount++;
                if(delayBetweenItems>0f&&i<items.Count-1){BatchStage="INTER-ITEM WAIT";yield return Motion.GuardDelay(delayBetweenItems);}
            }
            while(Motion.IsGuardPaused&&!Motion.IsEmergencyStopped)yield return null;
            if(Motion.IsEmergencyStopped)yield break;
            if(dropZoneInspector)dropZoneInspector.VerifyFinalResult();
            LastBatchSucceeded=CompletedCount==PlannedCount;BatchStage=LastBatchSucceeded?"COMPLETE":"FAULT";
            if(!LastBatchSucceeded) robotProgram.beacon?.SetError();
        }
        finally {isBatchRunning=false;}
    }
}
