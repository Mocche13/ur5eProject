using UnityEngine;
using TMPro;

public class CapsuleCatalogUI : MonoBehaviour
{
    [Header("Riferimenti Carosello")]
    public RadialCapsuleCarousel carousel;

    [Header("Riferimenti Visione & Robot")]
    public VisionBatchManager visionBatchManager;
    public BatchPickAndPlace batchPickAndPlace;
    [Tooltip("Opzionale: copia la rotazione di questo Transform (es. liveTarget) sui target generati dalla visione, così la pinza scende verticale.")]
    public Transform graspOrientationReference;

    [Header("Pannello Dettagli")]
    public GameObject detailsPanel;
    public TextMeshProUGUI nameText;
    public TextMeshProUGUI originalManufacturerText;
    public TextMeshProUGUI compatibleManufacturerText;
    public TextMeshProUGUI materialText;
    public TextMeshProUGUI machinesText;
    public TextMeshProUGUI productTypeText;

    [Header("Posizionamento rispetto alla Capsula")]
    public float distanceBehindCapsule = 0.14f;

    [Header("Tastierino Numerico Quantità")]
    public TextMeshProUGUI quantityDisplayText;
    public int maxDigits = 3;

    private CapsuleData currentCapsule;
    private string currentQuantityString = "";

    void Start()
    {
        HideDetails();
        ResetQuantity();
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

        ResetQuantity();
        AlignBehindSelectedCapsule();

        if (detailsPanel != null) detailsPanel.SetActive(true);
    }

    private void AlignBehindSelectedCapsule()
    {
        if (carousel == null || Camera.main == null) return;

        Transform selectedSlot = carousel.GetSelectedSlotTransform();
        if (selectedSlot == null) return;

        Vector3 dirFromCam = selectedSlot.position - Camera.main.transform.position;
        dirFromCam.y = 0f;
        if (dirFromCam.sqrMagnitude < 0.001f) dirFromCam = Camera.main.transform.forward;
        dirFromCam.Normalize();

        transform.position = selectedSlot.position + dirFromCam * distanceBehindCapsule;
        transform.rotation = Quaternion.LookRotation(dirFromCam);
    }

    public void HideDetails()
    {
        if (detailsPanel != null) detailsPanel.SetActive(false);
    }

    public bool IsOpen()
    {
        return detailsPanel != null && detailsPanel.activeSelf;
    }

    // --- Nomi originali per i bottoni già configurati ---
    public void OnKeypadDigitPressed(string digit) => OnDigitPressed(digit);
    public void OnKeypadClearPressed() => OnClearPressed();
    public void OnKeypadConfirmPressed() => OnConfirmPressed();
    public void OnBackPressed() => HideDetails();

    // --- Metodi effettivi ---
    public void OnDigitPressed(string digit)
    {
        if (currentQuantityString.Length >= maxDigits) return;
        if (currentQuantityString == "0") currentQuantityString = "";

        currentQuantityString += digit;
        UpdateQuantityDisplay();
    }

    public void OnClearPressed()
    {
        ResetQuantity();
    }

    public void OnConfirmPressed()
    {
        int qty = GetSelectedQuantity();
        if (qty <= 0 || currentCapsule == null) return;

        if (visionBatchManager == null || batchPickAndPlace == null)
        {
            Debug.LogError("[Catalogo] Assegna VisionBatchManager e BatchPickAndPlace nell'Inspector!");
            return;
        }

        if (batchPickAndPlace.IsBatchRunning || (batchPickAndPlace.robotProgram != null && batchPickAndPlace.robotProgram.IsRunning))
        {
            Debug.LogWarning("[Catalogo] Il robot sta già eseguendo un ciclo.");
            return;
        }

        string classToDetect = !string.IsNullOrWhiteSpace(currentCapsule.yoloClassName)
            ? currentCapsule.yoloClassName.Trim()
            : currentCapsule.capsuleName.Trim();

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

        HideDetails();
    }

    public int GetSelectedQuantity()
    {
        if (int.TryParse(currentQuantityString, out int result))
            return result;
        return 0;
    }

    private void ResetQuantity()
    {
        currentQuantityString = "";
        UpdateQuantityDisplay();
    }

    private void UpdateQuantityDisplay()
    {
        if (quantityDisplayText != null)
        {
            quantityDisplayText.text = string.IsNullOrEmpty(currentQuantityString) ? "0" : currentQuantityString;
        }
    }
}