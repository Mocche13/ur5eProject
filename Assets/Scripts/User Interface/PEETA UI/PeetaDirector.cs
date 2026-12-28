using PEETA.ProtectionMachineGuards;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using Whisper;
using Whisper.Utils;

public class PeetaDirector : MonoBehaviour
{
    public enum PeetaState
    {
        Idle,
        BrowsingCarousel,
        InspectingOrAwaitingQuantity,
        AwaitingConfirmation
    }

    [Header("Riferimenti Scena (Catalogo & Giostra)")]
    public RadialCapsuleCarousel carousel;
    public CapsuleCatalogUI catalogUI;

    [Header("Whisper Settings")]
    public WhisperManager whisperManager;
    public MicrophoneRecord microphoneRecord;

    [Header("Audio Voice (PEETA) - Saluti & Flusso")]
    public AudioSource peetaVoiceSource;
    public AudioClip[] welcomeClips;
    public AudioClip[] goodbyeClips;
    public AudioClip clipShowAll;
    public AudioClip clipAskQuantity;
    public AudioClip clipConfirmPrefix;
    public AudioClip clipConfirmSuffix;
    public AudioClip clipSingleCapsuleSuffix;
    public AudioClip clipRetryQuantity;
    public AudioClip clipStartRobot;
    public AudioClip clipKeypadPrompt, clipSelectedPrefix, clipSelectedSingular, clipSelectedPlural;
    public bool IsSpeaking => isSpeaking;
    public bool IsLaunching { get; private set; }
    private bool DoorPaused => PEETACellController.Active && PEETACellController.Active.DoorHold;
    private bool OrderLocked => !PEETACellController.ExternalStartPermitted || (catalogUI && (catalogUI.GuardLocked || catalogUI.CycleBusy));
    public void CancelRobotLaunch()
    {
        if (!IsLaunching) return;
        IsLaunching = false;
        if (currentSpeechCoroutine != null) StopCoroutine(currentSpeechCoroutine);
        currentSpeechCoroutine = null;
        if (peetaVoiceSource) peetaVoiceSource.Stop();
        isSpeaking = false;
    }
    public void NotifyKeypadQuantity(int qty)
    {
        if (IsLaunching || OrderLocked || qty < 1 || qty > 100) return;
        RegisterInteraction(); selectedQuantity = qty;
        currentState = PeetaState.AwaitingConfirmation;
        if (clipKeypadPrompt != null) StartSpeech(SpeakClip(clipKeypadPrompt));
    }
    public void NotifyKeypadClear()
    {
        if (IsLaunching || OrderLocked) return;
        selectedQuantity = 0; currentState = PeetaState.InspectingOrAwaitingQuantity;
        RegisterInteraction();
    }

    [Header("Audio Voice (PEETA) - Risposte Extra & Diagnostica")]
    [Tooltip("Clip di avvio sistema (es. peeta_boot.wav). Se assegnata, ha la priorità all'avvio.")]
    public AudioClip clipBootOnline;
    [Tooltip("Clip quando la quantità confermata è 0 (es. peeta_zero_qty.wav)")]
    public AudioClip clipZeroQuantity;
    [Tooltip("Clip quando viene premuto il fungo di emergenza (es. peeta_estop.wav)")]
    public AudioClip clipEmergencyStop;
    [Tooltip("Clip di inattività dopo idleTimeoutSeconds (es. peeta_idle.wav)")]
    public AudioClip clipIdleComment;
    [Tooltip("Clip quando l'utente pronuncia 'Jarvis' (es. peeta_jarvis_reply.wav)")]
    public AudioClip clipJarvisReply;
    [Tooltip("Secondi di inattività prima della battuta idle (0 per disattivare)")]
    public float idleTimeoutSeconds = 30f;

    [Header("Audio Numeri (1 a 100)")]
    public AudioClip[] numberClips;

    [Serializable]
    public class CapsuleVoiceEntry
    {
        public string capsuleId;
        public string[] keywords;
        public AudioClip showClip;
    }

    [Header("Le 7 Capsule del Catalogo")]
    public List<CapsuleVoiceEntry> capsules = new List<CapsuleVoiceEntry>();

    [Header("Stato Attuale (Debug)")]
    public PeetaState currentState = PeetaState.Idle;
    private string selectedCapsuleId = "";
    private int selectedQuantity = 0;
    private bool isSpeaking = false;
    private Coroutine currentSpeechCoroutine;

    private float lastInteractionTime;
    private bool hasSpokenIdleThisCycle = false;

    private IEnumerator Start()
    {
        lastInteractionTime = Time.time;

        if (Microphone.devices.Length == 0)
        {
            Debug.LogError("[PEETA] Nessun microfono rilevato!");
            yield break;
        }

        if (!whisperManager.IsLoaded && !whisperManager.IsLoading)
            yield return whisperManager.InitModel();
        else
            yield return new WaitUntil(() => whisperManager.IsLoaded);

        microphoneRecord.OnRecordStop += OnAudioRecorded;
        microphoneRecord.StartRecord();

        currentState = PeetaState.BrowsingCarousel;
        RegisterInteraction();

        if (clipBootOnline != null)
        {
            StartSpeech(SpeakClip(clipBootOnline));
        }
        else if (welcomeClips != null && welcomeClips.Length > 0)
        {
            AudioClip randomWelcome = welcomeClips[UnityEngine.Random.Range(0, welcomeClips.Length)];
            StartSpeech(SpeakClip(randomWelcome));
        }
    }

    private void Update()
    {
        if (IsLaunching || OrderLocked || idleTimeoutSeconds <= 0f || isSpeaking || currentState == PeetaState.Idle || clipIdleComment == null)
            return;

        if (!hasSpokenIdleThisCycle && (Time.time - lastInteractionTime >= idleTimeoutSeconds))
        {
            hasSpokenIdleThisCycle = true;
            StartSpeech(SpeakClip(clipIdleComment));
        }
    }

    private void RegisterInteraction()
    {
        lastInteractionTime = Time.time;
        hasSpokenIdleThisCycle = false;
    }

    private async void OnAudioRecorded(AudioChunk recordedAudio)
    {
        if (isSpeaking)
        {
            microphoneRecord.StartRecord();
            return;
        }

        var result = await whisperManager.GetTextAsync(recordedAudio.Data, recordedAudio.Frequency, recordedAudio.Channels);
        if (result == null)
        {
            microphoneRecord.StartRecord();
            return;
        }

        string transcript = result.Result.ToLower().Trim();
        transcript = Regex.Replace(transcript, @"[^\w\s-]", "");

        Debug.Log($"[USER]: '{transcript}' (Stato: {currentState})");

        if (!string.IsNullOrEmpty(transcript))
        {
            RegisterInteraction();
            ProcessCommand(transcript);
        }

        microphoneRecord.StartRecord();
    }

    // --- METODI CHIAMATI DAL CONTROLLER VR / SCENA ---

    public void NotifyCapsuleSelectedFromController(string capsuleName)
    {
        if (IsLaunching || OrderLocked) return;
        RegisterInteraction();
        CapsuleVoiceEntry entry = FindEntryByCapsuleName(capsuleName);
        selectedCapsuleId = capsuleName;
        currentState = PeetaState.InspectingOrAwaitingQuantity;

        if (entry != null && entry.showClip != null)
        {
            StartSpeech(SpeakCapsuleThenAskQty(entry.showClip));
        }
        else if (clipAskQuantity != null)
        {
            StartSpeech(SpeakClip(clipAskQuantity));
        }
    }

    public void NotifyBackToCarouselFromController()
    {
        if (IsLaunching || OrderLocked) return;
        RegisterInteraction();
        currentState = PeetaState.BrowsingCarousel;
        if (clipShowAll != null)
            StartSpeech(SpeakClip(clipShowAll));
    }

    public void NotifyConfirmedFromController(int qty)
    {
        if (IsLaunching || OrderLocked) return;
        RegisterInteraction();
        if (qty <= 0 || qty > 100)
        {
            if (clipZeroQuantity != null)
                StartSpeech(SpeakClip(clipZeroQuantity));
            return;
        }

        selectedQuantity = qty;
        StartRobotProcess();
    }

    // Collega questo metodo all'evento di pressione del fungo rosso di emergenza
    public void NotifyEmergencyStopTriggered()
    {
        CancelRobotLaunch();
        selectedQuantity = 0;
        currentState = PeetaState.InspectingOrAwaitingQuantity;
        if (catalogUI != null) catalogUI.CancelPendingRobotStart();
        RegisterInteraction();
        if (clipEmergencyStop != null)
            StartSpeech(SpeakClip(clipEmergencyStop));
        else { if (currentSpeechCoroutine != null) StopCoroutine(currentSpeechCoroutine); peetaVoiceSource.Stop(); isSpeaking = false; }
    }

    private CapsuleVoiceEntry FindEntryByCapsuleName(string capsuleName)
    {
        if (string.IsNullOrWhiteSpace(capsuleName)) return null;
        string target = capsuleName.ToLower().Trim();

        foreach (var cap in capsules)
        {
            if (string.IsNullOrWhiteSpace(cap.capsuleId)) continue;
            if (cap.capsuleId.ToLower().Trim() == target)
                return cap;
        }
        return null;
    }

    // --- COMANDI VOCALI ---

    public void ProcessCommand(string text)
    {
        if (IsLaunching || OrderLocked) return;
        if (text.Contains("jarvis"))
        {
            if (clipJarvisReply != null)
                StartSpeech(SpeakClip(clipJarvisReply));
            return;
        }

        bool calledPeeta = text.Contains("peeta") || text.Contains("peter") || text.Contains("pita") || text.Contains("pizza") || text.Contains("peta");

        if (text.Contains("goodbye") || text.Contains("bye") || (calledPeeta && (text.Contains("sleep") || text.Contains("standby") || text.Contains("stop"))))
        {
            GoToStandby();
            return;
        }

        CapsuleVoiceEntry matchedCapsule = MatchCapsule(text);
        int extractedQty = ExtractNumber1To100(text);

        // One-Shot: Capsula + Numero insieme
        if (matchedCapsule != null && extractedQty >= 1 && extractedQty <= 100 && extractedQty <= numberClips.Length)
        {
            SelectCapsuleAndQuantityTogether(matchedCapsule, extractedQty);
            return;
        }

        // Selezione o cambio diretto di una capsula
        if (matchedCapsule != null)
        {
            FocusSingleCapsule(matchedCapsule);
            return;
        }

        // Ritorno alla giostra
        if (text.Contains("all") || text.Contains("back") || text.Contains("change capsule") || text.Contains("other capsule") ||
           ((calledPeeta || currentState == PeetaState.Idle) && (text.Contains("show") || text.Contains("capsules") || text.Contains("capsule"))))
        {
            OpenAllCapsules();
            return;
        }

        switch (currentState)
        {
            case PeetaState.Idle:
                if (calledPeeta && welcomeClips != null && welcomeClips.Length > 0)
                {
                    StartSpeech(SpeakClip(welcomeClips[UnityEngine.Random.Range(0, welcomeClips.Length)]));
                }
                break;

            case PeetaState.InspectingOrAwaitingQuantity:
                if (Regex.IsMatch(text, @"\b(0|zero)\b") && clipZeroQuantity != null)
                {
                    StartSpeech(SpeakClip(clipZeroQuantity));
                }
                else if (extractedQty >= 1 && extractedQty <= 100 && extractedQty <= numberClips.Length)
                {
                    selectedQuantity = extractedQty;
                    currentState = PeetaState.AwaitingConfirmation;

                    if (catalogUI != null)
                        catalogUI.SetQuantityFromVoice(extractedQty);

                    StartSpeech(SpeakConfirmation(extractedQty));
                }
                else if (text.Contains("want") || text.Contains("this") || text.Contains("select") || text.Contains("choose"))
                {
                    StartSpeech(SpeakClip(clipAskQuantity));
                }
                break;

            case PeetaState.AwaitingConfirmation:
                if (text.Contains("yes") || text.Contains("yeah") || text.Contains("sure") || text.Contains("ok") ||
                    text.Contains("start") || text.Contains("confirm") || text.Contains("proceed") || text.Contains("go") || text.Contains("do it"))
                {
                    StartRobotProcess();
                }
                else if (text.Contains("no") || text.Contains("cancel") || text.Contains("wrong") || text.Contains("change"))
                {
                    currentState = PeetaState.InspectingOrAwaitingQuantity;
                    if (catalogUI != null) catalogUI.SetQuantityFromVoice(0);
                    StartSpeech(SpeakClip(clipRetryQuantity));
                }
                else if (extractedQty >= 1 && extractedQty <= 100 && extractedQty <= numberClips.Length)
                {
                    selectedQuantity = extractedQty;
                    if (catalogUI != null) catalogUI.SetQuantityFromVoice(extractedQty);
                    StartSpeech(SpeakConfirmation(extractedQty));
                }
                break;
        }
    }

    private CapsuleVoiceEntry MatchCapsule(string text)
    {
        CapsuleVoiceEntry bestMatch = null;
        int longestKeywordLength = 0;

        foreach (var cap in capsules)
        {
            if (cap.keywords == null) continue;

            foreach (var kw in cap.keywords)
            {
                if (string.IsNullOrWhiteSpace(kw)) continue;
                string cleanKw = kw.ToLower().Trim();

                if (text.Contains(cleanKw) && cleanKw.Length > longestKeywordLength)
                {
                    bestMatch = cap;
                    longestKeywordLength = cleanKw.Length;
                }
            }
        }
        return bestMatch;
    }

    // --- AZIONI ---

    private void OpenAllCapsules()
    {
        currentState = PeetaState.BrowsingCarousel;
        StartSpeech(SpeakClip(clipShowAll));

        if (carousel != null)
            carousel.ShowAllOrbiting();
    }

    private void FocusSingleCapsule(CapsuleVoiceEntry capsule)
    {
        selectedCapsuleId = capsule.capsuleId;
        currentState = PeetaState.InspectingOrAwaitingQuantity;
        StartSpeech(SpeakCapsuleThenAskQty(capsule.showClip));

        if (carousel != null)
            carousel.FocusCapsuleByName(capsule.capsuleId);
    }

    private void SelectCapsuleAndQuantityTogether(CapsuleVoiceEntry capsule, int qty)
    {
        selectedCapsuleId = capsule.capsuleId;
        selectedQuantity = qty;
        currentState = PeetaState.AwaitingConfirmation;

        if (carousel != null)
            carousel.FocusCapsuleByName(capsule.capsuleId);

        if (catalogUI != null)
            catalogUI.SetQuantityFromVoice(qty);

        StartSpeech(SpeakConfirmation(qty));
    }

    private void StartRobotProcess()
    {
        if (IsLaunching || OrderLocked || selectedQuantity < 1 || selectedQuantity > 100 || catalogUI == null || !catalogUI.CanStartSelectedOrder) return;
        IsLaunching = true;
        StartSpeech(SpeakLaunch(selectedQuantity));
    }

    private IEnumerator SpeakLaunch(int qty)
    {
        isSpeaking = true;
        AudioClip number = numberClips != null && qty <= numberClips.Length ? numberClips[qty - 1] : null;
        foreach (AudioClip clip in new AudioClip[] { clipSelectedPrefix, number, qty == 1 ? clipSelectedSingular : clipSelectedPlural, clipStartRobot })
        {
            while (IsLaunching && DoorPaused) yield return null;
            if (!IsLaunching) yield break;
            if (!clip || !peetaVoiceSource) continue;
            peetaVoiceSource.clip = clip;
            peetaVoiceSource.Play();
            float elapsed = 0f;
            while (elapsed < clip.length + 0.1f && IsLaunching)
            {
                if (DoorPaused)
                {
                    peetaVoiceSource.Pause();
                    while (IsLaunching && DoorPaused) yield return null;
                    if (!IsLaunching) yield break;
                    peetaVoiceSource.UnPause();
                }
                yield return null;
                if (!DoorPaused) elapsed += Time.deltaTime;
            }
        }
        while (IsLaunching && DoorPaused) yield return null;
        if (!IsLaunching) yield break;
        if (!OrderLocked && catalogUI) catalogUI.TryStartRobotFromVoiceOrUI(qty);
        if (carousel != null) carousel.ShowAllOrbiting();
        currentState = PeetaState.BrowsingCarousel;
        IsLaunching = false; isSpeaking = false; RegisterInteraction();
    }

    private void GoToStandby()
    {
        currentState = PeetaState.Idle;
        if (goodbyeClips != null && goodbyeClips.Length > 0)
        {
            AudioClip randomBye = goodbyeClips[UnityEngine.Random.Range(0, goodbyeClips.Length)];
            StartSpeech(SpeakClip(randomBye));
        }

        if (carousel != null)
            carousel.HideCarousel();
    }

    // --- GESTIONE AUDIO ---

    private void StartSpeech(IEnumerator routine)
    {
        if (currentSpeechCoroutine != null)
            StopCoroutine(currentSpeechCoroutine);

        peetaVoiceSource.Stop();
        currentSpeechCoroutine = StartCoroutine(routine);
    }

    private IEnumerator SpeakClip(AudioClip clip)
    {
        if (clip == null) { isSpeaking = false; yield break; }
        isSpeaking = true;
        peetaVoiceSource.clip = clip;
        peetaVoiceSource.Play();
        yield return new WaitForSeconds(clip.length + 0.1f);
        isSpeaking = false;
        RegisterInteraction();
    }

    private IEnumerator SpeakCapsuleThenAskQty(AudioClip capsuleClip)
    {
        isSpeaking = true;

        if (capsuleClip != null)
        {
            peetaVoiceSource.clip = capsuleClip;
            peetaVoiceSource.Play();
            yield return new WaitForSeconds(capsuleClip.length + 0.1f);
        }

        if (clipAskQuantity != null)
        {
            peetaVoiceSource.clip = clipAskQuantity;
            peetaVoiceSource.Play();
            yield return new WaitForSeconds(clipAskQuantity.length + 0.1f);
        }

        isSpeaking = false;
        RegisterInteraction();
    }

    private IEnumerator SpeakConfirmation(int number)
    {
        isSpeaking = true;

        if (clipConfirmPrefix != null)
        {
            peetaVoiceSource.clip = clipConfirmPrefix;
            peetaVoiceSource.Play();
            yield return new WaitForSeconds(clipConfirmPrefix.length);
        }

        AudioClip numClip = numberClips[number - 1];
        if (numClip != null)
        {
            peetaVoiceSource.clip = numClip;
            peetaVoiceSource.Play();
            yield return new WaitForSeconds(numClip.length);
        }

        AudioClip suffix = (number == 1 && clipSingleCapsuleSuffix != null) ? clipSingleCapsuleSuffix : clipConfirmSuffix;
        if (suffix != null)
        {
            peetaVoiceSource.clip = suffix;
            peetaVoiceSource.Play();
            yield return new WaitForSeconds(suffix.length + 0.1f);
        }

        isSpeaking = false;
        RegisterInteraction();
    }

    private int ExtractNumber1To100(string text)
    {
        Match match = Regex.Match(text, @"\b([1-9][0-9]?|100)\b");
        if (match.Success && int.TryParse(match.Value, out int parsed))
            return parsed;

        string clean = text.Replace("-", " ");
        if (clean.Contains("hundred")) return 100;

        Dictionary<string, int> units = new Dictionary<string, int>
        {
            {"one", 1}, {"two", 2}, {"three", 3}, {"four", 4}, {"five", 5},
            {"six", 6}, {"seven", 7}, {"eight", 8}, {"nine", 9}, {"ten", 10},
            {"eleven", 11}, {"twelve", 12}, {"thirteen", 13}, {"fourteen", 14}, {"fifteen", 15},
            {"sixteen", 16}, {"seventeen", 17}, {"eighteen", 18}, {"nineteen", 19}
        };

        Dictionary<string, int> tens = new Dictionary<string, int>
        {
            {"twenty", 20}, {"thirty", 30}, {"forty", 40}, {"fifty", 50},
            {"sixty", 60}, {"seventy", 70}, {"eighty", 80}, {"ninety", 90}
        };

        int total = 0;
        bool found = false;

        foreach (var t in tens)
        {
            if (Regex.IsMatch(clean, $@"\b{t.Key}\b"))
            {
                total += t.Value;
                found = true;
                break;
            }
        }

        foreach (var u in units)
        {
            if (Regex.IsMatch(clean, $@"\b{u.Key}\b"))
            {
                total += u.Value;
                found = true;
                break;
            }
        }

        return found && total >= 1 && total <= 100 ? total : -1;
    }
}