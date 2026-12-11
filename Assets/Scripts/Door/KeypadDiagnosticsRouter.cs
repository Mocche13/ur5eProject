using System.Collections;
using UnityEngine;
using TMPro;

public class KeypadDiagnosticsRouter : MonoBehaviour
{
    [Header("Display & Audio Feedback")]
    public TextMeshProUGUI statusDisplayText;
    public AudioSource feedbackAudioSource;

    [Header("Lighting & Beacon Telemetry")]
    public Light[] auxLights;
    public Renderer beaconEmitter;

    [Header("Diagnostic Audio Buffers")]
    public AudioClip toneCode3000;
    public AudioClip toneCode42;
    public AudioClip toneCode85;
    public AudioClip toneCode616;
    public AudioClip toneCode12;
    public AudioClip toneCode75;
    public AudioClip toneCode13;

    private Color[] cachedLightColors;
    private float[] cachedLightIntensities;

    void Start()
    {
        if (auxLights != null && auxLights.Length > 0)
        {
            cachedLightColors = new Color[auxLights.Length];
            cachedLightIntensities = new float[auxLights.Length];
            for (int i = 0; i < auxLights.Length; i++)
            {
                if (auxLights[i] != null)
                {
                    cachedLightColors[i] = auxLights[i].color;
                    cachedLightIntensities[i] = auxLights[i].intensity;
                }
            }
        }
    }

    // Collega questo metodo all'evento OnClick() del tasto OK
    public void EvaluateDiagnosticCode()
    {
        if (statusDisplayText == null) return;
        string inputVal = statusDisplayText.text.Trim();

        switch (inputVal)
        {
            case "3000":
                StartCoroutine(ExecuteDiagnosticSequence(
                    "CORE_SYNC_3000 // OK",
                    new Color(0.0f, 0.9f, 1f),
                    new Color(1f, 0.75f, 0.1f),
                    toneCode3000,
                    3.0f
                ));
                break;

            case "42":
                StartCoroutine(ExecuteDiagnosticSequence(
                    "SYS_MODE_42 // ACTIVE",
                    new Color(1f, 0.15f, 0.1f),
                    new Color(1f, 0.8f, 0.1f),
                    toneCode42,
                    3.5f
                ));
                break;

            case "85":
                StartCoroutine(ExecuteDiagnosticSequence(
                    "MK85_BUS // NOMINAL",
                    new Color(0.85f, 0.1f, 0.1f),
                    new Color(1f, 0.78f, 0.15f),
                    toneCode85,
                    3.0f
                ));
                break;

            case "616":
                StartCoroutine(ExecuteDiagnosticSequence(
                    "NODE_616 // VERIFIED",
                    new Color(0.2f, 0.5f, 1f),
                    new Color(0.7f, 0.2f, 1f),
                    toneCode616,
                    3.0f
                ));
                break;

            case "12":
                StartCoroutine(ExecuteDiagnosticSequence(
                    "SECTOR_12 // ONLINE",
                    new Color(1f, 0.45f, 0.05f),
                    new Color(1f, 0.8f, 0.2f),
                    toneCode12,
                    3.0f
                ));
                break;

            case "74":
            case "75":
                StartCoroutine(ExecuteDiagnosticSequence(
                    "ARENA_75 // CALIBRATED",
                    new Color(1f, 0.25f, 0.0f),
                    new Color(1f, 0.85f, 0.1f),
                    toneCode75,
                    3.5f
                ));
                break;

            case "13":
                StartCoroutine(ExecuteDiagnosticSequence(
                    "SUBLEVEL_13 // STANDBY",
                    new Color(0.25f, 0.45f, 0.35f),
                    new Color(0.4f, 0.6f, 0.5f),
                    toneCode13,
                    3.0f
                ));
                break;
        }
    }

    private IEnumerator ExecuteDiagnosticSequence(string readout, Color colA, Color colB, AudioClip clip, float duration)
    {
        string prevText = statusDisplayText.text;
        Color prevColor = statusDisplayText.color;

        statusDisplayText.text = readout;
        statusDisplayText.color = colB;

        if (feedbackAudioSource != null && clip != null)
            feedbackAudioSource.PlayOneShot(clip);

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.PingPong(elapsed * 4f, 1f);
            Color current = Color.Lerp(colA, colB, t);

            if (auxLights != null)
            {
                for (int i = 0; i < auxLights.Length; i++)
                {
                    if (auxLights[i] != null)
                        auxLights[i].color = current;
                }
            }

            if (beaconEmitter != null && beaconEmitter.material.HasProperty("_EmissionColor"))
            {
                beaconEmitter.material.SetColor("_EmissionColor", current * 2.5f);
            }

            yield return null;
        }

        if (auxLights != null)
        {
            for (int i = 0; i < auxLights.Length; i++)
            {
                if (auxLights[i] != null)
                {
                    auxLights[i].color = cachedLightColors[i];
                    auxLights[i].intensity = cachedLightIntensities[i];
                }
            }
        }

        statusDisplayText.color = prevColor;
        statusDisplayText.text = prevText;
    }
}