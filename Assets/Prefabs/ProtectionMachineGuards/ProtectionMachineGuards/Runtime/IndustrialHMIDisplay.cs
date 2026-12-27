using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace PEETA.ProtectionMachineGuards
{
    /// <summary>Read-only industrial World Space HMI. Actual process state comes from the robot/guard.</summary>
    [DisallowMultipleComponent]
    public sealed class IndustrialHMIDisplay : MonoBehaviour
    {
        public PEETACellController controller;
        [Tooltip("Assign HMI_WorldCanvas from the generated prefab; an exact-name lookup is used if empty.")]
        public Canvas worldCanvas;
        [Tooltip("Assign the static preview group HMI_Preview_DisableForLiveUI.")]
        public GameObject staticPreview;
        public TMP_FontAsset font;
        private TextMeshProUGUI statusText, robotText, doorText, emergencyText, progressText, operatorText;
        private Image stateDot;
        private GameObject panel;
        private static readonly Color32 Bg=new Color32(14,24,34,255), Panel=new Color32(24,41,54,255), Line=new Color32(55,75,91,255), Txt=new Color32(231,239,245,255), Dim=new Color32(166,187,203,255);
        private static readonly Color32 Green=new Color32(89,210,143,255), Amber=new Color32(243,192,60,255), Red=new Color32(242,86,82,255);
        private void Start()
        {
            if (!controller) controller=GetComponentInParent<PEETACellController>();
            if (!controller) { Debug.LogWarning("[PMG HMI] PEETACellController missing.",this); return; }
            if (!worldCanvas)
                foreach (Canvas c in controller.GetComponentsInChildren<Canvas>(true)) if(c.name=="HMI_WorldCanvas") {worldCanvas=c;break;}
            if (!staticPreview)
                foreach (Transform t in controller.GetComponentsInChildren<Transform>(true)) if(t.name=="HMI_Preview_DisableForLiveUI") {staticPreview=t.gameObject;break;}
            if (!worldCanvas) { Debug.LogWarning("[PMG HMI] HMI_WorldCanvas not found; assign it in the Inspector.",this); return; }
            if (!font) font=TMP_Settings.defaultFontAsset;
            if (!font) { Debug.LogWarning("[PMG HMI] Assign a TMP font asset (import TMP Essentials if required). Static preview retained.",this); return; }
            Build();
            if (staticPreview) staticPreview.SetActive(false);
            Refresh();
        }
        private void Update() { if (panel) Refresh(); }
        private void OnDestroy() { if(panel) Destroy(panel); }
        private void Build()
        {
            // Canvas is already 1024 x 565, correctly positioned on the screen. No interaction raycast needed.
            panel=new GameObject("PMG_LiveHMI",typeof(RectTransform),typeof(Image));
            panel.transform.SetParent(worldCanvas.transform,false);
            RectTransform root=panel.GetComponent<RectTransform>();root.anchorMin=Vector2.zero;root.anchorMax=Vector2.one;root.offsetMin=Vector2.zero;root.offsetMax=Vector2.zero;root.localPosition=new Vector3(root.localPosition.x,root.localPosition.y,-1f);
            Image back=panel.GetComponent<Image>();back.color=Bg;back.raycastTarget=false;
            Label(root,"Brand","P.E.E.T.A.",24,18,500,35,27,Txt,false,true);
            Label(root,"Cell","UR5e  /  ROBOT CELL",555,18,445,35,22,Dim,true,false);
            Block(root,"TopRule",24,63,976,2,Line);
            Block(root,"StatusCard",24,80,976,126,Panel);
            Label(root,"StatusCaption","SYSTEM STATUS",44,90,900,28,20,Dim,false,false);
            stateDot=Block(root,"StateIndicator",46,139,23,23,Green);
            statusText=Label(root,"Status","NOT CONNECTED",88,123,878,70,42,Txt,false,true);
            Row(root,"ROBOT STATUS",220,out robotText);
            Row(root,"SAFETY DOOR",282,out doorText);
            Row(root,"EMERGENCY STOP",344,out emergencyText);
            Row(root,"BATCH PROGRESS",406,out progressText);
            operatorText=Label(root,"OperatorMessage","",24,475,976,65,21,Amber,false,false);
        }
        private void Row(RectTransform parent,string label,float y,out TextMeshProUGUI value)
        {
            Block(parent,"RowBackground",24,y,976,54,Panel);
            Label(parent,"RowLabel",label,46,y+8,430,45,24,Dim,false,false);
            value=Label(parent,"RowValue","--",485,y+6,480,48,29,Txt,true,true);
        }
        private RectTransform Rect(RectTransform parent,string name,float x,float y,float w,float h)
        {
            var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);var r=go.GetComponent<RectTransform>();r.anchorMin=r.anchorMax=new Vector2(0,1);r.pivot=new Vector2(0,1);r.anchoredPosition=new Vector2(x,-y);r.sizeDelta=new Vector2(w,h);return r;
        }
        private Image Block(RectTransform parent,string name,float x,float y,float w,float h,Color col)
        {var r=Rect(parent,name,x,y,w,h);var im=r.gameObject.AddComponent<Image>();im.color=col;im.raycastTarget=false;return im;}
        private TextMeshProUGUI Label(RectTransform parent,string name,string value,float x,float y,float w,float h,float size,Color col,bool right,bool bold)
        {
            var r=Rect(parent,name,x,y,w,h);var t=r.gameObject.AddComponent<TextMeshProUGUI>();t.font=font;t.text=value;t.color=col;t.fontSize=size;t.enableAutoSizing=true;t.fontSizeMin=size*.62f;t.fontSizeMax=size;t.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;t.alignment=right?TextAlignmentOptions.Right:TextAlignmentOptions.Left;t.raycastTarget=false;t.overflowMode=TextOverflowModes.Ellipsis;return t;
        }
        private void Refresh()
        {
            if (!controller) return;
            statusText.text=controller.DisplayStatus;
            var b=controller.Beacon;
            Color color=controller.State==PEETACellController.CellState.Emergency||controller.State==PEETACellController.CellState.DoorOpen?Red:
                controller.State==PEETACellController.CellState.Ready||controller.State==PEETACellController.CellState.Running?Green:Amber;
            statusText.color=color;stateDot.color=color;
            robotText.text=controller.ManualEmergencyActive?"STOPPED":controller.DoorHold?"PAUSED / INTERLOCK":!b?"NO SIGNAL":
                b.currentPhase==RobotBeaconController.RobotCyclePhase.RobotMoving?"MOVING":b.currentPhase==RobotBeaconController.RobotCyclePhase.ErrorState?"ALARM":controller.Running?"PROCESS ACTIVE":"IDLE / WAITING";
            doorText.text=controller.DoorClosed?"CLOSED":"OPEN / MOVING";doorText.color=controller.DoorClosed?Green:Red;
            emergencyText.text=controller.ManualEmergencyActive?"ACTIVE":controller.DoorHold?"DOOR INTERLOCK":"INACTIVE";emergencyText.color=controller.ManualEmergencyActive||controller.DoorHold?Red:Green;
            var bridge=controller.robotBridge;
            var batch=bridge?bridge.batchPickAndPlace:null;
            var catalog=bridge?bridge.catalogUI:null;
            progressText.text=batch && batch.RequestedCount>0
                ? $"{batch.CompletedCount} / {batch.PlannedCount}  (REQ {batch.RequestedCount})"
                : catalog && catalog.GetSelectedQuantity()>0 ? "ORDER: "+catalog.GetSelectedQuantity() : "--";
            operatorText.text=!string.IsNullOrEmpty(controller.OperatorMessage)?controller.OperatorMessage:
                catalog && catalog.CurrentCapsule!=null?"CAPSULE: "+catalog.CurrentCapsule.capsuleName:
                "SELECT CAPSULE AND QUANTITY VIA P.E.E.T.A.";
        }
    }
}
