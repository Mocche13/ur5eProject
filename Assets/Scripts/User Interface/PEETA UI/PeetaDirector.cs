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
        InspectingCapsule,
        AwaitingQuantity,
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

    [Header("Audio Numeri (1 a 100)")]
    public AudioClip[] numberClips;

    [Serializable]
    public class CapsuleVoiceEntry
    {
        public string capsuleId;      // Deve combaciare col capsuleName in CapsuleData!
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

    private IEnumerator Start()
    {
        Debug.Log("[PEETA DEBUG] 1. Avvio PeetaDirector...");

        if (Microphone.devices.Length == 0)
        {
            Debug.LogError("[PEETA DEBUG] NESSUN MICROFONO RILEVATO DA UNITY!");
            yield break;
        }
        Debug.Log($"[PEETA DEBUG] 2. Microfoni trovati: {string.Join(", ", Microphone.devices)}");

        if (!whisperManager.IsLoaded && !whisperManager.IsLoading)
        {
            Debug.Log("[PEETA DEBUG] 3. Caricamento modello Whisper...");
            yield return whisperManager.InitModel();
        }
        else
        {
            yield return new WaitUntil(() => whisperManager.IsLoaded);
        }

        Debug.Log("[PEETA DEBUG] 4. Modello Whisper caricato!");

        microphoneRecord.OnRecordStop += OnAudioRecorded;
        microphoneRecord.OnVadChanged += OnVadStatusChanged;
        microphoneRecord.StartRecord();

        Debug.Log("[PEETA DEBUG] 5. Registrazione microfono avviata! Parla ora.");

        if (welcomeClips != null && welcomeClips.Length > 0)
        {
            AudioClip randomWelcome = welcomeClips[UnityEngine.Random.Range(0, welcomeClips.Length)];
            StartCoroutine(SpeakClip(randomWelcome));
        }
    }

    private void Update()
    {
        // --- TASTI DI EMERGENZA PER TESTARE SENZA VOCE ---
        if (Input.GetKeyDown(KeyCode.Alpha1)) ProcessCommand("hey peeta show me all the capsules");
        if (Input.GetKeyDown(KeyCode.Alpha2)) ProcessCommand("show me nespresso original");
        if (Input.GetKeyDown(KeyCode.Alpha3)) ProcessCommand("i want this capsule");
        if (Input.GetKeyDown(KeyCode.Alpha4)) ProcessCommand("five");
        if (Input.GetKeyDown(KeyCode.Alpha5)) ProcessCommand("yes start the robot process");
    }

    private void OnVadStatusChanged(bool isSpeechDetected)
    {
        Debug.Log($"[PEETA VAD] Voce rilevata dal microfono: {isSpeechDetected}");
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

        Debug.Log($"[USER TRASCRITTO]: '{transcript}' (Stato attuale: {currentState})");

        if (!string.IsNullOrEmpty(transcript))
        {
            ProcessCommand(transcript);
        }

        microphoneRecord.StartRecord();
    }

    public void ProcessCommand(string text)
    {
        bool calledPeeta = text.Contains("peeta") || text.Contains("peter") || text.Contains("pita") || text.Contains("pizza") || text.Contains("peta");

        // 1. Comando di chiusura / standby
        if (text.Contains("goodbye") || text.Contains("bye") || (calledPeeta && (text.Contains("sleep") || text.Contains("standby") || text.Contains("stop"))))
        {
            GoToStandby();
            return;
        }

        // 2. Controlla subito se l'utente ha nominato una delle 7 capsule specifiche
        CapsuleVoiceEntry matchedCapsule = MatchCapsule(text);

        // 3. Comando per mostrare TUTTE le capsule in giostra
        // Scatta solo se dici "all" oppure chiedi di mostrare le capsule SENZA nominare una capsula specifica
        if (matchedCapsule == null && (text.Contains("all") || ((calledPeeta || currentState == PeetaState.Idle) && (text.Contains("show") || text.Contains("capsules") || text.Contains("capsule")))))
        {
            OpenAllCapsules();
            return;
        }

        switch (currentState)
        {
            case PeetaState.Idle:
                if (matchedCapsule != null)
                {
                    FocusSingleCapsule(matchedCapsule);
                }
                else if (calledPeeta && welcomeClips != null && welcomeClips.Length > 0)
                {
                    StartCoroutine(SpeakClip(welcomeClips[UnityEngine.Random.Range(0, welcomeClips.Length)]));
                }
                break;

            case PeetaState.BrowsingCarousel:
                if (matchedCapsule != null)
                {
                    FocusSingleCapsule(matchedCapsule);
                }
                break;

            case PeetaState.InspectingCapsule:
                if (matchedCapsule != null)
                {
                    FocusSingleCapsule(matchedCapsule);
                    return;
                }

                if (text.Contains("want") || text.Contains("this") || text.Contains("select") || text.Contains("choose") || text.Contains("take") || text.Contains("ok") || text.Contains("yes"))
                {
                    currentState = PeetaState.AwaitingQuantity;
                    StartCoroutine(SpeakClip(clipAskQuantity));
                }
                break;

            case PeetaState.AwaitingQuantity:
                int qty = ExtractNumber1To100(text);
                if (qty >= 1 && qty <= 100 && qty <= numberClips.Length)
                {
                    selectedQuantity = qty;
                    currentState = PeetaState.AwaitingConfirmation;
                    StartCoroutine(SpeakConfirmation(qty));
                }
                break;

            case PeetaState.AwaitingConfirmation:
                if (text.Contains("yes") || text.Contains("start") || text.Contains("confirm") || text.Contains("proceed") || text.Contains("go"))
                {
                    StartRobotProcess();
                }
                else if (text.Contains("no") || text.Contains("cancel") || text.Contains("wrong") || text.Contains("change"))
                {
                    currentState = PeetaState.AwaitingQuantity;
                    StartCoroutine(SpeakClip(clipRetryQuantity));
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

    // --- AZIONI SU GIOSTRA, CATALOGO E ROBOT ---

    private void OpenAllCapsules()
    {
        currentState = PeetaState.BrowsingCarousel;
        StartCoroutine(SpeakClip(clipShowAll));

        if (carousel != null)
            carousel.ShowAllOrbiting();
    }

    private void FocusSingleCapsule(CapsuleVoiceEntry capsule)
    {
        selectedCapsuleId = capsule.capsuleId;
        currentState = PeetaState.InspectingCapsule;
        StartCoroutine(SpeakClip(capsule.showClip));

        if (carousel != null)
            carousel.FocusCapsuleByName(capsule.capsuleId);
    }

    private void StartRobotProcess()
    {
        currentState = PeetaState.Idle;
        StartCoroutine(SpeakClip(clipStartRobot));

        if (catalogUI != null)
            catalogUI.StartRobotFromVoice(selectedQuantity);

        if (carousel != null)
            carousel.HideCarousel();
    }

    private void GoToStandby()
    {
        currentState = PeetaState.Idle;
        if (goodbyeClips != null && goodbyeClips.Length > 0)
        {
            AudioClip randomBye = goodbyeClips[UnityEngine.Random.Range(0, goodbyeClips.Length)];
            StartCoroutine(SpeakClip(randomBye));
        }

        if (carousel != null)
            carousel.HideCarousel();
    }

    // --- GESTIONE AUDIO ---

    private IEnumerator SpeakClip(AudioClip clip)
    {
        if (clip == null) yield break;
        isSpeaking = true;
        peetaVoiceSource.clip = clip;
        peetaVoiceSource.Play();
        yield return new WaitForSeconds(clip.length + 0.15f);
        isSpeaking = false;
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
            yield return new WaitForSeconds(suffix.length + 0.15f);
        }

        isSpeaking = false;
    }

    // --- PARSER NUMERI DA 1 A 100 ---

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