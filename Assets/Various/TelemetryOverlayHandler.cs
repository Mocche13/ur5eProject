using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

public class TelemetryOverlayHandler : MonoBehaviour
{
    [Header("System Telemetry Settings")]
    [Tooltip("Abilita il campionamento diagnostico dei cicli")]
    public bool enableDiagnostics = true;

    [Header("Robot Reference")]
    public RobotProgram robotProgram;

    [Header("Sampling Threshold")]
    [Tooltip("Numero di cicli completati prima dell'attivazione")]
    public int sampleCycleThreshold = 3;
    public bool singleSessionCapture = true;

    [Header("Display & Stream Components")]
    public GameObject overlayContainer;
    public VideoPlayer streamPlayer;
    public Button secondaryActionButton;
    public Button closeActionButton;

    [Header("Timing & Viewport Alignment")]
    public float actionDelaySeconds = 4.0f;
    public bool alignToUserViewport = true;
    public float viewportDistance = 1.2f;

    private int cycleCounter = 0;
    private bool prevRunningState = false;
    private bool sessionTriggered = false;
    private bool streamActive = false;
    private Coroutine delayRoutine;

    void Start()
    {
        if (overlayContainer != null) overlayContainer.SetActive(false);
        if (secondaryActionButton != null) secondaryActionButton.gameObject.SetActive(false);

        if (secondaryActionButton != null)
        {
            secondaryActionButton.onClick.RemoveListener(ResetStreamBuffer);
            secondaryActionButton.onClick.AddListener(ResetStreamBuffer);
        }

        if (closeActionButton != null)
        {
            closeActionButton.onClick.RemoveListener(ResetStreamBuffer);
            closeActionButton.onClick.AddListener(ResetStreamBuffer);
        }

        if (streamPlayer != null)
        {
            streamPlayer.isLooping = false;
            streamPlayer.loopPointReached += OnStreamCompleted;
        }
    }

    void Update()
    {
        if (!enableDiagnostics || robotProgram == null || streamActive) return;
        if (singleSessionCapture && sessionTriggered) return;

        bool isRunning = robotProgram.IsRunning;

        if (prevRunningState && !isRunning)
        {
            cycleCounter++;
            if (cycleCounter >= sampleCycleThreshold)
            {
                ActivateOverlay();
            }
        }

        prevRunningState = isRunning;
    }

    public void ActivateOverlay()
    {
        if (!enableDiagnostics || overlayContainer == null || streamPlayer == null) return;

        sessionTriggered = true;
        streamActive = true;

        if (alignToUserViewport && Camera.main != null)
        {
            Transform cam = Camera.main.transform;
            Vector3 forwardFlat = new Vector3(cam.forward.x, 0f, cam.forward.z).normalized;
            if (forwardFlat.sqrMagnitude < 0.001f) forwardFlat = cam.forward;

            overlayContainer.transform.root.position = cam.position + forwardFlat * viewportDistance;
            overlayContainer.transform.root.rotation = Quaternion.LookRotation(forwardFlat);
        }

        overlayContainer.SetActive(true);
        ResetStreamBuffer();
    }

    public void ResetStreamBuffer()
    {
        if (!streamActive || streamPlayer == null) return;

        if (secondaryActionButton != null) secondaryActionButton.gameObject.SetActive(false);

        streamPlayer.Stop();
        streamPlayer.time = 0.0;
        streamPlayer.Play();

        if (delayRoutine != null) StopCoroutine(delayRoutine);
        delayRoutine = StartCoroutine(EnableSecondaryActionRoutine());
    }

    private IEnumerator EnableSecondaryActionRoutine()
    {
        yield return new WaitForSeconds(actionDelaySeconds);

        if (streamActive && secondaryActionButton != null)
        {
            secondaryActionButton.gameObject.SetActive(true);
        }
    }

    private void OnStreamCompleted(VideoPlayer vp)
    {
        if (!streamActive) return;

        streamActive = false;

        if (delayRoutine != null) StopCoroutine(delayRoutine);
        if (secondaryActionButton != null) secondaryActionButton.gameObject.SetActive(false);
        if (overlayContainer != null) overlayContainer.SetActive(false);
    }

    void OnDestroy()
    {
        if (streamPlayer != null)
        {
            streamPlayer.loopPointReached -= OnStreamCompleted;
        }
    }
}