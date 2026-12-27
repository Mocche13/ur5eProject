using UnityEngine;
using UnityEngine.EventSystems;

[RequireComponent(typeof(Collider))]
public class ResetCubeButton : MonoBehaviour, IPointerClickHandler
{
    [Header("Riferimenti Robot & Ciclo")]
    public RobotProgram robotProgram;
    public RobotMotionController robotMotion;
    public UR5eRobotModel robotModel;
    public BatchPickAndPlace batchPickAndPlace;
    public CapsuleCatalogUI catalogUI;

    [Header("Posa di Reset (Braccio Alzato)")]
    [Tooltip("Se attivo, usa la posa intermedia (intermediateAnglesDeg) di RobotProgram come posa di reset.")]
    public bool useIntermediatePoseAsReset = false;
    public bool moveSmoothlyInsteadOfInstantSnap = false;
    public float smoothResetSpeedDeg = 90f;

    [Header("Spawner Capsule")]
    public RandomSpawner capsuleSpawner;
    [Tooltip("Opzionale: se assegni il padre del tavolo nero o un contenitore extra, pulisce anche eventuali residui lì dentro.")]
    public Transform extraCleanupContainer;

    [Header("Semaforo (Opzionale)")]
    public RobotBeaconController beacon;

    [Header("Input Click Mouse")]
    public bool allowMouseClick = true;
    public Camera raycastCamera;
    public float maxClickDistance = 30f;

    private float[] initialAnglesDeg;
    private int lastResetFrame = -1;

    private void Awake()
    {
        if (raycastCamera == null) raycastCamera = Camera.main;
        ResolveReferences();

        if (robotModel != null && robotModel.Initialize())
        {
            initialAnglesDeg = robotModel.GetAngles();
        }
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
        TriggerReset();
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
                TriggerReset();
            }
        }
    }

    public void TriggerReset()
    {
        var guard = PEETA.ProtectionMachineGuards.PEETACellController.Active;
        if (guard != null && guard.HasRobotBridge && !guard.DispatchingLegacyAction)
        {
            guard.RequestResetFromLegacy(this);
            return;
        }

        if (lastResetFrame == Time.frameCount) return;
        lastResetFrame = Time.frameCount;
        ResolveReferences();

        if (catalogUI != null)
        {
            catalogUI.CancelPendingRobotStart();
        }

        if (batchPickAndPlace != null)
        {
            batchPickAndPlace.ForceStopBatch();
            batchPickAndPlace.ResetBatchProgress();
        }

        if (robotMotion != null)
        {
            robotMotion.SetEmergencyStop(false);
            robotMotion.Stop();
            robotMotion.StopAllCoroutines();
        }

        if (robotProgram != null)
        {
            robotProgram.ForceResetState();

            if (robotProgram.grippers != null)
            {
                for (int i = 0; i < robotProgram.grippers.Length; i++)
                {
                    if (robotProgram.grippers[i] != null)
                    {
                        robotProgram.grippers[i].OpenGripper();
                    }
                }
            }
        }

        float[] targetAngles = ResolveResetAngles();

        if (robotModel != null && robotModel.Initialize() && targetAngles != null)
        {
            if (moveSmoothlyInsteadOfInstantSnap && robotMotion != null)
            {
                robotMotion.StartCoroutine(robotMotion.MoveJToAngles(targetAngles, smoothResetSpeedDeg));
            }
            else
            {
                ApplyAnglesImmediate(targetAngles);
            }
        }

        if (extraCleanupContainer != null)
        {
            for (int i = extraCleanupContainer.childCount - 1; i >= 0; i--)
            {
                Destroy(extraCleanupContainer.GetChild(i).gameObject);
            }
        }

        if (capsuleSpawner != null)
        {
            capsuleSpawner.RigeneraOggetti();
        }
        else
        {
            Debug.LogWarning("[ResetCubeButton] RandomSpawner non assegnato.", this);
        }

        RobotBeaconController activeBeacon = beacon != null
            ? beacon
            : (robotProgram != null && robotProgram.beacon != null
                ? robotProgram.beacon
                : (robotMotion != null ? robotMotion.beacon : null));

        activeBeacon?.SetReadyIdle();
    }

    private float[] ResolveResetAngles()
    {
        if (useIntermediatePoseAsReset &&
            robotProgram != null &&
            robotProgram.intermediateAnglesDeg != null &&
            robotProgram.intermediateAnglesDeg.Length == UR5eRobotModel.JointCount)
        {
            return robotProgram.intermediateAnglesDeg;
        }

        if (robotProgram != null &&
            robotProgram.placementPoses != null &&
            robotProgram.placementPoses.Count > 0 &&
            robotProgram.placementPoses[0].anglesDeg != null &&
            robotProgram.placementPoses[0].anglesDeg.Length == UR5eRobotModel.JointCount)
        {
            return robotProgram.placementPoses[0].anglesDeg;
        }

        if (initialAnglesDeg != null && initialAnglesDeg.Length == UR5eRobotModel.JointCount)
        {
            return initialAnglesDeg;
        }

        return null;
    }

    private void ApplyAnglesImmediate(float[] angles)
    {
        robotModel.SetJointAngles(angles, true);

        if (robotModel.useArticulationBodies)
        {
            ArticulationBody[] bodies = robotModel.GetComponentsInChildren<ArticulationBody>();
            for (int i = 0; i < bodies.Length; i++)
            {
                ArticulationBody ab = bodies[i];
                if (ab == null) continue;
                ab.linearVelocity = Vector3.zero;
                ab.angularVelocity = Vector3.zero;
            }
        }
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
        if (capsuleSpawner == null) capsuleSpawner = FindAnyObjectByType<RandomSpawner>();
    }
}