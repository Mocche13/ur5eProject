using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using PEETA.ProtectionMachineGuards;

public class RobotProgram : MonoBehaviour
{
    [System.Serializable]
    public class JointPose
    {
        public string poseName = "Place Pose";
        public float[] anglesDeg = new float[UR5eRobotModel.JointCount];
    }

    [Header("Riferimenti")]
    public RobotMotionController motion;
    [Tooltip("Torretta semaforica collegata allo stato del robot/ciclo.")]
    public RobotBeaconController beacon;
    [Tooltip("Oggetto che definisce la posa di presa (target) del TCP.")]
    public Transform liveTarget;
    [Tooltip("Trascina qui le due ganasce che hanno lo script Clamping.")]
    public Clamping[] grippers;

    [Header("Posizioni di Piazzamento / Home (angoli in gradi)")]
    [Tooltip("Meglio partire da una posa con il braccio piegato: la posa tutta stesa è una singolarità.")]
    public bool applyHomeOnStart = false;
    [Min(1)]
    [Tooltip("Numero di posizioni di piazzamento da eseguire in sequenza ciclica.")]
    public int numberOfPlacements = 1;
    public List<JointPose> placementPoses = new List<JointPose>();

    [Header("Posa Intermedia (tra Home e Pick, angoli in gradi)")]
    [Tooltip("Attiva il passaggio da questa posa prima di andare sul target di presa e dopo il rilascio.")]
    public bool useIntermediatePose = true;
    public float[] intermediateAnglesDeg = new float[UR5eRobotModel.JointCount];

    private bool running;
    private int currentPlaceIndex = 0;

    public bool IsRunning => running;
    public bool LastCycleSucceeded { get; private set; }
    public string CurrentStep { get; private set; } = "IDLE";
    public int CurrentPlaceIndex => currentPlaceIndex;

    private RobotBeaconController ActiveBeacon => beacon != null ? beacon : (motion != null ? motion.beacon : null);

    // Aggiorna automaticamente il numero di slot nell'Inspector
    private void OnValidate()
    {
        if (numberOfPlacements < 1) numberOfPlacements = 1;

        if (placementPoses == null)
            placementPoses = new List<JointPose>();

        while (placementPoses.Count < numberOfPlacements)
        {
            placementPoses.Add(new JointPose
            {
                poseName = $"Place {placementPoses.Count + 1}",
                anglesDeg = new float[UR5eRobotModel.JointCount]
            });
        }

        while (placementPoses.Count > numberOfPlacements)
        {
            placementPoses.RemoveAt(placementPoses.Count - 1);
        }

        // Assicura che ogni elemento abbia sempre esattamente 6 giunti
        for (int i = 0; i < placementPoses.Count; i++)
        {
            if (placementPoses[i].anglesDeg == null || placementPoses[i].anglesDeg.Length != UR5eRobotModel.JointCount)
            {
                placementPoses[i].anglesDeg = new float[UR5eRobotModel.JointCount];
            }
        }
    }

    private void Awake()
    {
        if (motion == null) motion = GetComponent<RobotMotionController>();
        if (beacon == null && motion != null) beacon = motion.beacon;
    }

    private void Start()
    {
        if (applyHomeOnStart && motion != null && motion.robot != null && placementPoses.Count > 0)
            motion.robot.SetJointAngles(placementPoses[0].anglesDeg);

        ActiveBeacon?.SetReadyIdle();
    }

    // ------------------------------------------------------------------
    // SEQUENZA AUTOMATICA COMPLETA (Collega questo metodo al bottone UI)
    // ------------------------------------------------------------------

    /// <summary>Esegue in sequenza: Intermedia -> MoveJ al target -> Grab -> Place[i] -> Release -> Intermedia.</summary>
    public void RunPickAndPlace() { TryRunPickAndPlace(false); }
    public bool TryRunPickAndPlaceFromBatch() => TryRunPickAndPlace(true);
    private bool TryRunPickAndPlace(bool fromBatch)
    {
        if (!motion || motion.BlocksNewMotion || !PEETACellController.ExternalStartPermitted)
        {
            Debug.LogWarning("[RobotProgram] Start blocked: controller/guard/emergency.",this); return false;
        }
        if (running || !liveTarget || placementPoses == null || placementPoses.Count == 0)
        {
            Debug.LogWarning("[RobotProgram] Cycle busy or target/placements missing.",this); return false;
        }
        running = true; LastCycleSucceeded=false; CurrentStep="PREPARING";
        StartCoroutine(PickAndPlaceRoutine(fromBatch)); return true;
    }

    /// <summary>Fa ripartire la sequenza di piazzamento dalla prima posizione (indice 0).</summary>
    public void ResetPlacementSequence()
    {
        if (running || (motion && motion.IsGuardPaused)) return;
        currentPlaceIndex = 0;
        if (!running)
        {
            ActiveBeacon?.SetReadyIdle();
        }
    }

    /// <summary>Interrompe eventuali coroutine attive e riporta lo stato del ciclo a fermo/pronto.</summary>
    public void ForceResetState()
    {
        StopAllCoroutines();
        running = false; LastCycleSucceeded=false; CurrentStep="IDLE";
        currentPlaceIndex = 0;
    }

    private IEnumerator PickAndPlaceRoutine(bool fromBatch)
    {
        // A standalone operation needs its own warning; a batch warns only once.
        if (!fromBatch && PEETACellController.Active)
        {
            float warning=PEETACellController.Active.PlayNewCycleWarning();
            yield return motion.GuardDelay(warning);
        }
        while(motion.IsGuardPaused && !motion.IsEmergencyStopped) yield return null;
        if(motion.IsEmergencyStopped){running=false;CurrentStep="ABORTED";yield break;}
        ActiveBeacon?.SetRobotMoving();

        while(motion.IsGuardPaused && !motion.IsEmergencyStopped) yield return null;
        if(motion.IsEmergencyStopped){running=false;CurrentStep="ABORTED";yield break;}
        CurrentStep="APPROACH";
        // 1. Posizione intermedia (avvicinamento ad angoli precisi)
        if (useIntermediatePose && intermediateAnglesDeg != null && intermediateAnglesDeg.Length == UR5eRobotModel.JointCount)
        {
            yield return motion.MoveJToAnglesForProgram(intermediateAnglesDeg);
            if (!motion.LastMoveSucceeded)
            {
                Debug.LogWarning("[RobotProgram] Sequenza interrotta durante il passaggio alla posa intermedia.");
                ActiveBeacon?.SetError();
                running = false; CurrentStep="FAULT";
                yield break;
            }
        }

        while(motion.IsGuardPaused && !motion.IsEmergencyStopped) yield return null;
        if(motion.IsEmergencyStopped){running=false;CurrentStep="ABORTED";yield break;}
        CurrentStep="PICK APPROACH";
        // 2. Movimento verso il target (MoveJ)
        yield return motion.MoveJForProgram(liveTarget.position, liveTarget.rotation);
        if (!motion.LastMoveSucceeded)
        {
            Debug.LogWarning("[RobotProgram] Sequenza interrotta: target irraggiungibile.");
            ActiveBeacon?.SetError();
            running = false; CurrentStep="FAULT";
            yield break;
        }

        while(motion.IsGuardPaused && !motion.IsEmergencyStopped) yield return null;
        if(motion.IsEmergencyStopped){running=false;CurrentStep="ABORTED";yield break;}
        CurrentStep="GRIP CLOSING";
        // 3. Chiusura pinza (Grab) e attesa del completamento
        ActiveBeacon?.SetRobotMoving();
        if (grippers != null && grippers.Length > 0)
        {
            foreach (var g in grippers)
            {
                if (g != null) g.CloseGripper();
            }

            yield return new WaitForFixedUpdate();
            while ((motion.IsGuardPaused || AreGrippersMoving()) && !motion.IsEmergencyStopped)
                yield return null;
            if(motion.IsEmergencyStopped){running=false;CurrentStep="ABORTED";yield break;}
        }

        ActiveBeacon?.SetWaitingOrWarning();
        yield return motion.GuardDelay(0.2f); // breve pausa di stabilizzazione

        while(motion.IsGuardPaused && !motion.IsEmergencyStopped) yield return null;
        if(motion.IsEmergencyStopped){running=false;CurrentStep="ABORTED";yield break;}
        CurrentStep="PLACE APPROACH";
        // 4. Movimento verso la posizione di piazzamento corrente (angoli dei giunti)
        float[] targetPlaceAngles = placementPoses[currentPlaceIndex].anglesDeg;
        yield return motion.MoveJToAnglesForProgram(targetPlaceAngles);
        if (!motion.LastMoveSucceeded)
        {
            Debug.LogWarning($"[RobotProgram] Sequenza interrotta durante il movimento verso la posa di piazzamento {currentPlaceIndex}.");
            ActiveBeacon?.SetError();
            running = false; CurrentStep="FAULT";
            yield break;
        }

        while(motion.IsGuardPaused && !motion.IsEmergencyStopped) yield return null;
        if(motion.IsEmergencyStopped){running=false;CurrentStep="ABORTED";yield break;}
        CurrentStep="GRIP OPENING";
        // 5. Apertura pinza e rilascio oggetto (Release)
        ActiveBeacon?.SetRobotMoving();
        if (grippers != null && grippers.Length > 0)
        {
            foreach (var g in grippers)
            {
                if (g != null) g.OpenGripper();
            }

            yield return new WaitForFixedUpdate();
            while ((motion.IsGuardPaused || AreGrippersMoving()) && !motion.IsEmergencyStopped)
                yield return null;
            if(motion.IsEmergencyStopped){running=false;CurrentStep="ABORTED";yield break;}
        }

        while(motion.IsGuardPaused && !motion.IsEmergencyStopped) yield return null;
        if(motion.IsEmergencyStopped){running=false;CurrentStep="ABORTED";yield break;}
        CurrentStep="RETURN";
        // 6. Ritorno alla posa intermedia dopo il rilascio
        if (useIntermediatePose && intermediateAnglesDeg != null && intermediateAnglesDeg.Length == UR5eRobotModel.JointCount)
        {
            ActiveBeacon?.SetRobotMoving();
            yield return motion.MoveJToAnglesForProgram(intermediateAnglesDeg);
            if (!motion.LastMoveSucceeded)
            {
                Debug.LogWarning("[RobotProgram] Sequenza interrotta durante il ritorno alla posa intermedia.");
                ActiveBeacon?.SetError();
                running = false; CurrentStep="FAULT";
                yield break;
            }
        }

        // Passa alla posizione successiva; se era l'ultima, ricomincia dalla prima (0)
        while(motion.IsGuardPaused && !motion.IsEmergencyStopped) yield return null;
        if(motion.IsEmergencyStopped){running=false;CurrentStep="ABORTED";yield break;}
        currentPlaceIndex = (currentPlaceIndex + 1) % placementPoses.Count;
        LastCycleSucceeded=true; CurrentStep="COMPLETE";
        running = false;
        ActiveBeacon?.SetReadyIdle();
    }

    private bool AreGrippersMoving()
    {
        if (grippers == null) return false;
        for (int i = 0; i < grippers.Length; i++)
        {
            if (grippers[i] != null && grippers[i].IsMoving)
                return true;
        }
        return false;
    }

    // ------------------------------------------------------------------
    // Strumenti editor
    // ------------------------------------------------------------------

    [ContextMenu("Allinea Live Target al TCP")]
    public void SnapLiveTargetToTcp()
    {
        if (liveTarget == null || motion == null || motion.robot == null || motion.robot.tcp == null)
        {
            Debug.LogWarning("[RobotProgram] Servono liveTarget e TCP assegnati.", this);
            return;
        }
        liveTarget.SetPositionAndRotation(motion.robot.tcp.position, motion.robot.tcp.rotation);
    }

    private void OnDrawGizmos()
    {
        if (liveTarget != null)
        {
            Vector3 p = liveTarget.position;
            float L = 0.08f;
            Gizmos.color = Color.red; Gizmos.DrawLine(p, p + liveTarget.right * L);
            Gizmos.color = Color.green; Gizmos.DrawLine(p, p + liveTarget.up * L);
            Gizmos.color = Color.blue; Gizmos.DrawLine(p, p + liveTarget.forward * L);

            if (motion != null && motion.robot != null && motion.robot.tcp != null)
            {
                Gizmos.color = Color.white;
                Gizmos.DrawLine(motion.robot.tcp.position, p);
            }
        }
    }
}