using System.Collections;
using System.Diagnostics;
using UnityEngine;
using TMPro;
using Debug = UnityEngine.Debug;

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
    [Tooltip("Secondi di attesa dopo la conferma/voce prima che parta il robot")]
    public float robotStartDelay = 5.0f;

    [Header("Audio UI & Sintesi Vocale")]
    public AudioSource uiAudioSource;
    [Tooltip("Suono del click quando selezioni una capsula o premi un tasto")]
    public AudioClip selectClickClip;
    [Range(0f, 1f)]
    public float clickVolume = 0.2f;
    [Range(0f, 1f)]
    public float voiceVolume = 1.0f;
    [Tooltip("Se attivo, genera automaticamente la voce inglese per 'You selected X capsules' su Windows")]
    public bool useAutoVoiceForQuantity = true;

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
    private Coroutine voiceCoroutine;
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
        AlignBehindSelectedCapsule();

        if (detailsPanel != null) detailsPanel.SetActive(true);

        if (voiceCoroutine != null) StopCoroutine(voiceCoroutine);
        voiceCoroutine = StartCoroutine(PlaySelectThenVoiceRoutine(data.selectionVoiceClip));
    }

    private IEnumerator PlaySelectThenVoiceRoutine(AudioClip voiceClip)
    {
        if (uiAudioSource != null)
        {
            uiAudioSource.Stop();

            if (selectClickClip != null)
            {
                uiAudioSource.PlayOneShot(selectClickClip, clickVolume);
                yield return new WaitForSeconds(selectClickClip.length);
            }

            if (voiceClip != null)
            {
                uiAudioSource.volume = voiceVolume;
                uiAudioSource.clip = voiceClip;
                uiAudioSource.Play();
            }
        }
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

    // --- Nomi e overload compatibili con tutti i bottoni ---
    public void OnKeypadDigitPressed(string digit) => OnDigitPressed(digit);
    public void OnKeypadDigitPressed(int digit) => OnDigitPressed(digit.ToString());
    public void OnKeypadDigitPress(string digit) => OnDigitPressed(digit);
    public void OnKeypadDigitPress(int digit) => OnDigitPressed(digit.ToString());
    public void OnKeypadClearPressed() => OnClearPressed();
    public void OnKeypadConfirmPressed() => OnConfirmPressed();
    public void OnBackPressed() => HideDetails();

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

        StartCoroutine(ConfirmVoiceAndDelayedRobotRoutine(currentCapsule, qty));
    }

    private IEnumerator ConfirmVoiceAndDelayedRobotRoutine(CapsuleData capsule, int qty)
    {
        isWaitingToStartRobot = true;
        HideDetails();

        // 1. Suono click conferma (con volume attenuato)
        if (uiAudioSource != null && selectClickClip != null)
        {
            uiAudioSource.PlayOneShot(selectClickClip, clickVolume);
            yield return new WaitForSeconds(selectClickClip.length);
        }

        // 2. Voce automatica in inglese: "You selected Y capsules"
        if (useAutoVoiceForQuantity)
        {
            string unit = (qty == 1) ? "capsule" : "capsules";
            string sentence = $"You selected {qty} {unit}.";
            SpeakEnglishWindowsTTS(sentence);
        }

        // 3. Attesa del delay configurabile prima di avviare il robot
        if (robotStartDelay > 0f)
        {
            Debug.Log($"[Catalogo] Avvio robot tra {robotStartDelay} secondi...");
            yield return new WaitForSeconds(robotStartDelay);
        }

        // 4. Scansione visione e avvio ciclo Pick & Place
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

    private void SpeakEnglishWindowsTTS(string text)
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        try
        {
            string escapedText = text.Replace("'", "''");
            int ttsVolume = Mathf.RoundToInt(Mathf.Clamp01(voiceVolume) * 100f);
            string psCommand =
                "Add-Type -AssemblyName System.Speech; " +
                "$s = New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
                $"$s.Volume = {ttsVolume}; " +
                "$enVoice = $s.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Culture.Name -like 'en-*' } | Select-Object -First 1; " +
                "if ($enVoice) { $s.SelectVoice($enVoice.VoiceInfo.Name) }; " +
                $"$s.Speak('{escapedText}');";

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -WindowStyle Hidden -Command \"{psCommand}\"",
                CreateNoWindow = true,
                UseShellExecute = false
            };
            Process.Start(psi);
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"[Catalogo TTS] Impossibile avviare la voce automatica: {ex.Message}");
        }
#else
        Debug.Log($"[Catalogo TTS] Voce non supportata su questa piattaforma: {text}");
#endif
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