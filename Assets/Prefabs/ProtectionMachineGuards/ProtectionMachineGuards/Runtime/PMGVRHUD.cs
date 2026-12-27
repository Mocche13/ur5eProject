using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace PEETA.ProtectionMachineGuards
{
    /// <summary>
    /// Read-only, head-relative display of the existing virtual cell HMI.
    /// No robot commands, no input/colliders, no changes to the existing HMI or XR rig.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(10000)]
    public sealed class PMGVRHUD : MonoBehaviour
    {
        [Header("Scene references")]
        [Tooltip("The existing PEETACellController on ProtectionMachineGuards. Auto-resolved if empty.")]
        public PEETACellController controller;
        [Tooltip("The Main Camera INSIDE the XR Origin. Assign explicitly if the scene has several cameras.")]
        public Camera headsetCamera;
        public TMP_FontAsset font;
        [Tooltip("Assign the PEETA/VRHUD/PanelOverlay shader to keep it included in a player build.")]
        public Shader overlayPanelShader;

        [Header("Visibility")]
        [Tooltip("Enable only for desktop testing. Otherwise the HUD shows when the XR display is running.")]
        public bool showOnDesktopForTesting = false;
        public bool alwaysOnTop = true;
        [Tooltip("Leave enabled to show SYSTEM READY even when the robot is idle.")]
        public bool showWhenIdle = true;
        [Range(0,31)] public int renderLayer = 0;
        [Range(.01f,.5f)] public float refreshSeconds = .08f;

        [Header("Quality control - same HUD, read only")]
        public bool showQualityControl = true;
        [Tooltip("Leave false to expand only during order preparation, a batch or its final result.")]
        public bool showQualityWhenIdle = false;

        [Header("Comfortable head-relative placement (metres)")]
        [Min(.5f)] public float distance = 1.3f;
        public Vector2 offset = new Vector2(-.29f,.25f);
        [Range(.25f,.85f)] public float width = .58f;

        private const float DesignWidth=800f, DesignHeight=264f, ExpandedHeight=432f, BarWidth=752f;
        private float layoutHeight=DesignHeight;
        private GameObject qualityPanel;
        private TextMeshProUGUI qcState, qcChecked, qcPassed, qcFailed, qcDetail, qcMessage;
        private static readonly Color32 Green=new Color32(93,220,150,255);
        private static readonly Color32 Amber=new Color32(255,195,70,255);
        private static readonly Color32 Red=new Color32(255,110,104,255);
        private static readonly Color32 Cyan=new Color32(77,205,235,255);
        private static readonly Color32 TextColor=new Color32(235,243,250,255);
        private static readonly Color32 Muted=new Color32(170,191,205,255);
        private readonly List<XRDisplaySubsystem> displays=new List<XRDisplaySubsystem>();
        private bool xrRunning, fontWarning, shaderWarning, cameraWarning, layerWarning;
        private float nextXRCheck, nextResolve, nextRefresh;
        private Camera boundCamera;
        private GameObject hud;
        private Canvas canvas;
        private RectTransform root, fillRect;
        private Material backgroundMaterial, fontMaterial;
        private Image background, stripe, progressFill;
        private TextMeshProUGUI severityText, statusText, doorText, progressText, messageText;

        private enum Severity { Normal, Warning, Critical }
        private void OnEnable() { nextXRCheck=nextResolve=nextRefresh=0f; }

        private void LateUpdate()
        {
            float now=Time.unscaledTime;
            if(now>=nextXRCheck)
            {
                nextXRCheck=now+.25f;
                displays.Clear();
                SubsystemManager.GetSubsystems(displays);
                xrRunning=false;
                foreach(var display in displays)
                    if(display!=null && display.running) { xrRunning=true; break; }
            }
            if(!showOnDesktopForTesting && !xrRunning){ SetHUDVisible(false); return; }

            if(now>=nextResolve)
            {
                nextResolve=now+.5f;
                if(!controller) controller=GetComponentInParent<PEETACellController>();
                if(!controller) controller=PEETACellController.Active;
                if(!controller) controller=FindAnyObjectByType<PEETACellController>();
            }
            Camera view=headsetCamera?headsetCamera:Camera.main;
            if(!view || !view.isActiveAndEnabled)
            {
                SetHUDVisible(false);
                if(!cameraWarning){ cameraWarning=true; Debug.LogWarning("[PMG VR HUD] Assign the active XR Origin camera in Headset Camera.",this); }
                return;
            }
            cameraWarning=false;

            if(!hud)
            {
                // A former camera may have been destroyed along with the runtime canvas.
                ReleaseMaterials();
                if(!font && controller)
                {
                    var screen=controller.GetComponent<IndustrialHMIDisplay>();
                    if(screen && screen.font) font=screen.font;
                }
                if(!font) font=TMP_Settings.defaultFontAsset;
                if(!font)
                {
                    if(!fontWarning){ fontWarning=true; Debug.LogWarning("[PMG VR HUD] Assign a TMP Font Asset (or import TMP Essentials).",this); }
                    return;
                }
                Build(view);
            }
            if(boundCamera!=view) BindCamera(view);
            ApplyPlacement();
            if((view.cullingMask & (1<<Mathf.Clamp(renderLayer,0,31)))==0 && !layerWarning)
            {
                layerWarning=true;
                Debug.LogWarning("[PMG VR HUD] The headset camera excludes the HUD Render Layer. Choose a visible layer.",this);
            }

            // Even when configured to hide idle, never hide warnings, faults or operator messages.
            bool idle=controller && controller.isActiveAndEnabled && controller.State==PEETACellController.CellState.Ready &&
                controller.DisplayStatus=="SYSTEM READY" && string.IsNullOrEmpty(controller.OperatorMessage);
            var activeBatch=controller && controller.robotBridge?controller.robotBridge.batchPickAndPlace:null;
            if(activeBatch && (activeBatch.BatchStage=="COMPLETE" || activeBatch.BatchStage=="FAULT")) idle=false;
            SetHUDVisible(showWhenIdle || !idle);
            if(hud.activeSelf && now>=nextRefresh)
            {
                nextRefresh=now+Mathf.Max(.01f,refreshSeconds);
                Refresh();
            }
        }

        private void SetHUDVisible(bool show)
        {
            if(hud && hud.activeSelf!=show){ hud.SetActive(show); if(show) nextRefresh=0f; }
        }

        private void Build(Camera view)
        {
            hud=new GameObject("PMG_VR_HUD_Runtime",typeof(RectTransform),typeof(Canvas));
            root=hud.GetComponent<RectTransform>();
            canvas=hud.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.WorldSpace;
            canvas.overrideSorting=true;
            canvas.sortingOrder=31000;
            canvas.additionalShaderChannels|=AdditionalCanvasShaderChannels.TexCoord1|
                AdditionalCanvasShaderChannels.Normal|AdditionalCanvasShaderChannels.Tangent;
            root.sizeDelta=new Vector2(DesignWidth,DesignHeight);
            root.pivot=new Vector2(.5f,.5f);
            hud.layer=renderLayer;
            BuildMaterials();

            background=Block(root,"Background",0,0,DesignWidth,DesignHeight,new Color32(10,22,32,220));
            stripe=Block(root,"SeverityStripe",0,0,6,DesignHeight,Green);
            Label(root,"Cell","P.E.E.T.A.  /  UR5e",24,12,460,28,21,Muted,false,false);
            severityText=Label(root,"Severity","READY",530,9,246,31,24,Green,true,true);
            statusText=Label(root,"SystemStatus","NOT CONNECTED",24,47,752,62,43,TextColor,false,true);
            Block(root,"Divider",24,114,752,2,new Color32(59,88,103,210));
            doorText=Label(root,"DoorEmergency","DOOR --  |  E-STOP --",24,121,752,34,25,Muted,false,false);
            progressText=Label(root,"Batch","BATCH --",24,157,752,31,25,TextColor,false,true);
            Block(root,"ProgressTrack",24,194,BarWidth,7,new Color32(50,72,86,220));
            progressFill=Block(root,"ProgressFill",24,194,BarWidth,7,Green);
            fillRect=progressFill.rectTransform;
            messageText=Label(root,"OperatorMessage","",24,209,752,45,24,Cyan,false,false);
            BuildQualityPanel();
            SetQualityExpanded(false);
            SetProgress(0f);
            BindCamera(view);
            ApplyPlacement();
            Refresh();
        }

        private void BuildQualityPanel()
        {
            var r=Rect(root,"QualityControl",0,DesignHeight,DesignWidth,ExpandedHeight-DesignHeight);
            qualityPanel=r.gameObject;
            Block(r,"QCBackground",12,0,776,156,new Color32(15,28,38,235));
            Block(r,"QCDivider",24,2,752,2,new Color32(75,109,126,230));
            Label(r,"QCHeading","QUALITY CONTROL",24,10,360,29,25,Muted,false,true);
            qcState=Label(r,"QCState","WAITING",392,10,384,29,25,Cyan,true,true);
            Label(r,"CheckedLabel","CHECKED",24,43,235,23,20,Muted,false,false);
            Label(r,"PassedLabel","PASSED",278,43,235,23,20,Muted,false,false);
            Label(r,"FailedLabel","FAILED",532,43,244,23,20,Muted,false,false);
            qcChecked=Label(r,"Checked","0",24,65,235,36,32,TextColor,false,true);
            qcPassed=Label(r,"Passed","0",278,65,235,36,32,Green,false,true);
            qcFailed=Label(r,"Failed","0",532,65,244,36,32,Red,false,true);
            qcDetail=Label(r,"Deliveries","DELIVERED --",24,101,752,24,20,Muted,false,false);
            qcMessage=Label(r,"QCMessage","WAITING FOR INSPECTION",24,127,752,27,23,Cyan,false,true);
        }

        private void SetQualityExpanded(bool expand)
        {
            layoutHeight=expand?ExpandedHeight:DesignHeight;
            root.sizeDelta=new Vector2(DesignWidth,layoutHeight);
            background.rectTransform.sizeDelta=new Vector2(DesignWidth,layoutHeight);
            stripe.rectTransform.sizeDelta=new Vector2(6f,layoutHeight);
            if(qualityPanel.activeSelf!=expand) qualityPanel.SetActive(expand);
            if(boundCamera) ApplyPlacement();
        }

        /// <summary>Reads actual DropZoneInspector telemetry, never performs an additional camera scan.</summary>
        private void RefreshQuality(PMGRobotBridge bridge)
        {
            var batch=bridge?bridge.batchPickAndPlace:null;
            bool pending=bridge && bridge.IsPreparing;
            bool knownOrder=batch && batch.RequestedCount>0;
            bool expand=showQualityControl && (showQualityWhenIdle || pending || knownOrder);
            SetQualityExpanded(expand);
            if(!expand) return;
            var qc=batch?batch.dropZoneInspector:null;
            string state="WAITING", detail="DELIVERED --", message="WAITING FOR INSPECTION";
            int checkedCount=0, passed=0, failed=0;
            Color32 color=Cyan;
            if(!qc)
            {
                state="UNAVAILABLE"; message="INSPECTION DETECTOR NOT LINKED"; color=Amber;
            }
            else if(pending || !knownOrder || (batch && batch.BatchStage=="START WARNING"))
            {
                // A new order must not show the previous order's cached result.
                state="WAITING"; message=pending?"PREPARING NEW ORDER":"WAITING FOR FIRST INSPECTION"; color=Cyan;
            }
            else
            {
                checkedCount=qc.VerifiedAttempts;
                passed=qc.PassedAttempts;
                failed=qc.FailedAttempts;
                detail="DELIVERED "+qc.deliveredCorrectSoFar+" / "+qc.expectedTotalToDeliver+
                    "   |   WRONG "+qc.WrongCapsulesOnTable;
                if(qc.UnavailableScans>0) detail+="   |   N/A "+qc.UnavailableScans;

                // STOP/E-STOP terminates the batch; a pause holds the same inspection data.
                bool finalResult=qc.LastQualityState==DropZoneInspector.QualityState.Complete ||
                    qc.LastQualityState==DropZoneInspector.QualityState.Partial ||
                    qc.LastQualityState==DropZoneInspector.QualityState.Failed ||
                    (qc.LastQualityState==DropZoneInspector.QualityState.Unavailable && !qc.SessionActive);
                bool stopped=batch && (batch.BatchStage=="STOPPED" || batch.BatchStage=="FAULT") && !finalResult;
                if(stopped)
                {
                    state="INTERRUPTED"; message="BATCH ENDED BEFORE FINAL INSPECTION"; color=Amber;
                }
                else switch(qc.LastQualityState)
                {
                    case DropZoneInspector.QualityState.InProgress:
                        state="IN PROGRESS"; message="WAITING FOR FIRST DROP"; color=Cyan; break;
                    case DropZoneInspector.QualityState.StockShortage:
                        state="STOCK SHORTAGE"; message="AVAILABLE "+qc.expectedTotalToDeliver+" / REQUESTED "+qc.requestedByUser; color=Amber; break;
                    case DropZoneInspector.QualityState.SinglePassed:
                        state="PASS"; message="CHECK #"+qc.attemptCounter+" - TARGET CONFIRMED"; color=Green; break;
                    case DropZoneInspector.QualityState.WrongCapsule:
                        state="FAIL"; message="CHECK #"+qc.attemptCounter+" - WRONG CAPSULE: "+qc.LastWrongDetails; color=Red; break;
                    case DropZoneInspector.QualityState.MissingCapsule:
                        state="FAIL"; message="CHECK #"+qc.attemptCounter+" - NO NEW TARGET DETECTED"; color=Red; break;
                    case DropZoneInspector.QualityState.Complete:
                        state="FINAL PASS"; message="ORDER VERIFIED - "+qc.deliveredCorrectSoFar+" / "+qc.requestedByUser+" DELIVERED"; color=Green; break;
                    case DropZoneInspector.QualityState.Partial:
                        state="PARTIAL"; message="AVAILABLE STOCK DELIVERED - REQUESTED "+qc.requestedByUser; color=Amber; break;
                    case DropZoneInspector.QualityState.Failed:
                        state="FINAL FAIL"; message=qc.WrongCapsulesOnTable>0?"WRONG CAPSULES: "+qc.LastWrongDetails:"FINAL QUANTITY MISMATCH"; color=Red; break;
                    case DropZoneInspector.QualityState.Unavailable:
                        state="UNAVAILABLE"; message="INSPECTION INCONCLUSIVE - CHECK DETECTOR"; color=Red; break;
                }
                // Persist a critical QC indication if wrong capsules are still detected, even if a later
                // individual release was successful. This is informational; robot safety status is separate.
                if(!stopped && qc.SessionActive && qc.WrongCapsulesOnTable>0 && state=="PASS")
                { state="WRONG ON TABLE"; message="VERIFY WRONG CAPSULES: "+qc.LastWrongDetails; color=Red; }
                if(controller && controller.DoorHold && qc.SessionActive && state!="FAIL" &&
                    state!="UNAVAILABLE" && state!="WRONG ON TABLE")
                { state="PAUSED"; message="INSPECTION HELD WITH CURRENT BATCH"; color=Amber; }
            }
            Put(qcState,state); qcState.color=color;
            Put(qcChecked,checkedCount.ToString());
            Put(qcPassed,passed.ToString());
            Put(qcFailed,failed.ToString());
            Put(qcDetail,detail);
            Put(qcMessage,message); qcMessage.color=color;
        }

        private void BuildMaterials()
        {
            if(!alwaysOnTop) return;
            Shader panelShader=overlayPanelShader?overlayPanelShader:Shader.Find("PEETA/VRHUD/PanelOverlay");
            if(panelShader)
            {
                backgroundMaterial=new Material(panelShader){name="PMG HUD panel (runtime)",renderQueue=4000};
            }
            else if(!shaderWarning)
            {
                shaderWarning=true;
                Debug.LogWarning("[PMG VR HUD] Custom panel overlay shader missing. Panel will use normal world-space depth testing. Import and assign the supplied shader.",this);
            }
            // Clone only the font's material: do not modify the existing physical HMI or other TMP labels.
            if(font.material)
            {
                fontMaterial=new Material(font.material){name="PMG HUD text (runtime)"};
                // TMP Overlay shader is part of TMP resources on standard installations.
                Shader overlay=Shader.Find("TextMeshPro/Distance Field Overlay");
                if(overlay) fontMaterial.shader=overlay;
                fontMaterial.renderQueue=4001;
            }
        }

        private void BindCamera(Camera view)
        {
            boundCamera=view;
            root.SetParent(view.transform,false);
            canvas.worldCamera=view;
            canvas.sortingOrder=31000;
        }

        private void ApplyPlacement()
        {
            // Keep the upper edge and original rows of the existing HUD at their original position.
            float scale=Mathf.Max(.1f,width)/DesignWidth;
            float y=offset.y-(layoutHeight-DesignHeight)*scale*.5f;
            root.localPosition=new Vector3(offset.x,y,Mathf.Max(.5f,distance));
            root.localRotation=Quaternion.identity;
            root.localScale=Vector3.one*scale;
        }

        private RectTransform Rect(RectTransform parent,string name,float x,float y,float w,float h)
        {
            var obj=new GameObject(name,typeof(RectTransform));
            obj.layer=renderLayer;
            var t=obj.GetComponent<RectTransform>();
            t.SetParent(parent,false);
            t.anchorMin=t.anchorMax=new Vector2(0,1);
            t.pivot=new Vector2(0,1);
            t.anchoredPosition=new Vector2(x,-y);
            t.sizeDelta=new Vector2(w,h);
            return t;
        }

        private Image Block(RectTransform parent,string name,float x,float y,float w,float h,Color color)
        {
            var im=Rect(parent,name,x,y,w,h).gameObject.AddComponent<Image>();
            im.color=color;
            im.raycastTarget=false;
            if(backgroundMaterial) im.material=backgroundMaterial;
            return im;
        }

        private TextMeshProUGUI Label(RectTransform parent,string name,string text,float x,float y,float w,float h,
            float fontSize,Color color,bool right,bool bold)
        {
            var t=Rect(parent,name,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            t.font=font;
            if(fontMaterial) t.fontSharedMaterial=fontMaterial;
            t.isOverlay=alwaysOnTop;
            t.text=text;
            t.color=color;
            t.fontSize=fontSize;
            t.enableAutoSizing=true;
            t.fontSizeMin=fontSize*.65f;
            t.fontSizeMax=fontSize;
            t.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;
            t.alignment=right?TextAlignmentOptions.MidlineRight:TextAlignmentOptions.MidlineLeft;
            t.raycastTarget=false;
            t.richText=false;
            t.overflowMode=TextOverflowModes.Ellipsis;
            return t;
        }

        private static void Put(TextMeshProUGUI label,string text)
        {
            if(label && label.text!=text) label.text=text;
        }
        private void SetProgress(float f)
        {
            if(fillRect) fillRect.sizeDelta=new Vector2(BarWidth*Mathf.Clamp01(f),7f);
        }
        private void SetSeverity(Severity severity, string badge)
        {
            Color32 color=severity==Severity.Critical?Red:severity==Severity.Warning?Amber:Green;
            stripe.color=color;
            statusText.color=color;
            severityText.color=color;
            progressFill.color=color;
            messageText.color=severity==Severity.Normal?Cyan:color;
            background.color=severity==Severity.Critical?new Color32(36,16,24,240):
                severity==Severity.Warning?new Color32(33,28,18,232):new Color32(10,22,32,220);
            Put(severityText,badge);
        }

        private void Refresh()
        {
            if(!controller || !controller.isActiveAndEnabled)
            {
                SetSeverity(Severity.Critical,"NO SIGNAL");
                Put(statusText,"ROBOT NOT CONNECTED");
                Put(doorText,"DOOR --  |  E-STOP --");
                Put(progressText,"BATCH --");
                Put(messageText,"CHECK CELL CONTROLLER");
                SetProgress(0f);
                RefreshQuality(null);
                return;
            }

            var bridge=controller.robotBridge;
            var batch=bridge?bridge.batchPickAndPlace:null;
            var catalog=bridge?bridge.catalogUI:null;
            var state=controller.State;
            string status=controller.DisplayStatus;
            string message=controller.OperatorMessage;
            bool incompleteBatch=batch && batch.BatchStage=="COMPLETE" && batch.RequestedCount>batch.CompletedCount;
            bool complete=batch && batch.BatchStage=="COMPLETE" && batch.LastBatchSucceeded;
            bool batchFault=batch && batch.BatchStage=="FAULT";
            bool connected=bridge && bridge.IsConfigured;
            var beacon=controller.Beacon;
            bool beaconWaiting=beacon && beacon.EffectivePhase==RobotBeaconController.RobotCyclePhase.WaitingOrWarning;
            bool beaconFault=beacon && beacon.EffectivePhase==RobotBeaconController.RobotCyclePhase.ErrorState;
            bool manual=controller.ManualEmergencyActive;
            bool stoppedByMotion=bridge && bridge.robotMotion && bridge.robotMotion.IsEmergencyStopped;
            bool blocked=!controller.DoorClosed || controller.DoorHold || manual || stoppedByMotion;
            Severity severity=Severity.Normal;
            string badge="READY";
            if(!connected || state==PEETACellController.CellState.NotConnected)
            {
                severity=Severity.Critical; badge="NO SIGNAL";
            }
            else if(!controller.DoorClosed)
            {
                severity=Severity.Critical; badge="DOOR OPEN";
            }
            else if(manual || stoppedByMotion || state==PEETACellController.CellState.Emergency ||
                state==PEETACellController.CellState.ResetRequired || batchFault || (beaconFault && !controller.DoorHold))
            {
                severity=Severity.Critical; badge=state==PEETACellController.CellState.ResetRequired?"RESET":"ALARM";
            }
            else if(controller.DoorHold || state==PEETACellController.CellState.Stopped ||
                state==PEETACellController.CellState.Starting || incompleteBatch ||
                !string.IsNullOrEmpty(message) || status=="WAITING" || beaconWaiting)
            {
                severity=Severity.Warning;
                badge=state==PEETACellController.CellState.Starting?"WARNING":
                    controller.DoorHold || state==PEETACellController.CellState.Stopped?"HOLD":
                    incompleteBatch?"INCOMPLETE":!string.IsNullOrEmpty(message)?"NOTICE":"WAITING";
            }
            else if(state==PEETACellController.CellState.Running) badge="RUNNING";
            else if(complete && !blocked) badge="COMPLETE";
            SetSeverity(severity,badge);
            Put(statusText,string.IsNullOrEmpty(status)?"STATUS UNKNOWN":status);
            string door=controller.DoorClosed?"CLOSED":"OPEN / MOVING";
            string eStop=manual || stoppedByMotion?"ACTIVE":controller.DoorHold?"INTERLOCK":"INACTIVE";
            Put(doorText,"DOOR "+door+"  |  E-STOP "+eStop);

            if(batch && batch.RequestedCount>0)
            {
                Put(progressText,"BATCH "+batch.CompletedCount+" / "+batch.PlannedCount+"   (REQ "+batch.RequestedCount+")");
                SetProgress(batch.PlannedCount>0?(float)batch.CompletedCount/batch.PlannedCount:0f);
            }
            else if(catalog && catalog.GetSelectedQuantity()>0)
            {
                Put(progressText,"ORDER: "+catalog.GetSelectedQuantity());
                SetProgress(0f);
            }
            else
            {
                Put(progressText,"NO ORDER SELECTED");
                SetProgress(0f);
            }

            // The operator message has priority. Otherwise offer the appropriate existing procedure,
            // not a new command. Quality approval is intentionally not inferred from cycle counters.
            if(string.IsNullOrEmpty(message))
            {
                if(!connected) message="CHECK ROBOT CONNECTION";
                else if(!controller.DoorClosed) message="SAFETY HOLD - CLOSE DOOR";
                else if(controller.EmergencyLatched) message="RELEASE E-STOP, THEN RESET";
                else if(manual || stoppedByMotion) message="RESET REQUIRED";
                else if(controller.DoorHold && state==PEETACellController.CellState.Starting) message="RESUMING AFTER WARNING";
                else if(controller.DoorHold) message="PRESS START TO RELEASE HOLD";
                else if(batchFault || beaconFault || state==PEETACellController.CellState.Emergency) message="CHECK ROBOT ALARM / PROCESS";
                else if(state==PEETACellController.CellState.Starting) message="PREPARING / START WARNING";
                else if(state==PEETACellController.CellState.Stopped) message="PROCESS STOPPED";
                else if(incompleteBatch) message="BATCH ENDED: FEWER TARGETS THAN REQUESTED";
                else if(complete) message="BATCH COMPLETE - CHECK QUALITY RESULT";
                else if(catalog && catalog.CurrentCapsule!=null) message="CAPSULE: "+catalog.CurrentCapsule.capsuleName;
                else message="SELECT CAPSULE AND QUANTITY";
            }
            Put(messageText,message);
            RefreshQuality(bridge);
        }

        private void OnDisable(){ SetHUDVisible(false); }
        private void OnDestroy()
        {
            if(hud) Destroy(hud);
            ReleaseMaterials();
        }
        private void ReleaseMaterials()
        {
            if(backgroundMaterial) Destroy(backgroundMaterial);
            if(fontMaterial) Destroy(fontMaterial);
            backgroundMaterial=null;
            fontMaterial=null;
        }
    }
}
