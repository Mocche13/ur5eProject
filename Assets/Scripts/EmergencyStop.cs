using UnityEngine;
using UnityEngine.EventSystems;

public class EmergencyStop : MonoBehaviour, IPointerClickHandler
{
    [Header("Riferimenti Robot & Sequenze")]
    public RobotProgram robotProgram;
    public RobotMotionController robotMotion;
    public UR5eRobotModel robotModel;
    public BatchPickAndPlace batchPickAndPlace;
    public Clamping[] grippers;

    [Header("Riferimenti UI & PEETA (Opzionali)")]
    public CapsuleCatalogUI catalogUI;
    public PeetaDirector peetaDirector;
    public bool notifyPeetaOnEmergencyStop = true;

    [Header("Semaforo (Opzionale)")]
    public RobotBeaconController beacon;

    [Header("Comportamento Emergency Stop")]
    [Tooltip("Se attivo, blocca nuovi avvii del robot finché non viene premuto il tasto Reset.")]
    public bool lockUntilReset = true;

    [Header("Input Click Mouse")]
    public bool allowMouseClick = true;
    public Camera raycastCamera;
    public float maxClickDistance = 30f;

    private int lastTriggerFrame = -1;

    private void Awake()
    {
        if (raycastCamera == null) raycastCamera = Camera.main;
        ResolveReferences();
    }

    private void Update()
    {
        if (!allowMouseClick) return;

        if (Input.GetMouseButtonDown(0))
        {
            if (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject())
            {
                TryHandleMouseClick();
            }
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        TriggerEmergencyStop();
    }

    private void TryHandleMouseClick()
    {
        Camera cam = raycastCamera != null ? raycastCamera : Camera.main;
        if (cam == null) return;

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        if (Physics.Raycast(ray, out RaycastHit hit, maxClickDistance, ~0, QueryTriggerInteraction.Collide))
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform))
            {
                TriggerEmergencyStop();
            }
        }
    }

    public void TriggerEmergencyStop()
    {
        var guard = PEETA.ProtectionMachineGuards.PEETACellController.Active;
        if (guard != null && guard.HasRobotBridge && !guard.DispatchingLegacyAction)
        {
            // If PMG is not yet configured, preserve the existing EmergencyStop behaviour.
            if (guard.RequestEmergencyFromLegacy(this)) return;
        }

        if (lastTriggerFrame == Time.frameCount) return;
        lastTriggerFrame = Time.frameCount;

        ResolveReferences();

        if (catalogUI != null)
        {
            catalogUI.CancelPendingRobotStart();
        }

        if (batchPickAndPlace != null)
        {
            batchPickAndPlace.ForceStopBatch();
        }

        if (robotProgram != null)
        {
            robotProgram.ForceResetState();
        }

        if (robotMotion != null)
        {
            if (lockUntilReset)
            {
                robotMotion.SetEmergencyStop(true);
            }
            else
            {
                robotMotion.Stop();
                robotMotion.StopAllCoroutines();
            }
        }

        if (robotModel != null)
        {
            robotModel.FreezeAtCurrentPose();
        }

        StopAllGrippers();

        if (notifyPeetaOnEmergencyStop && peetaDirector != null)
        {
            peetaDirector.NotifyEmergencyStopTriggered();
        }

        RobotBeaconController activeBeacon = ResolveActiveBeacon();
        activeBeacon?.SetError();

        Debug.LogWarning("[EmergencyStop] Arresto di emergenza attivato: robot congelato. Premi Reset per riprendere.", this);
    }

    public void ReleaseEmergencyStop()
    {
        var guard = PEETA.ProtectionMachineGuards.PEETACellController.Active;
        if (guard != null && guard.HasRobotBridge && !guard.DispatchingLegacyAction && guard.BlocksExternalEmergencyRelease)
        {
            Debug.LogWarning("[PMG] Emergency release blocked by active door/E-STOP hold.", this);
            return;
        }

        ResolveReferences();

        if (robotMotion != null)
        {
            robotMotion.SetEmergencyStop(false);
        }

        RobotBeaconController activeBeacon = ResolveActiveBeacon();
        activeBeacon?.SetReadyIdle();
    }

    private void StopAllGrippers()
    {
        if (grippers != null)
        {
            for (int i = 0; i < grippers.Length; i++)
            {
                if (grippers[i] != null)
                {
                    grippers[i].StopGripper();
                }
            }
        }

        if (robotProgram != null && robotProgram.grippers != null)
        {
            for (int i = 0; i < robotProgram.grippers.Length; i++)
            {
                Clamping g = robotProgram.grippers[i];
                if (g == null || IsInArray(grippers, g)) continue;
                g.StopGripper();
            }
        }
    }

    private static bool IsInArray(Clamping[] array, Clamping target)
    {
        if (array == null) return false;
        for (int i = 0; i < array.Length; i++)
        {
            if (array[i] == target) return true;
        }
        return false;
    }

    private RobotBeaconController ResolveActiveBeacon()
    {
        if (beacon != null) return beacon;
        if (robotProgram != null && robotProgram.beacon != null) return robotProgram.beacon;
        if (robotMotion != null && robotMotion.beacon != null) return robotMotion.beacon;
        return null;
    }

    private void ResolveReferences()
    {
        if (robotProgram == null) robotProgram = FindAnyObjectByType<RobotProgram>();

        if (robotMotion == null)
        {
            robotMotion = robotProgram != null && robotProgram.motion != null
                ? robotProgram.motion
                : FindAnyObjectByType<RobotMotionController>();
        }

        if (robotModel == null)
        {
            robotModel = robotMotion != null && robotMotion.robot != null
                ? robotMotion.robot
                : FindAnyObjectByType<UR5eRobotModel>();
        }

        if (batchPickAndPlace == null) batchPickAndPlace = FindAnyObjectByType<BatchPickAndPlace>();
        if (catalogUI == null) catalogUI = FindAnyObjectByType<CapsuleCatalogUI>();
        if (peetaDirector == null) peetaDirector = FindAnyObjectByType<PeetaDirector>();

        if (grippers == null || grippers.Length == 0)
        {
            if (robotProgram != null && robotProgram.grippers != null && robotProgram.grippers.Length > 0)
            {
                grippers = robotProgram.grippers;
            }
            else if (robotModel != null)
            {
                grippers = robotModel.GetComponentsInChildren<Clamping>();
            }
        }
    }
}
