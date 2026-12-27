using PEETA.ProtectionMachineGuards;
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
    public CapsuleData CurrentCapsule => currentCapsule;
    public float keypadVoiceDelay = 1.2f;
    private Coroutine keypadPrompt, pendingRobot;
    public bool IsPreparingRobotStart => isWaitingToStartRobot;
    private RobotMotionController Motion => batchPickAndPlace && batchPickAndPlace.robotProgram ? batchPickAndPlace.robotProgram.motion : null;
    public bool GuardLocked => !PEETACellController.ExternalStartPermitted || (Motion && (Motion.IsGuardPaused || Motion.IsEmergencyStopped));
    public bool CycleBusy => isWaitingToStartRobot || (batchPickAndPlace && (batchPickAndPlace.IsBatchRunning || (batchPickAndPlace.robotProgram && batchPickAndPlace.robotProgram.IsRunning))) || (Motion && Motion.HasActiveMove);
    private bool Locked => GuardLocked || CycleBusy || (peetaDirector && peetaDirector.IsLaunching);
    public bool CanStartSelectedOrder => !Locked && ValidOrder(GetSelectedQuantity());
    private bool ValidOrder(int qty) => qty >= 1 && qty <= 100 && currentCapsule != null && visionBatchManager && batchPickAndPlace && Motion;
    public bool TryStartSelectedOrder() => CanStartSelectedOrder && TryStartRobotFromVoiceOrUI(GetSelectedQuantity());
    private void CancelPrompt() { if (keypadPrompt != null) StopCoroutine(keypadPrompt); keypadPrompt = null; }
    public void CancelPendingRobotStart() { if (peetaDirector && peetaDirector.IsLaunching) peetaDirector.CancelRobotLaunch(); CancelPrompt(); if (pendingRobot != null) StopCoroutine(pendingRobot); pendingRobot = null; isWaitingToStartRobot = false; }
    private IEnumerator PromptQuantity()
    {
        yield return new WaitForSeconds(keypadVoiceDelay);
        while (peetaDirector != null && peetaDirector.IsSpeaking) yield return null;
        keypadPrompt = null;
        if (IsOpen() && !Locked && peetaDirector != null) peetaDirector.NotifyKeypadQuantity(GetSelectedQuantity());
    }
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
        if (data == null || Locked) return;
        CancelPrompt();
        currentCapsule = data;

        if (nameText != null) nameText.text = data.capsuleName;
        if (originalManufacturerText != null) originalManufacturerText.text = $"<color=#40E6FF>Original Manufacturer:</color>\n{data.originalManufacturer}";
        if (compatibleManufacturerText != null) compatibleManufacturerText.text = $"<color=#40E6FF>Compatible Manufacturer:</color>\n{data.compatibleManufacturer}";
        if (materialText != null) materialText.text = $"<color=#40E6FF>Material:</color> {data.material}";
        if (machinesText != null) machinesText.text = $"<color=#40E6FF>Compatible Machines:</color>\n{data.compatibleMachines}";
        if (productTypeText != null) productTypeText.text = $"<color=#40E6FF>Product Type:</color> {data.productType}";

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
        CancelPrompt();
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
        if (Locked) return;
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
        if (Locked) return;
        PlayClickSound();
        if (currentQuantityString.Length >= maxDigits) return;
        if (currentQuantityString == "0") currentQuantityString = "";

        if (!int.TryParse(currentQuantityString + digit, out int candidate) || candidate > 100) return;
        currentQuantityString += digit;
        UpdateQuantityDisplay();
        CancelPrompt();
        if (peetaDirector != null) { peetaDirector.NotifyKeypadClear(); keypadPrompt = StartCoroutine(PromptQuantity()); }
    }

    public void OnClearPressed()
    {
        if (Locked) return;
        PlayClickSound();
        CancelPrompt();
        ResetQuantity();
        if (peetaDirector != null) peetaDirector.NotifyKeypadClear();
    }

    public void OnConfirmPressed()
    {
        if (Locked) return;
        CancelPrompt();
        int qty = GetSelectedQuantity();
        if (qty <= 0 || qty > 100 || currentCapsule == null) return;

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
        if (Locked) return;
        CancelPrompt();
        currentQuantityString = qty.ToString();
        UpdateQuantityDisplay();
    }

    public void StartRobotFromVoiceOrUI(int qty) => TryStartRobotFromVoiceOrUI(qty);

    public bool TryStartRobotFromVoiceOrUI(int qty)
    {
        if (!ValidOrder(qty) || GuardLocked || CycleBusy || !isActiveAndEnabled) return false;
        CancelPrompt();
        currentQuantityString = qty.ToString();
        UpdateQuantityDisplay();
        isWaitingToStartRobot = true;
        pendingRobot = StartCoroutine(DelayedRobotRoutine(currentCapsule));
        return true;
    }

    private IEnumerator DelayedRobotRoutine(CapsuleData capsule)
    {
        try
        {
            yield return null;
            HideDetails();
            if (robotStartDelay > 0f) yield return Motion.GuardDelay(robotStartDelay);
            yield return Motion.WaitForGuardRelease();
            if (GuardLocked) yield break;
            string classToDetect = !string.IsNullOrWhiteSpace(capsule.yoloClassName)
                ? capsule.yoloClassName.Trim() : capsule.capsuleName.Trim();
            visionBatchManager.SelectAndScanCapsule(classToDetect);
            if (graspOrientationReference != null && visionBatchManager.batchTransform != null)
                for (int i = 0; i < visionBatchManager.batchTransform.childCount; i++)
                    visionBatchManager.batchTransform.GetChild(i).rotation = graspOrientationReference.rotation;
            batchPickAndPlace.quantityText = quantityDisplayText;
            if (!batchPickAndPlace.TryStartBatchPickAndPlace())
                Debug.LogWarning("[Catalogo] Batch non avviato: controlla quantità, target e riferimenti.");
        }
        finally { isWaitingToStartRobot = false; pendingRobot = null; }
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