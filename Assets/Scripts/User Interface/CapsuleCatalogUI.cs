using System.Collections;
using UnityEngine;
using TMPro;

public class CapsuleCatalogUI : MonoBehaviour
{
    [Header("Riferimenti Carosello")]
    public RadialCapsuleCarousel carousel;

    [Header("Riferimenti Visione & Robot")]
    public VisionBatchManager visionBatchManager;
    public BatchPickAndPlace batchPickAndPlace;
    [Tooltip("Copia la rotazione di questo Transform sui target generati dalla visione.")]
    public Transform graspOrientationReference;

    [Header("Temporizzazione Avvio Robot")]
    [Tooltip("Secondi di attesa dopo la conferma di PEETA prima che parta il robot")]
    public float robotStartDelay = 2.0f;

    [Header("Pannello Dettagli")]
    public GameObject detailsPanel;
    public TextMeshProUGUI nameText;
    public TextMeshProUGUI originalManufacturerText;
    public TextMeshProUGUI compatibleManufacturerText;
    public TextMeshProUGUI materialText;
    public TextMeshProUGUI machinesText;
    public TextMeshProUGUI productTypeText;

    [Header("Posizionamento rispetto alla Capsula")]
    public float distanceBehindCapsule = 0.15f;
    [Tooltip("Negativo = pannello a SINISTRA e capsula a DESTRA")]
    public float horizontalOffset = -0.38f;
    public float verticalOffset = 0.0f;

    [Header("Testo Quantità (letto da BatchPickAndPlace)")]
    public TextMeshProUGUI quantityDisplayText;

    private CapsuleData currentCapsule;
    private bool isWaitingToStartRobot = false;

    void Start()
    {
        HideDetails();
    }

    void LateUpdate()
    {
        if (detailsPanel != null && detailsPanel.activeSelf)
        {
            AlignNextToSelectedCapsule();
        }
    }

    public void ShowDetails(CapsuleData data)
    {
        if (data == null) return;
        currentCapsule = data;

        if (nameText != null) nameText.text = data.capsuleName;
        if (originalManufacturerText != null) originalManufacturerText.text = $"Original Manufacturer:\n{data.originalManufacturer}";
        if (compatibleManufacturerText != null) compatibleManufacturerText.text = $"Compatible Manufacturer:\n{data.compatibleManufacturer}";
        if (materialText != null) materialText.text = $"Material: {data.material}";
        if (machinesText != null) machinesText.text = $"Compatible Machines:\n{data.compatibleMachines}";
        if (productTypeText != null) productTypeText.text = $"Product Type: {data.productType}";

        AlignNextToSelectedCapsule();

        if (detailsPanel != null) detailsPanel.SetActive(true);
    }

    private void AlignNextToSelectedCapsule()
    {
        if (carousel == null || Camera.main == null) return;

        Transform selectedSlot = carousel.GetSelectedSlotTransform();
        if (selectedSlot == null) return;

        Vector3 dirFromCam = selectedSlot.position - Camera.main.transform.position;
        dirFromCam.y = 0f;
        if (dirFromCam.sqrMagnitude < 0.001f) dirFromCam = Camera.main.transform.forward;
        dirFromCam.Normalize();

        // Asse destro rispetto allo sguardo dell'utente
        Vector3 rightDir = Vector3.Cross(Vector3.up, dirFromCam).normalized;

        transform.position = selectedSlot.position
                           + dirFromCam * distanceBehindCapsule
                           + rightDir * horizontalOffset
                           + Vector3.up * verticalOffset;

        transform.rotation = Quaternion.LookRotation(dirFromCam);
    }

    public void HideDetails()
    {
        if (detailsPanel != null) detailsPanel.SetActive(false);
    }

    // --- CHIAMATO DA PEETA QUANDO CONFERMI ---
    public void StartRobotFromVoice(int qty)
    {
        if (qty <= 0 || currentCapsule == null) return;

        if (visionBatchManager == null || batchPickAndPlace == null)
        {
            Debug.LogError("[Catalogo] Assegna VisionBatchManager e BatchPickAndPlace nell'Inspector!");
            return;
        }

        if (isWaitingToStartRobot || batchPickAndPlace.IsBatchRunning ||
            (batchPickAndPlace.robotProgram != null && batchPickAndPlace.robotProgram.IsRunning))
        {
            Debug.LogWarning("[Catalogo] Un ciclo è già in preparazione o in esecuzione.");
            return;
        }

        if (quantityDisplayText != null)
            quantityDisplayText.text = qty.ToString();

        StartCoroutine(DelayedRobotRoutine(currentCapsule));
    }

    private IEnumerator DelayedRobotRoutine(CapsuleData capsule)
    {
        isWaitingToStartRobot = true;
        HideDetails();

        if (robotStartDelay > 0f)
            yield return new WaitForSeconds(robotStartDelay);

        string classToDetect = !string.IsNullOrWhiteSpace(capsule.yoloClassName)
            ? capsule.yoloClassName.Trim()
            : capsule.capsuleName.Trim();

        visionBatchManager.SelectAndScanCapsule(classToDetect);

        if (graspOrientationReference != null && visionBatchManager.batchTransform != null)
        {
            for (int i = 0; i < visionBatchManager.batchTransform.childCount; i++)
            {
                visionBatchManager.batchTransform.GetChild(i).rotation = graspOrientationReference.rotation;
            }
        }

        batchPickAndPlace.quantityText = quantityDisplayText;
        batchPickAndPlace.StartBatchPickAndPlace();

        isWaitingToStartRobot = false;
    }
}