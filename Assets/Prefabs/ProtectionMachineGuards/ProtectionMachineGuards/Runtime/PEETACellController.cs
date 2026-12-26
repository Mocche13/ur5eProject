using UnityEngine;
using UnityEngine.Events;

namespace PEETA.ProtectionMachineGuards
{
    /// <summary>Virtual process state only. Not a real machine safety controller.</summary>
    [DisallowMultipleComponent]
    public sealed class PEETACellController : MonoBehaviour
    {
        public enum CellState { Ready, Running, Stopped, DoorOpen, ResetRequired, Emergency }
        [Header("Geometry references (already assigned)")]
        public Transform doorPivot;
        public Renderer redLens, amberLens, greenLens;
        public Transform screenAnchor;
        public GameObject previewStatus;
        public Transform previewStatusPosition;
        public PEETACellInput emergencyInput;
        [Header("Simulation parameters")]
        [Range(1f, 110f)] public float doorOpenDegrees = 95f;
        [Min(1f)] public float doorSpeed = 100f;
        [Min(0f)] public float lampEmission = 2.5f;
        [Header("Connect your existing robot controller here")]
        public UnityEvent onStartRequested = new UnityEvent();
        public UnityEvent onStopRequested = new UnityEvent();
        public UnityEvent onResetAccepted = new UnityEvent();
        public UnityEvent onEmergencyEngaged = new UnityEvent();
        public UnityEvent onEmergencyReleased = new UnityEvent();
        public UnityEvent<bool> onRunPermissionChanged = new UnityEvent<bool>();
        [Header("Optional status output")]
        public UnityEvent<string> onStatusChanged = new UnityEvent<string>();
        [SerializeField] private CellState state = CellState.Ready;
        public CellState State => state;
        public bool EmergencyLatched => emergency;
        public bool DoorClosed => !targetOpen && Mathf.Abs(angle) < 0.1f;
        public bool Running => running;
        public bool RunPermitted => DoorClosed && !emergency && !needsReset;
        private bool targetOpen, needsReset, emergency, running, stopped, initialised, lastPermission;
        private float angle;
        private Quaternion closedRotation;
        private TextMesh statusText;
        private Renderer statusRenderer;
        private MaterialPropertyBlock block;
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            if (!doorPivot) { Debug.LogError("PEETA: door pivot is not assigned.", this); enabled = false; return; }
            block = new MaterialPropertyBlock();
            closedRotation = doorPivot.localRotation;
            targetOpen = false; angle = 0f; needsReset = emergency = running = stopped = false;
            initialised = true;
            CreateStatusDisplay();
            Refresh(true);
        }
        private void Update()
        {
            if (!initialised) return;
            angle = Mathf.MoveTowards(angle, targetOpen ? doorOpenDegrees : 0f, doorSpeed * Time.deltaTime);
            doorPivot.localRotation = closedRotation * Quaternion.AngleAxis(angle, Vector3.up);
            Refresh(false);
        }
        public void ToggleDoor() => SetDoorOpen(!targetOpen);
        public void SetDoorOpen(bool open)
        {
            if (!initialised || targetOpen == open) return;
            targetOpen = open;
            if (open) { needsReset = true; StopInternal(true); }
            Refresh(false);
        }
        [ContextMenu("Test / START")]
        public void RequestStart()
        {
            if (!initialised || !RunPermitted || running) return;
            running = true; stopped = false; onStartRequested.Invoke(); Refresh(false);
        }
        [ContextMenu("Test / STOP")]
        public void RequestStop() { if (!initialised) return; StopInternal(true); Refresh(false); }
        private void StopInternal(bool forceNotification)
        {
            bool wasRunning = running; running = false; stopped = true;
            if (wasRunning || forceNotification) onStopRequested.Invoke();
        }
        [ContextMenu("Test / RESET")]
        public void RequestReset()
        {
            if (!initialised || !DoorClosed || emergency || running) return;
            needsReset = false; stopped = false; onResetAccepted.Invoke(); Refresh(false);
        }
        [ContextMenu("Test / EMERGENCY")]
        public void EngageEmergency()
        {
            if (!initialised || emergency) return;
            emergency = true; needsReset = true; StopInternal(true);
            onEmergencyEngaged.Invoke(); Refresh(false);
        }
        [ContextMenu("Test / RELEASE EMERGENCY")]
        public void ReleaseEmergency()
        {
            if (!initialised || !emergency) return;
            emergency = false; needsReset = true; onEmergencyReleased.Invoke(); Refresh(false);
        }
        [ContextMenu("Test / OPEN OR CLOSE DOOR")]
        public void TestToggleDoor() => ToggleDoor();
        private void Refresh(bool force)
        {
            if (!initialised) return;
            CellState next = emergency ? CellState.Emergency : !DoorClosed ? CellState.DoorOpen :
                needsReset ? CellState.ResetRequired : running ? CellState.Running : stopped ? CellState.Stopped : CellState.Ready;
            bool permitted = RunPermitted;
            if (force || permitted != lastPermission) { lastPermission = permitted; onRunPermissionChanged.Invoke(permitted); }
            if (!force && next == state) return;
            state = next;
            string label = next == CellState.Running ? "RUNNING" : next == CellState.Emergency ? "EMERGENCY STOP" :
                next == CellState.DoorOpen ? "DOOR OPEN" : next == CellState.ResetRequired ? "RESET REQUIRED" :
                next == CellState.Stopped ? "STOPPED" : "WAITING";
            Lamp(redLens, next == CellState.Emergency || next == CellState.Stopped, new Color(1f,.025f,.015f));
            Lamp(amberLens, next == CellState.Ready || next == CellState.DoorOpen || next == CellState.ResetRequired, new Color(1f,.5f,.015f));
            Lamp(greenLens, next == CellState.Running, new Color(.02f,1f,.12f));
            UpdateStatusText(label);
            onStatusChanged.Invoke(label);
        }
        private void Lamp(Renderer lens, bool active, Color c)
        {
            if (!lens) return;
            lens.GetPropertyBlock(block);
            block.SetColor(Emission, active ? c * lampEmission : Color.black);
            block.SetColor(BaseColor, active ? c : c * .26f);
            lens.SetPropertyBlock(block); block.Clear();
        }
        private void CreateStatusDisplay()
        {
            if (!screenAnchor || !previewStatusPosition) return;
            Font font = null;
            try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
            catch (System.Exception) { }
            if (!font) { try { font = Font.CreateDynamicFontFromOSFont("Arial", 64); } catch (System.Exception) { } }
            if (!font) return; // retain the static edit-mode preview if no usable font
            GameObject go = new GameObject("HMI_LiveStatus");
            go.transform.SetParent(screenAnchor, false);
            go.transform.position = previewStatusPosition.position - screenAnchor.forward * .0015f;
            go.transform.rotation = screenAnchor.rotation;
            statusText = go.AddComponent<TextMesh>(); statusText.font = font;
            statusText.fontSize = 64; statusText.characterSize = .015f;
            statusText.anchor = TextAnchor.MiddleCenter; statusText.alignment = TextAlignment.Center;
            statusText.color = new Color(.83f,.94f,1f);
            statusRenderer = go.GetComponent<Renderer>();
            if (!statusRenderer) statusRenderer = go.AddComponent<MeshRenderer>();
            if (statusRenderer && font.material) statusRenderer.sharedMaterial = font.material;
            if (previewStatus) previewStatus.SetActive(false);
        }
        private void UpdateStatusText(string label)
        {
            if (!statusText) return;
            statusText.text = label;
            statusText.transform.localScale = Vector3.one;
            // Conservative fit for the 0.328 x 0.059 m status strip.
            if (statusRenderer)
            {
                Vector3 size = statusRenderer.localBounds.size;
                float scale = Mathf.Min(1f, .29f / Mathf.Max(size.x, .001f), .04f / Mathf.Max(size.y, .001f));
                statusText.transform.localScale = Vector3.one * scale;
            }
        }
    }
}
