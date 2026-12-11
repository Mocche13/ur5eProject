using System.Collections;
using UnityEngine;
using TMPro;

public class CapsuleCatalogUI : MonoBehaviour
{
    [Header("Riferimenti Carosello & PEETA")]
    public RadialCapsuleCarousel carousel;
    public PeetaDirector peetaDirector;

    [Header("Riferimenti Visione & Robot")]
    public VisionBatchManager visionBatchManager;
    public BatchPickAndPlace batchPickAndPlace;
    [Tooltip("Copia la rotazione di questo Transform sui target generati dalla visione.")]
    public Transform graspOrientationReference;

    [Header("Temporizzazione Avvio Robot")]
    public float robotStartDelay = 2.0f;

    [Header("Audio Click Tastierino")]
    public AudioSource uiAudioSource;
    public AudioClip selectClickClip;
    [Range(0f, 1f)]
    public float clickVolume = 0.25f;

    [Header("Pannello Dettagli")]
    public GameObject detailsPanel;
    public TextMeshProUGUI nameText;
    public TextMeshProUGUI originalManufacturerText;
    public TextMeshProUGUI compatibleManufacturerText;
    public TextMeshProUGUI materialText;
    public TextMeshProUGUI machinesText;
    public TextMeshProUGUI productTypeText;

    [Header("Posizionamento di fronte all'Utente")]
    public bool faceUserOnOpen = true;
    public float distanceInFrontOfUser = 1.20f;
    public float horizontalOffset = 0.22f;
    public float verticalOffset = 0.05f;
    [Tooltip("Compensa l'orientamento Blender -> Unity (-90 su X mette in piedi il pannello FBX).")]
    public Vector3 fbxRotationOffset = new Vector3(-90f, 0f, 0f);

    [Header("Tastierino Numerico Quantità")]
    public TextMeshProUGUI quantityDisplayText;
    public int maxDigits = 3;

    private CapsuleData currentCapsule;
    private string currentQuantityString = "";
    private bool isWaitingToStartRobot = false;

    void Start()
    {
        if (uiAudioSource == null)
        {
            uiAudioSource = GetComponent<AudioSource>();
            if (uiAudioSource == null) uiAudioSource = gameObject.AddComponent<AudioSource>();
            uiAudioSource.playOnAwake = false;
        }
        uiAudioSource.spatialBlend = 0f;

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
        if (faceUserOnOpen) PlaceInFrontOfUser();

        if (detailsPanel != null) detailsPanel.SetActive(true);
    }

    private void PlaceInFrontOfUser()
    {
        if (Camera.main == null) return;

        Transform cam = Camera.main.transform;
        Vector3 flatForward = cam.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
        flatForward.Normalize();

        Vector3 flatRight = Vector3.Cross(Vector3.up, flatForward).normalized;

        transform.position = cam.position
                           + flatForward * distanceInFrontOfUser
                           + flatRight * horizontalOffset
                           + Vector3.up * verticalOffset;

        transform.rotation = Quaternion.LookRotation(flatForward) * Quaternion.Euler(fbxRotationOffset);
    }

    public void HideDetails()
    {
        if (detailsPanel != null) detailsPanel.SetActive(false);
    }

    public bool IsOpen()
    {
        return detailsPanel != null && detailsPanel.activeSelf;
    }

    // --- BOTTONI TASTIERINO VR ---
    public void OnKeypadDigitPressed(string digit) => OnDigitPressed(digit);
    public void OnKeypadDigitPressed(int digit) => OnDigitPressed(digit.ToString());
    public void OnKeypadDigitPress(string digit) => OnDigitPressed(digit);
    public void OnKeypadDigitPress(int digit) => OnDigitPressed(digit.ToString());
    public void OnKeypadClearPressed() => OnClearPressed();
    public void OnKeypadConfirmPressed() => OnConfirmPressed();

    public void OnBackPressed()
    {
        PlayClickSound();
        if (carousel != null)
            carousel.ShowAllOrbiting();
        else
            HideDetails();

        if (peetaDirector != null)
            peetaDirector.NotifyBackToCarouselFromController();
    }

    public void OnBackButtonPressed() => OnBackPressed();
    public void ReturnToCarousel() => OnBackPressed();

    public void OnDigitPressed(string digit)
    {
        PlayClickSound();
        if (currentQuantityString.Length >= maxDigits) return;
        if (currentQuantityString == "0") currentQuantityString = "";

        currentQuantityString += digit;
        UpdateQuantityDisplay();
    }

    public void OnClearPressed()
    {
        PlayClickSound();
        ResetQuantity();
    }

    public void OnConfirmPressed()
    {
        int qty = GetSelectedQuantity();
        if (qty <= 0 || currentCapsule == null) return;

        PlayClickSound();

        if (peetaDirector != null)
        {
            peetaDirector.NotifyConfirmedFromController(qty);
        }
        else
        {
            StartRobotFromVoiceOrUI(qty);
        }
    }

    public void SetQuantityFromVoice(int qty)
    {
        currentQuantityString = qty.ToString();
        UpdateQuantityDisplay();
    }

    public void StartRobotFromVoiceOrUI(int qty)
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

        currentQuantityString = qty.ToString();
        UpdateQuantityDisplay();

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

    private void PlayClickSound()
    {
        if (uiAudioSource != null && selectClickClip != null)
        {
            uiAudioSource.PlayOneShot(selectClickClip, clickVolume);
        }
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