using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TMPro;

public class KeypadDiagnosticsModule : MonoBehaviour
{
    private struct LightSnapshot
    {
        public Light light;
        public bool wasEnabled;
        public bool wasActiveInHierarchy;
        public float intensity;
        public Color color;
    }

    private struct EnvSnapshot
    {
        public AmbientMode ambientMode;
        public float ambientIntensity;
        public Color ambientSkyColor;
        public Color ambientEquatorColor;
        public Color ambientGroundColor;
        public float reflectionIntensity;
    }

    [Header("Audio Output Bus")]
    public AudioSource primaryVoiceBus;
    public AudioClip profileAlphaClip;      // 3000
    public AudioClip profileBetaClip;       // 42
    public AudioClip profileGammaClip;      // 85
    public AudioClip profileDeltaClip;      // 616 (Voce)

    [Header("Auxiliary Audio Bus (Profile 616)")]
    [Tooltip("AudioSource separato per la traccia musicale del 616 (es. intro)")]
    public AudioSource deltaSecondaryBus;
    public AudioClip profileDeltaAuxClip;
    [Range(0f, 1f)]
    public float deltaAuxVolume = 0.85f;

    [Header("Keypad Visual Targets")]
    public Renderer statusIndicatorRenderer;
    public TextMeshProUGUI telemetryLabel;

    [Header("Zone Lighting (Profile 42)")]
    [Tooltip("Durata in secondi dell'effetto luci del codice 42")]
    public float betaDurationSeconds = 12.0f;
    public Light[] ambientZoneLights;
    [Tooltip("Intensita forzata sulle luci attive durante il 42")]
    public float flashLightIntensity = 4.0f;
    [Tooltip("Se true, spegne completamente tutte le altre luci della scena durante il 42")]
    public bool turnOffOtherLightsInBeta = true;
    [Range(0f, 1f)]
    public float betaAmbientIntensity = 0.05f;

    private Coroutine activeRoutine;
    private Color cachedIndicatorColor = new Color(1f, 0.25f, 0.05f);
    private string cachedLabelText = "";

    private void Awake()
    {
        if (statusIndicatorRenderer != null)
        {
            Material m = statusIndicatorRenderer.material;
            if (m.HasProperty("_BaseColor")) cachedIndicatorColor = m.GetColor("_BaseColor");
            else if (m.HasProperty("_Color")) cachedIndicatorColor = m.color;
        }

        if (telemetryLabel != null)
            cachedLabelText = telemetryLabel.text;
    }

    public bool EvaluateServiceCode(string rawCode)
    {
        switch (rawCode.Trim())
        {
            case "3000":
                RunRoutine(AlphaBusRoutine());
                return true;
            case "42":
                RunRoutine(BetaBusRoutine());
                return true;
            case "85":
                RunRoutine(GammaBusRoutine());
                return true;
            case "616":
                RunRoutine(DeltaBusRoutine());
                return true;
            default:
                return false;
        }
    }

    private void RunRoutine(IEnumerator routine)
    {
        if (activeRoutine != null)
            StopCoroutine(activeRoutine);
        activeRoutine = StartCoroutine(routine);
    }

    private void PlayBusAudio(AudioClip clip)
    {
        if (primaryVoiceBus != null && clip != null)
        {
            primaryVoiceBus.Stop();
            primaryVoiceBus.clip = clip;
            primaryVoiceBus.Play();
        }
    }

    // 3000 -> Oro / Ciano
    private IEnumerator AlphaBusRoutine()
    {
        PlayBusAudio(profileAlphaClip);
        Color c1 = new Color(1f, 0.78f, 0.15f);
        Color c2 = new Color(0.05f, 0.9f, 1f);
        SetLabel("LOVE_U_3000 // CORE_OK");

        float dur = profileAlphaClip != null ? profileAlphaClip.length : 4f;
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            ApplyColor(Color.Lerp(c1, c2, Mathf.PingPong(t * 2f, 1f)));
            yield return null;
        }
        RestoreDefaults();
    }

    // 42 -> Spegne tutte le altre luci e fa lampeggiare solo ambientZoneLights in Rosso / Oro
    private IEnumerator BetaBusRoutine()
    {
        PlayBusAudio(profileBetaClip);
        Color c1 = new Color(1f, 0.08f, 0.08f);
        Color c2 = new Color(1f, 0.78f, 0.12f);
        SetLabel("AUX_LIGHTS // SYNC");

        List<LightSnapshot> zoneSnapshots = new List<LightSnapshot>();
        HashSet<Light> zoneSet = new HashSet<Light>();

        if (ambientZoneLights != null)
        {
            foreach (var l in ambientZoneLights)
            {
                if (l == null || !zoneSet.Add(l)) continue;
                zoneSnapshots.Add(new LightSnapshot
                {
                    light = l,
                    wasEnabled = l.enabled,
                    wasActiveInHierarchy = l.gameObject.activeSelf,
                    intensity = l.intensity,
                    color = l.color
                });

                if (!l.gameObject.activeSelf) l.gameObject.SetActive(true);
                l.enabled = true;
                l.intensity = flashLightIntensity;
            }
        }

        // Salva ambiente e spegne completamente tutte le altre luci della scena
        EnvSnapshot savedEnv = new EnvSnapshot
        {
            ambientMode = RenderSettings.ambientMode,
            ambientIntensity = RenderSettings.ambientIntensity,
            ambientSkyColor = RenderSettings.ambientSkyColor,
            ambientEquatorColor = RenderSettings.ambientEquatorColor,
            ambientGroundColor = RenderSettings.ambientGroundColor,
            reflectionIntensity = RenderSettings.reflectionIntensity
        };

        List<LightSnapshot> otherSnapshots = new List<LightSnapshot>();
        if (turnOffOtherLightsInBeta)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientSkyColor = Color.black;
            RenderSettings.ambientEquatorColor = Color.black;
            RenderSettings.ambientGroundColor = Color.black;
            RenderSettings.ambientIntensity = betaAmbientIntensity;
            RenderSettings.reflectionIntensity = betaAmbientIntensity;

            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l == null || zoneSet.Contains(l)) continue;
                otherSnapshots.Add(new LightSnapshot
                {
                    light = l,
                    wasEnabled = l.enabled,
                    intensity = l.intensity,
                    color = l.color
                });
                l.enabled = false;
            }
        }

        float dur = Mathf.Max(betaDurationSeconds, profileBetaClip != null ? profileBetaClip.length : 0f);
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            Color current = (Mathf.FloorToInt(t * 4f) % 2 == 0) ? c1 : c2;
            ApplyColor(current);

            foreach (var snap in zoneSnapshots)
            {
                if (snap.light != null)
                {
                    snap.light.enabled = true;
                    snap.light.intensity = flashLightIntensity;
                    snap.light.color = current;
                }
            }
            yield return null;
        }

        // Ripristina le luci della zona
        foreach (var snap in zoneSnapshots)
        {
            if (snap.light == null) continue;
            snap.light.color = snap.color;
            snap.light.intensity = snap.intensity;
            snap.light.enabled = snap.wasEnabled;
            snap.light.gameObject.SetActive(snap.wasActiveInHierarchy);
        }

        // Ripristina ambiente e tutte le altre luci
        if (turnOffOtherLightsInBeta)
        {
            RenderSettings.ambientMode = savedEnv.ambientMode;
            RenderSettings.ambientSkyColor = savedEnv.ambientSkyColor;
            RenderSettings.ambientEquatorColor = savedEnv.ambientEquatorColor;
            RenderSettings.ambientGroundColor = savedEnv.ambientGroundColor;
            RenderSettings.ambientIntensity = savedEnv.ambientIntensity;
            RenderSettings.reflectionIntensity = savedEnv.reflectionIntensity;

            foreach (var snap in otherSnapshots)
            {
                if (snap.light == null) continue;
                snap.light.intensity = snap.intensity;
                snap.light.enabled = snap.wasEnabled;
            }
        }

        RestoreDefaults();
    }

    // 85 -> Rosso / Oro nanotech
    private IEnumerator GammaBusRoutine()
    {
        PlayBusAudio(profileGammaClip);
        Color c1 = new Color(0.95f, 0.15f, 0.15f);
        Color c2 = new Color(1f, 0.80f, 0.20f);
        SetLabel("MK-LXXXV // CORE_NOMINAL");

        float dur = profileGammaClip != null ? profileGammaClip.length : 4.5f;
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            ApplyColor(Color.Lerp(c1, c2, Mathf.PingPong(t * 3f, 1f)));
            yield return null;
        }
        RestoreDefaults();
    }

    // 616 -> Blu / Viola + Voce PEETA + Intro musicale
    private IEnumerator DeltaBusRoutine()
    {
        PlayBusAudio(profileDeltaClip);

        if (deltaSecondaryBus != null && profileDeltaAuxClip != null)
        {
            deltaSecondaryBus.Stop();
            deltaSecondaryBus.spatialBlend = 0f;
            deltaSecondaryBus.volume = deltaAuxVolume;
            deltaSecondaryBus.clip = profileDeltaAuxClip;
            deltaSecondaryBus.Play();
        }

        Color c1 = new Color(0.15f, 0.45f, 1f);
        Color c2 = new Color(0.68f, 0.20f, 1f);
        SetLabel("SECTOR-616 // VERIFIED");

        float voiceLen = profileDeltaClip != null ? profileDeltaClip.length : 4.5f;
        float auxLen = profileDeltaAuxClip != null ? profileDeltaAuxClip.length : 0f;
        float dur = Mathf.Max(voiceLen, auxLen);

        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            ApplyColor(Color.Lerp(c1, c2, Mathf.PingPong(t * 2.5f, 1f)));
            yield return null;
        }
        RestoreDefaults();
    }

    private void SetLabel(string txt)
    {
        if (telemetryLabel != null)
            telemetryLabel.text = txt;
    }

    private void ApplyColor(Color c)
    {
        if (telemetryLabel != null)
            telemetryLabel.color = c;

        if (statusIndicatorRenderer != null)
        {
            Material m = statusIndicatorRenderer.material;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c * 2.5f);
        }
    }

    private void RestoreDefaults()
    {
        ApplyColor(cachedIndicatorColor);
        SetLabel(cachedLabelText);
    }
}