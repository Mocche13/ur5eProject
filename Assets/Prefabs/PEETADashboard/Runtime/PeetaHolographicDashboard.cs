using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PEETA.Analytics
{
    [DisallowMultipleComponent] public sealed class PeetaHolographicDashboard:MonoBehaviour
    {
        public PeetaProductionData data;
        public Camera headsetCamera;
        public TMP_FontAsset font;
        [Header("Opening (configure a dedicated, unused binding)")]
        public bool desktopF8=true;
        [Tooltip("F8 uses a screen-space PC panel with direct mouse navigation. Disable to open the original XR world-space panel from F8.")]
        public bool desktopOverlay=true;
        public bool useLeftSecondaryButton=false;
#if ENABLE_INPUT_SYSTEM
        public InputActionReference toggleAction;
        private bool actionEnabledByUs;
#endif
        [Header("Desktop size")]
        [Range(.35f,.85f)]public float desktopSize=.55f;
        [Header("VR size and position")]
        [Range(.65f,1.8f)]public float widthMetres=1.28f;
        [Range(1f,2.5f)]public float distance=1.7f;
        public Vector2 offset=new Vector2(0,-.04f);
        public bool hapticFeedback=true;
        public bool clickSound=true;
        [Range(0,31)]public int renderLayer=0;
        private const float W=1200,H=710;
        private static readonly Color Bg=new Color32(7,22,32,242),Tile=new Color32(15,39,51,238),Cyan=new Color32(100,228,240,255),Muted=new Color32(133,181,194,255),White=new Color32(228,245,249,255),Green=new Color32(87,224,153,255),Amber=new Color32(248,191,100,255),Red=new Color32(245,123,115,255),Line=new Color32(39,94,110,220);
        private readonly string[] names={"OVERVIEW","PRODUCTION","QUALITY","PERFORMANCE","EVENT LOG"};
        private RectTransform panel,pageBody,canvasRect;private Canvas canvas;private CanvasGroup cg;
        private Image background;
        private Behaviour trackedRaycaster;
        private bool desktopMode,cursorOwned;
        private CursorLockMode savedCursorLock;
        private bool savedCursorVisible;
        private Button mouseDownButton,hoveredButton;
        private TextMeshProUGUI title,system,footer,sizeLabel;private Graphic[] tabs=new Graphic[5];
        private readonly Dictionary<string,TextMeshProUGUI> fields=new Dictionary<string,TextMeshProUGUI>();
        private readonly List<TextMeshProUGUI> eventRows=new List<TextMeshProUGUI>();
        private PeetaTelemetryGraphic chart;private PeetaRingGraphic ring;private AudioSource sound;private AudioClip tick;
        private int page,logOffset;private float exportNoticeUntil;
        private bool open,leftPrev;private float anim,refresh;
        public bool IsOpen=>open;
        void OnEnable()
        {
#if ENABLE_INPUT_SYSTEM
            if(toggleAction&&toggleAction.action!=null&&!toggleAction.action.enabled){toggleAction.action.Enable();actionEnabledByUs=true;}
#endif
        }
        void OnDisable()
        {
#if ENABLE_INPUT_SYSTEM
            if(actionEnabledByUs&&toggleAction&&toggleAction.action!=null){toggleAction.action.Disable();actionEnabledByUs=false;}
#endif
            Close();leftPrev=false;
        }
        void OnDestroy(){ReleaseDesktopCursor();if(canvasRect)Destroy(canvasRect.gameObject);if(tick)Destroy(tick);}
        void Update()
        {
            bool pressed=false,desktopPressed=false;
#if ENABLE_INPUT_SYSTEM
            desktopPressed=desktopF8&&Keyboard.current!=null&&Keyboard.current.f8Key.wasPressedThisFrame;
            pressed=toggleAction&&toggleAction.action!=null&&toggleAction.action.WasPressedThisFrame();
#elif ENABLE_LEGACY_INPUT_MANAGER
            desktopPressed=desktopF8&&Input.GetKeyDown(KeyCode.F8);
#endif
            if(useLeftSecondaryButton&&!HasAction())
            {
                bool down=InputDevices.GetDeviceAtXRNode(XRNode.LeftHand).TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton,out bool val)&&val;
                pressed|=down&&!leftPrev;leftPrev=down;
            }
            if(desktopPressed){if(open)Close();else OpenInternal(desktopOverlay);}
            else if(pressed)Toggle();
            if(!open||!panel)return;
            anim=Mathf.MoveTowards(anim,1f,Time.unscaledDeltaTime*4.5f);
            cg.alpha=anim;
            if(desktopMode)LayoutDesktop();
            else
            {
                canvasRect.localScale=Vector3.one*(Mathf.Clamp(widthMetres,.65f,1.8f)/W);
                panel.localScale=Vector3.one*Mathf.Lerp(.96f,1f,anim);
            }
            RefreshSizeLabel();
            if(Time.unscaledTime>=refresh){refresh=Time.unscaledTime+.15f;Refresh();}
        }

        // Only the PC panel uses this direct pointer path; XR keeps its original UGUI input.
        void LateUpdate()
        {
            if(!open||!desktopMode||!panel||!Application.isFocused)return;
            if(Cursor.lockState!=CursorLockMode.None)Cursor.lockState=CursorLockMode.None;
            if(!Cursor.visible)Cursor.visible=true;
            Vector2 point=Vector2.zero;
            bool down=false,up=false,hasMouse=false,prev=false,next=false;
#if ENABLE_INPUT_SYSTEM
            if(Mouse.current!=null)
            {
                hasMouse=true;point=Mouse.current.position.ReadValue();
                down=Mouse.current.leftButton.wasPressedThisFrame;up=Mouse.current.leftButton.wasReleasedThisFrame;
            }
            if(Keyboard.current!=null)
            {
                prev=Keyboard.current.leftArrowKey.wasPressedThisFrame;
                next=Keyboard.current.rightArrowKey.wasPressedThisFrame;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            hasMouse=Input.mousePresent;point=Input.mousePosition;
            down=Input.GetMouseButtonDown(0);up=Input.GetMouseButtonUp(0);
            prev=Input.GetKeyDown(KeyCode.LeftArrow);next=Input.GetKeyDown(KeyCode.RightArrow);
#endif
            if(prev||next){mouseDownButton=null;if(prev)PreviousPage();else NextPage();}
            Button hit=hasMouse?DesktopButtonAt(point):null;
            if(hit!=hoveredButton)
            {
                ClearMouseHover();hoveredButton=hit;
                if(hit&&hit.targetGraphic)hit.targetGraphic.canvasRenderer.SetColor(hit.colors.highlightedColor);
            }
            if(down)mouseDownButton=hit;
            if(up)
            {
                Button chosen=mouseDownButton;
                mouseDownButton=null;
                if(chosen&&chosen==hit&&chosen.isActiveAndEnabled&&chosen.IsInteractable())
                    chosen.onClick.Invoke();
            }
        }
        Button DesktopButtonAt(Vector2 point)
        {
            // In Screen Space Overlay the correct event camera is null.
            // These buttons don't overlap. Hit-test only this dashboard, not the robot/HMI.
            if(!panel||!RectTransformUtility.RectangleContainsScreenPoint(panel,point,null))return null;
            foreach(var button in panel.GetComponentsInChildren<Button>(false))
            {
                if(button.isActiveAndEnabled&&button.IsInteractable()&&
                    button.transform is RectTransform rect&&RectTransformUtility.RectangleContainsScreenPoint(rect,point,null))
                    return button;
            }
            return null;
        }
        void ClearMouseHover()
        {
            if(hoveredButton&&hoveredButton.targetGraphic)hoveredButton.targetGraphic.canvasRenderer.SetColor(Color.white);
            hoveredButton=null;
        }
        void OwnDesktopCursor()
        {
            if(!cursorOwned){savedCursorLock=Cursor.lockState;savedCursorVisible=Cursor.visible;cursorOwned=true;}
            Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
        }
        void ReleaseDesktopCursor()
        {
            if(!cursorOwned)return;
            cursorOwned=false;Cursor.lockState=savedCursorLock;Cursor.visible=savedCursorVisible;
        }
        void OnApplicationFocus(bool focused)
        {
            if(!focused){mouseDownButton=null;ClearMouseHover();}
        }
        void LayoutDesktop()
        {
            if(!canvasRect||!panel)return;
            float w=canvasRect.rect.width,h=canvasRect.rect.height;
            if(w<=0||h<=0){w=Screen.width;h=Screen.height;}
            float scale=Mathf.Max(.001f,Mathf.Min(Mathf.Clamp(desktopSize,.35f,.85f)*w/W,.80f*h/H));
            panel.anchoredPosition=Vector2.zero;
            panel.localScale=Vector3.one*scale*Mathf.Lerp(.96f,1f,anim);
        }
        bool HasAction()
        {
#if ENABLE_INPUT_SYSTEM
            return toggleAction&&toggleAction.action!=null;
#else
            return false;
#endif
        }
        public void Toggle(){if(open)Close();else Open();}
        public void Open(){OpenInternal(false);}
        public void OpenDesktop(){OpenInternal(true);}
        void OpenInternal(bool desktop)
        {
            if(!isActiveAndEnabled)return;
            if(!headsetCamera)headsetCamera=Camera.main;
            if(!desktop&&!headsetCamera){Debug.LogWarning("[PEETA Dashboard] Assign the XR Origin Main Camera.",this);return;}
            if(!data)data=GetComponent<PeetaProductionData>();
            if(!font)font=TMP_Settings.defaultFontAsset;
            if(!font){Debug.LogWarning("[PEETA Dashboard] Import TMP Essentials or assign a font.",this);return;}
            if(open)Close();
            desktopMode=desktop;
            if(!panel)Build();
            canvasRect.gameObject.SetActive(true);panel.gameObject.SetActive(true);
            open=true;anim=0;cg.alpha=0;mouseDownButton=null;ClearMouseHover();
            // The desktop input path and XR ray path are mutually exclusive.
            // Keep the normal GraphicRaycaster, with the PC background as a UI
            // blocker. Button raycasts are disabled only in desktop mode, so
            // a click cannot also trigger the normal Unity Button.onClick.
            if(trackedRaycaster)trackedRaycaster.enabled=!desktopMode;
            background.raycastTarget=desktopMode;
            foreach(var b in panel.GetComponentsInChildren<Button>(true))
                if(b.targetGraphic)b.targetGraphic.raycastTarget=!desktopMode;
            if(desktopMode)
            {
                canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.worldCamera=null;canvas.sortingOrder=1000;
                canvasRect.localScale=Vector3.one;
                Canvas.ForceUpdateCanvases();LayoutDesktop();OwnDesktopCursor();
            }
            else
            {
                canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=headsetCamera;canvas.sortingOrder=100;
                canvasRect.sizeDelta=new Vector2(W,H);canvasRect.pivot=new Vector2(.5f,.5f);
                Recenter();
            }
            RefreshSizeLabel();Refresh();Feedback();
        }
        public void Close()
        {
            open=false;mouseDownButton=null;ClearMouseHover();ReleaseDesktopCursor();
            if(canvasRect)canvasRect.gameObject.SetActive(false);
            desktopMode=false;
        }
        public void Recenter()
        {
            if(!panel||!canvasRect)return;
            if(desktopMode){LayoutDesktop();return;}
            if(!headsetCamera)return;
            var t=headsetCamera.transform;
            // Keep the original world-space position and dimensions in VR.
            Vector3 f=Vector3.ProjectOnPlane(t.forward,Vector3.up).normalized;if(f.sqrMagnitude<.1f)f=Vector3.forward;
            var right=Vector3.Cross(Vector3.up,f).normalized;
            canvasRect.SetPositionAndRotation(t.position+f*distance+right*offset.x+Vector3.up*offset.y,Quaternion.LookRotation(f,Vector3.up));
            canvas.worldCamera=headsetCamera;
            canvasRect.localScale=Vector3.one*(Mathf.Clamp(widthMetres,.65f,1.8f)/W);
            panel.anchoredPosition=Vector2.zero;
            panel.localScale=Vector3.one*Mathf.Lerp(.96f,1f,anim);
        }
        // Both resize controls are available on the dashboard itself.
        // Changes are session-local; Inspector values are the initial defaults.
        public void IncreaseSize(){ResizeBy(1);}
        public void DecreaseSize(){ResizeBy(-1);}
        private void ResizeBy(int direction)
        {
            if(!open||!panel)return;
            if(desktopMode)
            {
                desktopSize=Mathf.Clamp(desktopSize+direction*.05f,.35f,.85f);
                LayoutDesktop();
            }
            else
            {
                widthMetres=Mathf.Clamp(widthMetres+direction*.10f,.65f,1.8f);
                canvasRect.localScale=Vector3.one*(widthMetres/W);
            }
            RefreshSizeLabel();
        }
        private void RefreshSizeLabel()
        {
            if(!sizeLabel)return;
            string label=desktopMode
                ?"SIZE "+Mathf.RoundToInt(Mathf.Clamp(desktopSize,.35f,.85f)*100f)+"%"
                :"SIZE "+Mathf.Clamp(widthMetres,.65f,1.8f).ToString("F2")+" m";
            if(sizeLabel.text!=label)sizeLabel.text=label;
        }
        public void NextPage(){SelectPage((page+1)%names.Length);}
        public void PreviousPage(){SelectPage((page+names.Length-1)%names.Length);}
        public void SelectPage(int n)
        {page=Mathf.Clamp(n,0,names.Length-1);logOffset=0;if(panel){BuildPage();Refresh();Feedback();}}
        RectTransform Rect(RectTransform p,string name,float x,float y,float w,float h)
        {
            var g=new GameObject(name,typeof(RectTransform));g.layer=renderLayer;var r=g.GetComponent<RectTransform>();
            r.SetParent(p,false);r.anchorMin=r.anchorMax=new Vector2(0,1);r.pivot=new Vector2(0,1);r.anchoredPosition=new Vector2(x,-y);r.sizeDelta=new Vector2(w,h);return r;
        }
        Image Box(RectTransform p,string name,float x,float y,float w,float h,Color c)
        {var v=Rect(p,name,x,y,w,h).gameObject.AddComponent<Image>();v.color=c;v.raycastTarget=false;return v;}
        TextMeshProUGUI Text(RectTransform p,string name,string text,float x,float y,float w,float h,float size,Color col,bool bold=false,TextAlignmentOptions alignment=TextAlignmentOptions.MidlineLeft)
        {
            var v=Rect(p,name,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();v.font=font;v.text=text;v.richText=false;
            v.fontSize=size;v.enableAutoSizing=true;v.fontSizeMin=size*.68f;v.fontSizeMax=size;v.color=col;
            v.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;v.alignment=alignment;v.raycastTarget=false;
            v.enableWordWrapping=false;v.overflowMode=TextOverflowModes.Ellipsis;return v;
        }
        Graphic Button(RectTransform p,string name,string label,float x,float y,float w,float h,Action action)
        {
            Image bg=Box(p,name,x,y,w,h,Tile);bg.raycastTarget=!desktopMode;var b=bg.gameObject.AddComponent<Button>();b.targetGraphic=bg;
            var colors=b.colors;colors.normalColor=Color.white;colors.highlightedColor=new Color(.65f,.92f,1f,1);colors.pressedColor=new Color(.35f,.83f,.93f,1);colors.selectedColor=Color.white;b.colors=colors;
            Text(bg.rectTransform,"Label",label,4,0,w-8,h,19,White,true,TextAlignmentOptions.Center);
            b.onClick.AddListener(()=>{action();Feedback();});return bg;
        }
        void Frame(RectTransform p,float w,float h)
        {
            Box(p,"FrameTop",0,0,w,2,Line);Box(p,"FrameBottom",0,h-2,w,2,Line);
            Box(p,"FrameLeft",0,0,2,h,Line);Box(p,"FrameRight",w-2,0,2,h,Line);
            foreach(float x in new[]{0f,w-32}){Box(p,"Corner",x,0,32,4,Cyan);Box(p,"Corner",x,h-4,32,4,Cyan);}
        }
        void Build()
        {
            var obj=new GameObject("PEETA_HolographicDashboard_Runtime",typeof(RectTransform),typeof(Canvas),typeof(CanvasGroup),typeof(GraphicRaycaster));
            obj.layer=renderLayer;canvasRect=obj.GetComponent<RectTransform>();canvasRect.sizeDelta=new Vector2(W,H);canvasRect.pivot=new Vector2(.5f,.5f);
            var contents=new GameObject("Panel",typeof(RectTransform));contents.layer=renderLayer;
            panel=contents.GetComponent<RectTransform>();panel.SetParent(canvasRect,false);
            panel.anchorMin=panel.anchorMax=panel.pivot=new Vector2(.5f,.5f);
            panel.anchoredPosition=Vector2.zero;panel.sizeDelta=new Vector2(W,H);
            canvas=obj.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=headsetCamera;canvas.sortingOrder=100;
            cg=obj.GetComponent<CanvasGroup>();cg.alpha=0;cg.interactable=true;cg.blocksRaycasts=true;
            // XRI 2/3 UI raycaster: resolved by exact simple type name without adding a package dependency.
            var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster")).FirstOrDefault(t=>t!=null);
            if(type!=null&&typeof(Behaviour).IsAssignableFrom(type))trackedRaycaster=(Behaviour)obj.AddComponent(type);
            else Debug.LogWarning("[PEETA Dashboard] TrackedDeviceGraphicRaycaster unavailable. Desktop UI works; install/configure XR Interaction Toolkit UI.",this);
            background=Box(panel,"Background",0,0,W,H,Bg);background.raycastTarget=desktopMode;Frame(panel,W,H);
            Text(panel,"Brand","P.E.E.T.A.  /  ANALYTICS",24,18,700,44,33,Cyan,true);
            Text(panel,"Sub","UR5e  /  CELL 01  /  HOLOGRAPHIC SUPERVISION",26,61,810,27,17,Muted);
            system=Text(panel,"System","CONNECTING",880,22,230,38,19,Green,true,TextAlignmentOptions.MidlineRight);
            Button(panel,"Close","X",1130,16,50,48,Close);
            Box(panel,"Divider",24,96,1152,2,Line);
            for(int i=0;i<names.Length;i++){int j=i;tabs[i]=Button(panel,"Tab"+i,names[i],24+i*231,109,222,48,()=>SelectPage(j));}
            pageBody=Rect(panel,"Page",24,173,1152,452);
            Button(panel,"Prev","<",24,640,58,47,PreviousPage);
            Button(panel,"Next",">",90,640,58,47,NextPage);
            Button(panel,"Recenter","RECENTER",165,640,146,47,Recenter);
            Button(panel,"Export","EXPORT CSV",1010,640,166,47,Export);
            Button(panel,"SizeDown","-",330,640,52,47,DecreaseSize);
            sizeLabel=Text(panel,"SizeLabel","SIZE",387,641,113,47,17,Muted,true,TextAlignmentOptions.Center);
            Button(panel,"SizeUp","+",505,640,52,47,IncreaseSize);
            footer=Text(panel,"Footer","SESSION DATA  /  READ ONLY",574,641,420,47,17,Muted,false,TextAlignmentOptions.Center);
            BuildPage();
        }
        void Card(float x,float y,float w,float h,string label,string key,float size=32)
        {
            var c=Box(pageBody,key,x,y,w,h,Tile);Box(c.rectTransform,"Accent",0,0,3,h,Cyan);
            Text(c.rectTransform,"Caption",label,16,9,w-32,29,17,Muted,true);
            fields[key]=Text(c.rectTransform,"Value","--",16,42,w-32,h-50,size,White,true);
        }
        void BuildPage()
        {
            ClearMouseHover();mouseDownButton=null;
            foreach(Transform child in pageBody){child.gameObject.SetActive(false);Destroy(child.gameObject);}
            fields.Clear();eventRows.Clear();chart=null;ring=null;
            for(int i=0;i<tabs.Length;i++)tabs[i].color=i==page?new Color32(21,100,121,255):Tile;
            switch(page)
            {
                case 0:
                    Card(0,0,734,103,"SYSTEM STATUS","status",32);
                    Card(0,114,734,103,"ROBOT STEP","step",29);
                    Card(0,228,360,103,"SAFETY DOOR","door");Card(374,228,360,103,"EMERGENCY / RESET","emergency",25);
                    var rb=Box(pageBody,"Progress",748,0,404,331,Tile);
                    Text(rb.rectTransform,"ProgressLabel","BATCH / MECHANICAL · REQUESTED",18,12,368,34,17,Muted,true,TextAlignmentOptions.Center);
                    ring=Rect(rb.rectTransform,"Ring",80,54,244,244).gameObject.AddComponent<PeetaRingGraphic>();ring.color=Cyan;ring.raycastTarget=false;
                    fields["batch"]=Text(rb.rectTransform,"RingValue","--",80,135,244,68,31,White,true,TextAlignmentOptions.Center);
                    fields["capsule"]=Text(rb.rectTransform,"Selected","--",24,293,356,32,20,Muted,false,TextAlignmentOptions.Center);
                    Card(0,342,1152,110,"OPERATOR MESSAGE","message",25);break;
                case 1:
                    Card(0,0,374,103,"REQUESTED (SESSION)","requested");Card(389,0,374,103,"PLANNED","planned");Card(778,0,374,103,"MECHANICAL COMPLETE","complete");
                    Card(0,114,374,103,"BATCHES STARTED","started");Card(389,114,374,103,"BATCHES COMPLETED","batches");Card(778,114,374,103,"ABORTED / UNKNOWN","abort");
                    var dist=Box(pageBody,"Distribution",0,230,1152,222,Tile);
                    Text(dist.rectTransform,"Heading","CAPSULE DISTRIBUTION  /  MECHANICAL COMPLETE · CAMERA CORRECT",16,5,1120,34,19,Muted,true);
                    for(int i=0;i<8;i++){float x=16+(i/4)*570,y=43+(i%4)*41;fields["type"+i]=Text(dist.rectTransform,"Type"+i,"",x,y,550,37,20,White);}
                    break;
                case 2:
                    Card(0,0,374,103,"VERIFIED PASSES (ATTEMPTS)","pass");Card(389,0,374,103,"VERIFIED FAILS (ATTEMPTS)","fail");Card(778,0,374,103,"SUCCESS RATE (VERIFIED)","rate");
                    Card(0,114,374,103,"CORRECT ON TABLE (BATCH)","delivered");Card(389,114,374,103,"WRONG ON TABLE (BATCH)","wrong");Card(778,114,374,103,"REQUESTED STILL MISSING","missing");
                    Card(0,228,570,103,"SUM CAMERA CORRECT (SESSION)","sum");Card(582,228,570,103,"UNAVAILABLE SCANS (SESSION)","unavailable");
                    Card(0,342,1152,110,"QUALITY STATE / CURRENT OR LAST BATCH","qstate",24);break;
                case 3:
                    Card(0,0,278,103,"MEAN ITEM TIME","cycle");Card(292,0,278,103,"ACTIVE CYCLE","active");Card(584,0,278,103,"HOLD / STOP","held");Card(876,0,276,103,"IDLE","idle");
                    var bg=Box(pageBody,"Graph",0,117,1152,335,Tile);
                    Text(bg.rectTransform,"GraphTitle","ITEM COMPLETION TIMES  /  LAST 20 OBSERVED",18,10,1100,35,19,Muted,true);
                    chart=Rect(bg.rectTransform,"Chart",18,58,1116,255).gameObject.AddComponent<PeetaTelemetryGraphic>();chart.color=Cyan;chart.raycastTarget=false;
                    break;
                default:
                    Text(pageBody,"LogTitle","SESSION EVENT LOG   /   NEWEST FIRST",0,0,850,37,22,Cyan,true);
                    Button(pageBody,"Older","OLDER",925,0,109,36,()=>{logOffset=Mathf.Min(logOffset+8,Mathf.Max(0,(data?.Snapshot?.recentEvents?.Length??0)-1));Refresh();});
                    Button(pageBody,"Newer","NEWER",1040,0,112,36,()=>{logOffset=Mathf.Max(0,logOffset-8);Refresh();});
                    for(int i=0;i<8;i++)
                    {
                        var r=Box(pageBody,"Log"+i,0,45+i*51,1152,46,i%2==0?Tile:new Color32(10,31,43,245));
                        var txt=Text(r.rectTransform,"Message","",12,0,1128,46,21,White);eventRows.Add(txt);
                    }break;
            }
        }
        void Set(string key,string val,Color? color=null){if(fields.TryGetValue(key,out var t)){t.text=val;t.color=color??White;}}
        static string N(int n)=>n<0?"N/A":n.ToString();
        static string TimeFmt(float seconds)=>seconds<0?"N/A":TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss");
        void Refresh()
        {
            if(!panel||!open)return;
            var s=data?data.Snapshot:null;
            if(s==null){system.text="NO DATA";system.color=Amber;return;}
            system.text=s.connected?"TELEMETRY LIVE":"NOT CONNECTED";system.color=s.connected?Green:Amber;
            var b=s.current;bool q=s.qualityBatchesObserved>0;int attempts=s.verifiedPassed+s.verifiedFailed;
            Set("status",s.systemStatus,s.cellState=="Running"?Green:s.cellState=="Emergency"?Red:Cyan);
            Set("step",s.robotStep);Set("door",s.door,s.door=="CLOSED"?Green:Amber);Set("emergency",s.emergency,s.emergency=="INACTIVE"?Green:Red);
            Set("batch",b==null?"--":b.completed+" / "+b.requested);if(ring)ring.SetProgress(b!=null&&b.requested>0?(float)b.completed/b.requested:0);Set("capsule",b!=null?"BATCH: "+b.capsule:s.selectedCapsule?.name??"--");
            Set("message",string.IsNullOrEmpty(s.operatorMessage)?"--":s.operatorMessage);
            Set("requested",N(s.requested));Set("planned",N(s.planned));Set("complete",N(s.mechanicallyCompleted));Set("started",N(s.batchesStarted));
            Set("batches",N(s.batchesCompleted));Set("abort",N(s.batchesAborted));Set("current",b==null?"--":b.completed+" / "+b.planned+" PLANNED");
            Set("last",b==null?"NO BATCH":b.capsule+" / "+b.outcome+" / QC "+b.qualityState);
            var distribution=s.byCapsule??Array.Empty<CapsuleSummary>();
            for(int i=0;i<8;i++)Set("type"+i,i<distribution.Length?distribution[i].name+"  "+distribution[i].mechanicalCompleted+
                "  /  "+(distribution[i].observedBatches>0?distribution[i].cameraCorrect.ToString()+(distribution[i].observedBatches<distribution[i].totalBatches?"*":""):"N/A"):"");
            Set("pass",q?N(s.verifiedPassed):"N/A",Green);Set("fail",q?N(s.verifiedFailed):"N/A",Red);
            Set("rate",q&&attempts>0?(100f*s.verifiedPassed/attempts).ToString("F1")+"%":"N/A",Cyan);
            Set("delivered",N(s.deliveredCurrent));Set("wrong",N(s.wrongCurrent));Set("missing",N(s.missingCurrent));
            Set("sum",s.deliveryBatchesObserved>0?N(s.deliveredReported):"N/A");Set("unavailable",q?N(s.qualityUnavailableScans):"N/A");
            Set("qstate",s.qualityState+"  /  "+s.qualityMessage,s.qualityState=="Complete"?Green:s.qualityState=="Failed"||s.qualityState=="WrongCapsule"?Red:White);
            Set("cycle",s.meanCycleSeconds>=0?s.meanCycleSeconds.ToString("F2")+" s":"N/A");Set("active",TimeFmt(s.activeSeconds));Set("held",TimeFmt(s.holdSeconds));Set("idle",TimeFmt(s.idleSeconds));
            if(chart)chart.SetValues(s.recentCycleSeconds);
            if(eventRows.Count>0)
            {
                var a=s.recentEvents??Array.Empty<PeetaEvent>();
                for(int i=0;i<eventRows.Count;i++){int k=a.Length-1-i-logOffset;eventRows[i].text=k>=0&&k<a.Length?a[k].timestamp+"  |  "+a[k].category+"  |  "+a[k].message:"";}
            }
            if(Time.unscaledTime>=exportNoticeUntil)footer.text="SESSION "+TimeFmt(s.elapsedSeconds)+"  /  READ ONLY  /  "+(page+1)+" OF "+names.Length;
        }
        void Export()
        {
            if(!data)return;
            try{string p=data.ExportCsv();Debug.Log("[PEETA Dashboard] CSV exported: "+p,this);footer.text="CSV EXPORTED TO PERSISTENT DATA";exportNoticeUntil=Time.unscaledTime+3f;}
            catch(Exception e){Debug.LogWarning("[PEETA Dashboard] Export failed: "+e.Message,this);}
        }
        void Feedback()
        {
            if(hapticFeedback)
            {
                var right=InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
                if(right.TryGetHapticCapabilities(out var caps)&&caps.supportsImpulse)right.SendHapticImpulse(0,.15f,.045f);
            }
            if(!clickSound)return;
            if(!sound){sound=gameObject.AddComponent<AudioSource>();sound.playOnAwake=false;sound.spatialBlend=0;sound.volume=.18f;}
            if(!tick)
            {
                const int hz=24000,n=1080;var a=new float[n];
                for(int i=0;i<n;i++){float t=(float)i/hz;a[i]=.22f*Mathf.Sin(2*Mathf.PI*880*t)*Mathf.Exp(-90*t);}
                tick=AudioClip.Create("PEETA tactile interface tick",n,1,hz,false);tick.SetData(a,0);
            }
            sound.PlayOneShot(tick);
        }
    }

    public sealed class PeetaRingGraphic:MaskableGraphic
    {
        private float fraction;
        public void SetProgress(float v){v=Mathf.Clamp01(v);if(Mathf.Abs(v-fraction)>.001f){fraction=v;SetVerticesDirty();}}
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();float r=Mathf.Min(rectTransform.rect.width,rectTransform.rect.height)*.48f;
            Vector2 c=rectTransform.rect.center;
            for(int i=0;i<64;i++)
            {
                float a=i*360f/64,b=a+4.4f;
                Arc(vh,c,r*.82f,r,a,b,i<Mathf.RoundToInt(fraction*64)?(Color32)color:new Color32(32,66,79,230));
            }
            for(int i=0;i<24;i++)Arc(vh,c,r*.70f,r*.725f,i*15,i*15+10,new Color32(58,125,140,220));
        }
        static void Arc(VertexHelper h,Vector2 c,float r0,float r1,float a,float b,Color32 col)
        {
            a*=Mathf.Deg2Rad;b*=Mathf.Deg2Rad;
            Vector2 p=new Vector2(Mathf.Sin(a),Mathf.Cos(a)),q=new Vector2(Mathf.Sin(b),Mathf.Cos(b));
            int k=h.currentVertCount;h.AddVert(c+p*r0,col,Vector2.zero);h.AddVert(c+p*r1,col,Vector2.zero);
            h.AddVert(c+q*r1,col,Vector2.zero);h.AddVert(c+q*r0,col,Vector2.zero);h.AddTriangle(k,k+1,k+2);h.AddTriangle(k,k+2,k+3);
        }
    }

    public sealed class PeetaTelemetryGraphic:MaskableGraphic
    {
        private float[] values=Array.Empty<float>();
        public void SetValues(float[] samples)
        {
            var a=samples??Array.Empty<float>();int start=Mathf.Max(0,a.Length-20);
            var next=a.Skip(start).ToArray();
            if(values.SequenceEqual(next))return;
            values=next;SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();Rect r=rectTransform.rect;float max=Mathf.Max(1f,values.Length>0?values.Max():1f);
            Color32 grid=new Color32(44,81,94,180);
            for(int i=0;i<=4;i++)Quad(vh,r.xMin,r.yMin+r.height*i/4,r.width,1.5f,grid);
            float step=r.width/Mathf.Max(20,values.Length);
            for(int i=0;i<values.Length;i++)
                Quad(vh,r.xMin+i*step+2,r.yMin,step*.73f,Mathf.Clamp01(values[i]/max)*r.height*.92f,(Color32)color);
        }
        static void Quad(VertexHelper h,float x,float y,float w,float z,Color32 c)
        {
            int k=h.currentVertCount;h.AddVert(new Vector3(x,y),c,Vector2.zero);h.AddVert(new Vector3(x,y+z),c,Vector2.zero);
            h.AddVert(new Vector3(x+w,y+z),c,Vector2.zero);h.AddVert(new Vector3(x+w,y),c,Vector2.zero);h.AddTriangle(k,k+1,k+2);h.AddTriangle(k,k+2,k+3);
        }
    }
}
