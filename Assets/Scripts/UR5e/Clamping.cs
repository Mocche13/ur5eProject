using UnityEngine;

public class Clamping : MonoBehaviour
{
    [Header("Riferimenti")]
    [SerializeField] private Light sceneLight;
    [SerializeField] private bool canGrabObject = true;
    [Tooltip("Tag degli oggetti che la pinza può afferrare. Ignorerà tavolo e altri ostacoli.")]
    [SerializeField] private string pickableTag = "Pickable";
    [Tooltip("Lascia vuoto per afferrare automaticamente qualsiasi oggetto toccato dalla pinza.")]
    public GameObject childObject;

    [Header("Impostazioni Movimento URDF")]
    [SerializeField] private float speed = 0.05f;
    [SerializeField] private bool invertDirection = false;

    [Header("Parametri Motore")]
    [SerializeField] private float motorStiffness = 10000f;
    [SerializeField] private float motorDamping = 100f;
    [SerializeField] private float motorForceLimit = 1000f;

    private enum GripperState { Closing, Opening }
    private GripperState state = GripperState.Opening;

    private ArticulationBody ab;
    private Collider jawCollider;
    private float currentTargetPos;
    private bool isMoving = true;
    private Transform robotRoot;
    private GameObject grabbedObject;

    public bool IsMoving => isMoving;
    public bool IsGuardPaused { get; private set; }

    // Do not call StopGripper/OpenGripper: preserve state, isMoving and grabbedObject.
    public void SetGuardPause(bool pause)
    {
        if (IsGuardPaused == pause) return;
        IsGuardPaused = pause;
        if (pause) CaptureAndHoldJaw();
        else if (ab != null && isMoving) ab.WakeUp();
    }

    private void Awake()
    {
        ab = GetComponent<ArticulationBody>();
        jawCollider = GetComponentInChildren<Collider>();
        robotRoot = transform.root;
    }

    private void Start()
    {
        if (ab != null)
        {
            currentTargetPos = ab.xDrive.target;
        }
    }

    public void SetLightEnabled(bool value)
    {
        if (sceneLight != null)
            sceneLight.enabled = value;
    }

    public void CloseGripper()
    {
        if (IsGuardPaused) return;
        state = GripperState.Closing;
        isMoving = true;

        if (ab != null) ab.WakeUp();

        CheckExistingOverlap();
    }

    public void OpenGripper()
    {
        if (IsGuardPaused) return;
        GameObject objToRelease = grabbedObject != null ? grabbedObject : childObject;

        if (objToRelease != null && objToRelease.transform.parent == transform)
        {
            objToRelease.transform.SetParent(null, true);

            Collider[] cols = objToRelease.GetComponentsInChildren<Collider>();
            for (int i = 0; i < cols.Length; i++)
            {
                cols[i].isTrigger = false;
            }

            Rigidbody rb = objToRelease.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.WakeUp();
            }
        }

        grabbedObject = null;
        childObject = null;

        state = GripperState.Opening;
        isMoving = true;
    }

    public void StopGripper()
    {
        isMoving = false;
        CaptureAndHoldJaw();
    }

    private void CaptureAndHoldJaw()
    {
        if (ab != null)
        {
            if (ab.jointPosition.dofCount > 0)
            {
                float actualPos = (ab.jointType == ArticulationJointType.RevoluteJoint)
                    ? ab.jointPosition[0] * Mathf.Rad2Deg
                    : ab.jointPosition[0];

                currentTargetPos = actualPos;

                ArticulationDrive drive = ab.xDrive;
                drive.target = currentTargetPos;
                ab.xDrive = drive;
            }

            int dof = ab.jointVelocity.dofCount;
            if (dof == 1) ab.jointVelocity = new ArticulationReducedSpace(0f);
            else if (dof == 2) ab.jointVelocity = new ArticulationReducedSpace(0f, 0f);
            else if (dof == 3) ab.jointVelocity = new ArticulationReducedSpace(0f, 0f, 0f);

            ab.linearVelocity = Vector3.zero;
            ab.angularVelocity = Vector3.zero;
        }
    }

    private void CheckExistingOverlap()
    {
        if (IsGuardPaused || jawCollider == null || !isMoving || state != GripperState.Closing) return;

        Bounds b = jawCollider.bounds;
        Collider[] hits = Physics.OverlapBox(b.center, b.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);

        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] == jawCollider) continue;
            if (hits[i].transform.root == robotRoot) continue;
            if (!IsPickable(hits[i].gameObject)) continue;

            Rigidbody hitRb = hits[i].GetComponentInParent<Rigidbody>();
            if (hitRb != null) hitRb.WakeUp();

            HandleContact(hits[i].gameObject);
            if (!isMoving) break;
        }
    }

    private void FixedUpdate()
    {
        if (IsGuardPaused)
        {
            if (ab != null)
            {
                ArticulationDrive held=ab.xDrive;held.target=currentTargetPos;ab.xDrive=held;
                if(ab.jointVelocity.dofCount==1)ab.jointVelocity=new ArticulationReducedSpace(0f);
                ab.linearVelocity=Vector3.zero;ab.angularVelocity=Vector3.zero;
            }
            return;
        }
        if (!isMoving || ab == null) return;

        if (state == GripperState.Closing)
        {
            CheckExistingOverlap();
            if (!isMoving) return;
        }

        if (ab.jointType == ArticulationJointType.PrismaticJoint || 
            ab.jointType == ArticulationJointType.RevoluteJoint)
        {
            float dir = (state == GripperState.Closing) ? -1f : 1f;
            if (invertDirection) dir = -dir;

            currentTargetPos += speed * dir * Time.fixedDeltaTime;

            ArticulationDrive drive = ab.xDrive;

            if (drive.lowerLimit < drive.upperLimit)
            {
                if (currentTargetPos <= drive.lowerLimit)
                {
                    currentTargetPos = drive.lowerLimit;
                    isMoving = false;
                }
                else if (currentTargetPos >= drive.upperLimit)
                {
                    currentTargetPos = drive.upperLimit;
                    isMoving = false;
                }
            }

            drive.target = currentTargetPos;

            if (drive.stiffness <= 0f) drive.stiffness = motorStiffness;
            if (drive.damping <= 0f) drive.damping = motorDamping;
            if (drive.forceLimit <= 0f) drive.forceLimit = motorForceLimit;

            ab.xDrive = drive;
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        HandleContact(collision.gameObject);
    }

    private void OnCollisionStay(Collision collision)
    {
        HandleContact(collision.gameObject);
    }

    private void OnTriggerEnter(Collider other)
    {
        HandleContact(other.gameObject);
    }

    private void OnTriggerStay(Collider other)
    {
        HandleContact(other.gameObject);
    }

    private bool IsPickable(GameObject obj)
    {
        if (string.IsNullOrEmpty(pickableTag)) return true;
        if (obj.CompareTag(pickableTag)) return true;

        // Controlla anche il genitore con Rigidbody nel caso il collider sia su un oggetto figlio
        Rigidbody parentRb = obj.GetComponentInParent<Rigidbody>();
        return parentRb != null && parentRb.gameObject.CompareTag(pickableTag);
    }

    private void HandleContact(GameObject hitObject)
    {
        if (IsGuardPaused || !isMoving || state != GripperState.Closing) return;
        if (hitObject.transform.root == robotRoot) return;
        if (!IsPickable(hitObject)) return;

        isMoving = false;

        if (!canGrabObject || grabbedObject != null) return;

        Rigidbody targetRb = hitObject.GetComponentInParent<Rigidbody>();
        grabbedObject = targetRb != null ? targetRb.gameObject : hitObject;

        // Se l'oggetto è già stato afferrato dall'altra ganascia, non toccarlo
        if (grabbedObject.transform.parent != null && grabbedObject.transform.parent.root == robotRoot)
            return;

        Collider[] cols = grabbedObject.GetComponentsInChildren<Collider>();
        for (int i = 0; i < cols.Length; i++)
        {
            cols[i].isTrigger = true;
        }

        if (targetRb != null)
        {
            targetRb.isKinematic = true;
            targetRb.useGravity = false;
        }

        grabbedObject.transform.SetParent(transform, true);
    }
}