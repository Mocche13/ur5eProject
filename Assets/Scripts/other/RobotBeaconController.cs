using UnityEngine;

public class RobotBeaconController : MonoBehaviour
{
    public enum RobotCyclePhase
    {
        ReadyIdle,         // Verde fisso: robot/cella pronta ma ferma
        RobotMoving,       // Verde lampeggiante: robot in movimento
        WaitingOrWarning,  // Giallo: attesa / stand-by / avviso
        ErrorState         // Rosso: errore / allarme / blocco
    }

    [Header("Fase Attuale & Lampeggio")]
    public RobotCyclePhase currentPhase = RobotCyclePhase.ReadyIdle;
    [Tooltip("Cicli al secondo quando il verde lampeggia (robot in movimento)")]
    public float blinkFrequencyHz = 3.0f;

    [Header("Riferimenti Lenti (MeshRenderer dell'FBX)")]
    public Renderer redLensRenderer;
    public Renderer yellowLensRenderer;
    public Renderer greenLensRenderer;

    [Header("Materiali Lenti (Spento / Acceso)")]
    public Material redOffMaterial;
    public Material redOnMaterial;

    public Material yellowOffMaterial;
    public Material yellowOnMaterial;

    public Material greenOffMaterial;
    public Material greenOnMaterial;

    [Header("Luci Point Light sulle 3 Lenti")]
    public Light redLight;
    public Light yellowLight;
    public Light greenLight;
    public float lightIntensity = 3.5f;

    private bool guardOverride;
    private RobotCyclePhase guardPhase;
    private RobotCyclePhase lastVisualPhase;
    public RobotCyclePhase EffectivePhase => guardOverride ? guardPhase : currentPhase;

    public void SetGuardOverride(bool enabled, RobotCyclePhase phase)
    {
        if (guardOverride == enabled && (!enabled || guardPhase == phase)) return;
        guardOverride = enabled;
        guardPhase = phase;
        lastVisualPhase = EffectivePhase;
        ApplyPhaseVisuals(lastVisualPhase);
    }

    void Awake()
    {
        lastVisualPhase = EffectivePhase;
        ApplyPhaseVisuals(lastVisualPhase);
    }

    void Update()
    {
        RobotCyclePhase phase = EffectivePhase;
        if (phase != lastVisualPhase)
        {
            lastVisualPhase = phase;
            ApplyPhaseVisuals(phase);
        }
        else if (phase == RobotCyclePhase.RobotMoving) UpdateBlinkingGreen();
    }

    public void SetPhase(RobotCyclePhase newPhase)
    {
        currentPhase = newPhase;
        lastVisualPhase = EffectivePhase;
        ApplyPhaseVisuals(lastVisualPhase);
    }

    // Comandi diretti da richiamare dallo script del robot o del ciclo
    public void SetReadyIdle() => SetPhase(RobotCyclePhase.ReadyIdle);
    public void SetRobotMoving() => SetPhase(RobotCyclePhase.RobotMoving);
    public void SetWaitingOrWarning() => SetPhase(RobotCyclePhase.WaitingOrWarning);
    public void SetError() => SetPhase(RobotCyclePhase.ErrorState);

    private void ApplyPhaseVisuals(RobotCyclePhase phase)
    {
        switch (phase)
        {
            case RobotCyclePhase.ReadyIdle:
                SetLamp(redLensRenderer, redOffMaterial, redLight, false, 0f);
                SetLamp(yellowLensRenderer, yellowOffMaterial, yellowLight, false, 0f);
                SetLamp(greenLensRenderer, greenOnMaterial, greenLight, true, lightIntensity);
                break;

            case RobotCyclePhase.RobotMoving:
                SetLamp(redLensRenderer, redOffMaterial, redLight, false, 0f);
                SetLamp(yellowLensRenderer, yellowOffMaterial, yellowLight, false, 0f);
                UpdateBlinkingGreen();
                break;

            case RobotCyclePhase.WaitingOrWarning:
                SetLamp(redLensRenderer, redOffMaterial, redLight, false, 0f);
                SetLamp(yellowLensRenderer, yellowOnMaterial, yellowLight, true, lightIntensity);
                SetLamp(greenLensRenderer, greenOffMaterial, greenLight, false, 0f);
                break;

            case RobotCyclePhase.ErrorState:
                SetLamp(redLensRenderer, redOnMaterial, redLight, true, lightIntensity);
                SetLamp(yellowLensRenderer, yellowOffMaterial, yellowLight, false, 0f);
                SetLamp(greenLensRenderer, greenOffMaterial, greenLight, false, 0f);
                break;
        }
    }

    private void UpdateBlinkingGreen()
    {
        float wave = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.PI * 2f * blinkFrequencyHz);
        bool on = wave > 0.35f;
        float inst = Mathf.Lerp(0.15f, lightIntensity, wave);
        SetLamp(greenLensRenderer, on ? greenOnMaterial : greenOffMaterial, greenLight, on, inst);
    }

    private MaterialPropertyBlock lampProperties;

    private void SetLamp(Renderer rend, Material mat, Light l, bool enabledState, float intensity)
    {
        if (rend != null)
        {
            // Reuse the six assigned materials if available. Otherwise the new tower's
            // URP materials are illuminated via a property block; no material instances per frame.
            if (mat != null) { rend.sharedMaterial = mat; rend.SetPropertyBlock(null); }
            else if (rend.sharedMaterial != null)
            {
                if (lampProperties == null) lampProperties = new MaterialPropertyBlock();
                rend.GetPropertyBlock(lampProperties);
                Color lamp = rend == redLensRenderer ? new Color(1f,.025f,.012f) :
                    rend == yellowLensRenderer ? new Color(1f,.55f,.015f) : new Color(.035f,1f,.12f);
                lampProperties.SetColor("_BaseColor", lamp * (enabledState ? 1f : .28f));
                lampProperties.SetColor("_EmissionColor", enabledState ? lamp * Mathf.Max(0f,intensity) : Color.black);
                rend.SetPropertyBlock(lampProperties); lampProperties.Clear();
            }
        }
        if (l != null)
        {
            l.intensity = enabledState ? intensity : 0f;
            l.enabled = enabledState;
        }
    }
}