using System;
using System.Collections.Generic;
using UnityEngine;
using TMPro; // Libreria TextMeshPro per aggiornare il testo nella UI

/// <summary>
/// Gestisce il controllo qualità sul tavolo finale tramite la seconda telecamera (InspectionCamera).
/// Verifica sia ogni singolo rilascio sia l'esito finale (numero e tipo di capsule consegnate)
/// e aggiorna automaticamente il messaggio e il colore nella UI.
/// </summary>
public class DropZoneInspector : MonoBehaviour
{
    // =========================================================================
    // 1. RIFERIMENTI AI SISTEMI ESISTENTI
    // =========================================================================
    [Header("1. Riferimenti Sistemi")]
    [Tooltip("Trascina qui InspectionVisionSystem (lo script CapsuleVisionDetector della seconda camera)")]
    public CapsuleVisionDetector inspectionDetector;

    [Tooltip("Trascina qui VisionSystem (lo script VisionBatchManager per sapere quale classe ha scelto l'utente)")]
    public VisionBatchManager visionBatchManager;

    [Tooltip("Trascina qui l'oggetto 'batch' (usato come fallback per il numero di capsule attese)")]
    public Transform batchTransform;

    [Tooltip("Trascina qui il tavolo di arrivo (deve avere un Collider): ignora tutto ciò che è fuori dal tavolo")]
    public Collider dropTableCollider;

    // =========================================================================
    // 2. FEEDBACK UI (MESSAGGIO PER L'UTENTE)
    // =========================================================================
    [Header("2. Feedback UI (Messaggio Utente)")]
    [Tooltip("Trascina qui il TextMeshPro della UI dove mostrare lo stato e il risultato finale")]
    public TMP_Text statusTextUI;

    [Tooltip("Colore del testo mentre l'operazione è in corso")]
    public Color neutralColor = Color.white;

    [Tooltip("Colore del testo in caso di successo")]
    public Color successColor = Color.green;

    [Tooltip("Colore del testo in caso di consegna parziale (scorte insufficienti sul tavolo)")]
    public Color warningColor = new Color(1f, 0.75f, 0f); // Giallo-arancione

    [Tooltip("Colore del testo in caso di errore")]
    public Color errorColor = Color.red;

    // =========================================================================
    // 3. STATO CORRENTE E RISULTATO (SOLO LETTURA)
    // =========================================================================
    [Header("3. Stato Sessione e Risultato (Solo Lettura)")]
    [Tooltip("Classe di capsula selezionata dall'utente per questo ciclo")]
    public string targetClassName = "";

    [Tooltip("Numero totale di capsule disponibili trovate sul tavolo iniziale da consegnare")]
    public int expectedTotalToDeliver = 0;

    [Tooltip("Numero totale di capsule richieste dall'utente nella UI")]
    public int requestedByUser = 0;

    [Tooltip("Numero di capsule corrette nuove rilevate finora sul tavolo finale")]
    public int deliveredCorrectSoFar = 0;

    [Tooltip("Contatore dei tentativi di rilascio verificati")]
    public int attemptCounter = 0;

    [Tooltip("Esito finale dell'ultimo ciclo (true = tutte le disponibili consegnate senza errori, false = errore)")]
    public bool lastFinalSuccess = false;

    [Tooltip("Messaggio leggibile con l'ultimo esito")]
    [TextArea(2, 4)]
    public string lastStatusMessage = "";

    // Telemetria di sola lettura per il VR HUD. Nessun comando al robot.
    public enum QualityState { Idle, InProgress, StockShortage, SinglePassed, WrongCapsule,
        MissingCapsule, Complete, Partial, Failed, Unavailable }
    public QualityState LastQualityState { get; private set; } = QualityState.Idle;
    public bool SessionActive { get; private set; }
    public int PassedAttempts { get; private set; }
    public int FailedAttempts { get; private set; }
    public int VerifiedAttempts => PassedAttempts + FailedAttempts;
    public int UnavailableScans { get; private set; }
    public int WrongCapsulesOnTable { get; private set; }
    public string LastWrongDetails { get; private set; } = "";

    private bool attemptBaselineUncertain;

    private void ResetTelemetry()
    {
        LastQualityState = QualityState.Idle;
        SessionActive = false;
        attemptBaselineUncertain = false;
        PassedAttempts = FailedAttempts = UnavailableScans = WrongCapsulesOnTable = 0;
        LastWrongDetails = "";
        targetClassName = "";
        expectedTotalToDeliver = requestedByUser = deliveredCorrectSoFar = attemptCounter = 0;
        previousNewCorrect = previousNewWrong = 0;
        lastFinalSuccess = false;
        initialCountsByClass.Clear();
    }

    private bool ReportUnavailable(string message)
    {
        UnavailableScans++;
        LastQualityState = QualityState.Unavailable;
        lastFinalSuccess = false;
        UpdateStatusUI(message, errorColor);
        Debug.LogError("[DropInspector] " + message, this);
        return false;
    }

    // Do not mistake a failed or null camera scan for a successful scan with no capsules.
    private bool TryCaptureCounts(out Dictionary<string,int> counts)
    {
        counts = null;
        if (inspectionDetector == null) return ReportUnavailable("Controllo qualità non disponibile: inspectionDetector mancante.");
        try
        {
            List<DetectedCapsule> detections = inspectionDetector.DetectCapsules();
            if (detections == null) return ReportUnavailable("Controllo qualità non disponibile: nessuna risposta del detector.");
            counts = CountByClass(detections);
            return true;
        }
        catch (Exception ex)
        {
            return ReportUnavailable("Controllo qualità non disponibile: " + ex.Message);
        }
    }

    // Conteggio iniziale sul tavolo finale PRIMA che il robot parta (per gestire cicli multipli)
    private Dictionary<string, int> initialCountsByClass = new Dictionary<string, int>();

    // Conteggi salvati al passo precedente (per capire cos'è cambiato in ogni singolo tentativo)
    private int previousNewCorrect = 0;
    private int previousNewWrong = 0;

    /// <summary>
    /// 1) DA CHIAMARE ALL'AVVIO DEL ROBOT (prima che inizi a spostare le capsule).
    /// Memorizza la classe scelta, quante capsule sono disponibili, quante ne vuole l'utente e la baseline del tavolo finale.
    /// </summary>
    public void StartInspectionSession(int expectedCountOverride = -1, int userRequestedCount = -1)
    {
        ResetTelemetry();
        if (inspectionDetector == null || visionBatchManager == null || batchTransform == null)
        {
            ReportUnavailable("Controllo qualità non disponibile: riferimenti mancanti.");
            return;
        }

        // Legge classe scelta, capsule disponibili da spostare e quantità richiesta dall'utente
        targetClassName = visionBatchManager.selectedCapsuleClass;
        expectedTotalToDeliver = (expectedCountOverride >= 0) ? expectedCountOverride : batchTransform.childCount;
        requestedByUser = (userRequestedCount >= 0) ? userRequestedCount : expectedTotalToDeliver;

        // Azzera i contatori della sessione
        deliveredCorrectSoFar = 0;
        attemptCounter = 0;
        previousNewCorrect = 0;
        previousNewWrong = 0;
        lastFinalSuccess = false;

        // Fotografa cosa c'è GIÀ sul tavolo finale prima di iniziare (baseline)
        if (string.IsNullOrWhiteSpace(targetClassName))
        {
            ReportUnavailable("Controllo qualità non disponibile: classe target non selezionata.");
            return;
        }
        if (!TryCaptureCounts(out initialCountsByClass))
        {
            initialCountsByClass = new Dictionary<string,int>();
            return;
        }
        SessionActive = true;
        LastQualityState = expectedTotalToDeliver < requestedByUser ? QualityState.StockShortage : QualityState.InProgress;

        if (expectedTotalToDeliver < requestedByUser)
        {
            string msg = $"In corso: richieste {requestedByUser} '{targetClassName}', ma trovate solo {expectedTotalToDeliver} sul tavolo.";
            UpdateStatusUI(msg, warningColor);
            Debug.LogWarning($"[DropInspector] ⚠️ {msg}");
        }
        else
        {
            string msg = $"In corso: raccolta di {expectedTotalToDeliver} capsule '{targetClassName}'...";
            UpdateStatusUI(msg, neutralColor);
            Debug.Log($"[DropInspector] {msg}");
        }
    }

    /// <summary>
    /// 2) DA CHIAMARE DOPO OGNI SINGOLO RILASCIO (quando il braccio si è spostato fuori dalla camera).
    /// Controlla se l'ultimo tentativo di presa/rilascio è andato a buon fine.
    /// </summary>
    public bool VerifySingleDrop()
    {
        if (!SessionActive)
            return ReportUnavailable("Controllo qualità non disponibile: baseline non acquisita.");

        attemptCounter++;

        // Scansiona il tavolo finale adesso (una sola scansione).
        if (!TryCaptureCounts(out var currentCounts))
        {
            attemptBaselineUncertain = true;
            return false;
        }

        // Calcola quante nuove capsule GIUSTE e quante nuove capsule SBAGLIATE ci sono rispetto all'inizio
        int totalNewCorrect = GetNewCountForClass(currentCounts, targetClassName);
        int totalNewWrong = GetTotalNewWrongCapsules(currentCounts, out string wrongDetails);

        // Calcola la differenza rispetto al tentativo precedente
        int deltaCorrect = totalNewCorrect - previousNewCorrect;
        int deltaWrong = totalNewWrong - previousNewWrong;

        // Aggiorna lo stato salvato per il prossimo tentativo
        deliveredCorrectSoFar = totalNewCorrect;
        WrongCapsulesOnTable = totalNewWrong;
        LastWrongDetails = wrongDetails;
        previousNewCorrect = totalNewCorrect;
        previousNewWrong = totalNewWrong;

        // Se una scansione precedente era indisponibile, il delta può comprendere più
        // rilasci. Aggiorna i totali reali, ma non attribuire un esito inventato al singolo.
        if (attemptBaselineUncertain)
        {
            attemptBaselineUncertain = false;
            return ReportUnavailable("Verifica del singolo rilascio non conclusiva dopo una scansione mancante. Totali aggiornati.");
        }

        // Valuta l'esito di questo singolo tentativo
        if (deltaCorrect >= 1 && deltaWrong == 0)
        {
            PassedAttempts++;
            LastQualityState = QualityState.SinglePassed;
            string msg = $"Tentativo #{attemptCounter} riuscito ({deliveredCorrectSoFar}/{expectedTotalToDeliver} '{targetClassName}').";
            UpdateStatusUI(msg, successColor);
            Debug.Log($"[DropInspector] ✅ {msg}");
            return true;
        }
        else if (deltaWrong > 0)
        {
            FailedAttempts++;
            LastQualityState = QualityState.WrongCapsule;
            string msg = $"Tentativo #{attemptCounter} ERRORE: rilevata capsula sbagliata ({wrongDetails})!";
            UpdateStatusUI(msg, errorColor);
            Debug.LogWarning($"[DropInspector] ❌ {msg}");
            return false;
        }
        else
        {
            FailedAttempts++;
            LastQualityState = QualityState.MissingCapsule;
            string msg = $"Tentativo #{attemptCounter} fallito: nessuna nuova '{targetClassName}' rilevata.";
            UpdateStatusUI(msg, errorColor);
            Debug.LogWarning($"[DropInspector] ❌ {msg}");
            return false;
        }
    }

    /// <summary>
    /// 3) DA CHIAMARE ALLA FINE DELL'INTERO CICLO DEL ROBOT.
    /// Verifica se tipo e numero totale di capsule sul tavolo finale corrispondono alla scelta dell'utente
    /// e mostra il messaggio definitivo nella UI.
    /// </summary>
    public bool VerifyFinalResult()
    {
        if (!SessionActive)
            return ReportUnavailable("Controllo qualità finale non disponibile: baseline non acquisita.");

        // Scansione finale del tavolo di rilascio (una sola scansione).
        SessionActive = false;
        if (!TryCaptureCounts(out var finalCounts)) return false;

        int finalNewCorrect = GetNewCountForClass(finalCounts, targetClassName);
        int finalNewWrong = GetTotalNewWrongCapsules(finalCounts, out string wrongDetails);

        deliveredCorrectSoFar = finalNewCorrect;
        WrongCapsulesOnTable = finalNewWrong;
        LastWrongDetails = wrongDetails;

        // Verifica finale: controlla che siano arrivate tutte quelle disponibili e zero errate
        if (finalNewCorrect == expectedTotalToDeliver && finalNewWrong == 0)
        {
            lastFinalSuccess = true;
            LastQualityState = expectedTotalToDeliver < requestedByUser ? QualityState.Partial : QualityState.Complete;

            if (expectedTotalToDeliver < requestedByUser)
            {
                // Caso 2: il robot ha preso tutto quello che c'era sul tavolo, ma l'utente ne voleva di più
                string msg = $"CONSEGNA PARZIALE: prese tutte le {finalNewCorrect} capsule '{targetClassName}' trovate sul tavolo (ne avevi richieste {requestedByUser}).";
                UpdateStatusUI(msg, warningColor);
                Debug.LogWarning($"[DropInspector] ⚠️ {msg}");
            }
            else
            {
                // Caso 1: successo completo
                string msg = $"OPERAZIONE RIUSCITA: consegnate tutte le {finalNewCorrect}/{requestedByUser} capsule '{targetClassName}'.";
                UpdateStatusUI(msg, successColor);
                Debug.Log($"[DropInspector] 🎉 {msg}");
            }
            return true;
        }
        else
        {
            // Caso 3: errore reale (qualche capsula persa/caduta o classe sbagliata)
            lastFinalSuccess = false;
            LastQualityState = QualityState.Failed;
            string reason = $"disponibili {expectedTotalToDeliver} '{targetClassName}' (richieste {requestedByUser}), consegnate {finalNewCorrect}";
            if (finalNewWrong > 0)
            {
                reason += $"; presenti capsule errate ({wrongDetails})";
            }

            string msg = $"OPERAZIONE FALLITA: {reason}.";
            UpdateStatusUI(msg, errorColor);
            Debug.LogError($"[DropInspector] ❌ {msg}");
            return false;
        }
    }

    /// <summary>
    /// Aggiorna il messaggio salvato nello script e, se assegnato, il testo e il colore nella UI.
    /// </summary>
    private void UpdateStatusUI(string message, Color textColor)
    {
        lastStatusMessage = message;

        if (statusTextUI != null)
        {
            statusTextUI.text = message;
            statusTextUI.color = textColor;
        }
    }

    /// <summary>
    /// Helper: conta solo le capsule che cadono fisicamente dentro i limiti X/Z del tavolo di arrivo.
    /// </summary>
    private Dictionary<string, int> CountByClass(List<DetectedCapsule> detections)
    {
        Dictionary<string, int> counts = new Dictionary<string, int>();
        foreach (DetectedCapsule cap in detections)
        {
            // Se abbiamo assegnato il Collider del tavolo, ignora tutto ciò che è fuori dai suoi bordi X/Z
            if (dropTableCollider != null)
            {
                Bounds b = dropTableCollider.bounds;
                if (cap.worldPosition.x < b.min.x || cap.worldPosition.x > b.max.x ||
                    cap.worldPosition.z < b.min.z || cap.worldPosition.z > b.max.z)
                {
                    continue;
                }
            }

            if (counts.ContainsKey(cap.className))
                counts[cap.className]++;
            else
                counts[cap.className] = 1;
        }
        return counts;
    }
    
    /// <summary>
    /// Helper: calcola quante NUOVE capsule di una specifica classe sono comparse rispetto alla baseline iniziale.
    /// </summary>
    private int GetNewCountForClass(Dictionary<string, int> currentCounts, string className)
    {
        int current = currentCounts.ContainsKey(className) ? currentCounts[className] : 0;
        int initial = initialCountsByClass.ContainsKey(className) ? initialCountsByClass[className] : 0;
        return Mathf.Max(0, current - initial);
    }

    /// <summary>
    /// Helper: conta quante NUOVE capsule di classi DIVERSE da quella richiesta sono comparse sul tavolo finale.
    /// </summary>
    private int GetTotalNewWrongCapsules(Dictionary<string, int> currentCounts, out string details)
    {
        int totalWrong = 0;
        List<string> parts = new List<string>();

        foreach (KeyValuePair<string, int> entry in currentCounts)
        {
            // Ignora la classe richiesta dall'utente
            if (entry.Key == targetClassName) continue;

            int initial = initialCountsByClass.ContainsKey(entry.Key) ? initialCountsByClass[entry.Key] : 0;
            int added = entry.Value - initial;

            if (added > 0)
            {
                totalWrong += added;
                parts.Add($"{added}x {entry.Key}");
            }
        }

        details = string.Join(", ", parts);
        return totalWrong;
    }
}