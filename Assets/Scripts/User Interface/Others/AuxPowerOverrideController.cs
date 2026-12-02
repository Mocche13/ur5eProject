using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;

public class AuxPowerOverrideController : MonoBehaviour, IPointerClickHandler
{
    [Serializable]
    public class JointBeatConfig
    {
        public Transform joint;
        public Vector3 eulerAmplitude = new Vector3(0f, 12f, 8f);
        public float phaseOffset = 0f;
    }

    private struct SavedLightState
    {
        public Light light;
        public bool wasLightEnabled;
        public float originalIntensity;
        public Color originalColor;
    }

    private struct SavedEnvironmentState
    {
        public AmbientMode ambientMode;
        public float ambientIntensity;
        public Color ambientSkyColor;
        public Color ambientEquatorColor;
        public Color ambientGroundColor;
        public float reflectionIntensity;
    }

    [Header("Trigger Scatola (Click / Raycast)")]
    public bool allowMouseClickOnCollider = true;
    public Camera raycastCamera;
    public float maxClickDistance = 25f;

    [Header("Sequenza Blackout & Attivazione")]
    public float blackoutDelaySeconds = 3.0f;
    public GameObject hiddenPropRoot;
    public bool buildProceduralTreeIfRootEmpty = true;
    [Range(0f, 0.2f)]
    public float blackoutAmbientIntensity = 0.0f;
    [Range(0f, 0.2f)]
    public float blackoutReflectionIntensity = 0.0f;

    [Header("Posizionamento Albero Rispetto a 2 Muri")]
    public Transform muroRiferimentoX;
    public float distanzaDaMuroX = 1.5f;
    public bool invertiDirezioneX = false;

    public Transform muroRiferimentoY;
    public float distanzaDaMuroY = 1.5f;
    public bool invertiDirezioneY = false;

    public float quotaYAlbero = 0f;

    [Header("Dimensioni Albero Procedurale")]
    [Tooltip("Moltiplicatore generale dell'albero (es. 1.8 o 2.5 per farlo ben visibile e grande)")]
    public float scalaGeneraleAlbero = 2.0f;
    [Tooltip("Moltiplicatore dell'altezza verticale dell'albero")]
    public float moltiplicatoreAltezzaAlbero = 1.2f;
    [Tooltip("Moltiplicatore della larghezza (raggio) dei rami/coni")]
    public float moltiplicatoreLarghezzaAlbero = 1.2f;
    [Range(2, 8)]
    public int numeroPianiAlbero = 4;

    [Header("3 Luci sull'Albero & Ritmo Audio")]
    public AudioSource musicSource;
    public List<Light> luciSullAlbero = new List<Light>();
    public List<Light> reactiveLights = new List<Light>();
    public float minReactiveIntensity = 0.2f;
    public float maxReactiveIntensity = 6.5f;
    public float beatSensitivity = 18f;
    public float lightSmoothSpeed = 14f;
    public Color[] partyColors = new Color[]
    {
        new Color(1.0f, 0.22f, 0.25f),
        new Color(0.20f, 0.95f, 0.45f),
        new Color(0.25f, 0.70f, 1.0f),
        new Color(1.0f, 0.80f, 0.20f)
    };

    [Header("Braccio Robot a Tempo di Musica")]
    public List<JointBeatConfig> robotJoints = new List<JointBeatConfig>();
    public float beatFrequencyHz = 2.0f;
    public float danceMasterAmplitude = 1.0f;
    public float danceSmoothSpeed = 10f;

    private bool isEasterEggActive = false;
    private bool isSequenceRunning = false;
    private Coroutine sequenceRoutine;

    private SavedEnvironmentState savedEnv;
    private bool hasSavedEnv = false;

    private readonly List<SavedLightState> savedSceneLights = new List<SavedLightState>();
    private readonly List<SavedLightState> savedSpecialLights = new List<SavedLightState>();
    private readonly Dictionary<Transform, Quaternion> initialJointLocalRotations = new Dictionary<Transform, Quaternion>();
    private readonly Dictionary<Light, Transform> originalLightParents = new Dictionary<Light, Transform>();
    private readonly float[] spectrumBuffer = new float[128];
    private float currentAudioEnergy = 0f;
    private int colorIndex = 0;
    private float colorTimer = 0f;

    void Awake()
    {
        if (raycastCamera == null) raycastCamera = Camera.main;

        CacheEnvironmentState();
        CacheSpecialLights();
        CacheSceneLights();
        CacheRobotJoints();
        CacheLightParents();

        // In navigazione normale le luci natalizie/reattive e l'albero restano disattivati
        SetSpecialLightsActive(false);

        if (hiddenPropRoot != null)
        {
            hiddenPropRoot.SetActive(false);
        }
    }

    void Update()
    {
        if (allowMouseClickOnCollider && Input.GetMouseButtonDown(0))
        {
            if (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject())
            {
                TryHandleMouseRayClick();
            }
        }

        if (!isEasterEggActive) return;

        currentAudioEnergy = ComputeMusicEnergy();
        UpdateReactiveLights(currentAudioEnergy);
        UpdateRobotDance(currentAudioEnergy);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        ToggleEasterEgg();
    }

    public void ToggleEasterEgg()
    {
        if (isSequenceRunning) return;

        if (!isEasterEggActive)
        {
            sequenceRoutine = StartCoroutine(ActivateSequenceRoutine());
        }
        else
        {
            DeactivateEasterEgg();
        }
    }

    private void TryHandleMouseRayClick()
    {
        Camera cam = raycastCamera != null ? raycastCamera : Camera.main;
        if (cam == null) return;

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        if (Physics.Raycast(ray, out RaycastHit hit, maxClickDistance, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform))
            {
                ToggleEasterEgg();
            }
        }
    }

    private IEnumerator ActivateSequenceRoutine()
    {
        isSequenceRunning = true;

        CacheEnvironmentState();
        CacheSpecialLights();
        CacheSceneLights();

        ApplyBlackoutEnvironment();
        SetSceneLightsEnabled(false);
        SetSpecialLightsActive(false);

        yield return new WaitForSeconds(blackoutDelaySeconds);

        Vector3 targetPos = CalcolaPosizioneDaMuri();

        if (hiddenPropRoot != null)
        {
            hiddenPropRoot.transform.position = targetPos;
            hiddenPropRoot.SetActive(true);
        }
        else if (buildProceduralTreeIfRootEmpty)
        {
            hiddenPropRoot = BuildDisguisedTreeRig(targetPos);
        }

        CollegaLuciSullAlbero(hiddenPropRoot != null ? hiddenPropRoot.transform : transform);
        EnsureReactiveLightsRegistered();
        SetSpecialLightsActive(true);

        if (musicSource != null)
        {
            musicSource.Stop();
            musicSource.Play();
        }

        isEasterEggActive = true;
        isSequenceRunning = false;
    }

    public void DeactivateEasterEgg()
    {
        if (sequenceRoutine != null)
        {
            StopCoroutine(sequenceRoutine);
            sequenceRoutine = null;
        }

        isSequenceRunning = false;
        isEasterEggActive = false;

        if (musicSource != null && musicSource.isPlaying)
        {
            musicSource.Stop();
        }

        RestoreLightParents();
        RestoreSpecialLightsVisuals();
        SetSpecialLightsActive(false);

        if (hiddenPropRoot != null)
        {
            hiddenPropRoot.SetActive(false);
        }

        RestoreSceneLights();
        RestoreEnvironmentState();
        RestoreRobotJoints();
    }

    private void CacheEnvironmentState()
    {
        savedEnv = new SavedEnvironmentState
        {
            ambientMode = RenderSettings.ambientMode,
            ambientIntensity = RenderSettings.ambientIntensity,
            ambientSkyColor = RenderSettings.ambientSkyColor,
            ambientEquatorColor = RenderSettings.ambientEquatorColor,
            ambientGroundColor = RenderSettings.ambientGroundColor,
            reflectionIntensity = RenderSettings.reflectionIntensity
        };
        hasSavedEnv = true;
    }

    private void ApplyBlackoutEnvironment()
    {
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientSkyColor = Color.black;
        RenderSettings.ambientEquatorColor = Color.black;
        RenderSettings.ambientGroundColor = Color.black;
        RenderSettings.ambientIntensity = blackoutAmbientIntensity;
        RenderSettings.reflectionIntensity = blackoutReflectionIntensity;
    }

    private void RestoreEnvironmentState()
    {
        if (!hasSavedEnv) return;

        RenderSettings.ambientMode = savedEnv.ambientMode;
        RenderSettings.ambientSkyColor = savedEnv.ambientSkyColor;
        RenderSettings.ambientEquatorColor = savedEnv.ambientEquatorColor;
        RenderSettings.ambientGroundColor = savedEnv.ambientGroundColor;
        RenderSettings.ambientIntensity = savedEnv.ambientIntensity;
        RenderSettings.reflectionIntensity = savedEnv.reflectionIntensity;
    }

    private Vector3 CalcolaPosizioneDaMuri()
    {
        Vector3 pos = transform.position + transform.forward * 1.5f;

        if (muroRiferimentoX != null && muroRiferimentoY != null)
        {
            Vector3 dirX = GetHorizontalNormal(muroRiferimentoX) * (invertiDirezioneX ? -1f : 1f);
            Vector3 dirY = GetHorizontalNormal(muroRiferimentoY) * (invertiDirezioneY ? -1f : 1f);

            if (Mathf.Abs(Vector3.Dot(dirX, dirY)) > 0.92f)
            {
                dirY = new Vector3(-dirX.z, 0f, dirX.x).normalized;
            }

            Vector3 pX = muroRiferimentoX.position + dirX * distanzaDaMuroX;
            Vector3 pY = muroRiferimentoY.position + dirY * distanzaDaMuroY;

            float ax = pX.x, az = pX.z;
            float bx = dirY.x, bz = dirY.z;
            float cx = pY.x, cz = pY.z;
            float dx = dirX.x, dz = dirX.z;

            float det = bx * (-dz) - bz * (-dx);
            float rhsX = cx - ax;
            float rhsZ = cz - az;

            if (Mathf.Abs(det) > 0.0001f)
            {
                float s = (rhsX * (-dz) - rhsZ * (-dx)) / det;
                pos = new Vector3(ax + s * bx, quotaYAlbero, az + s * bz);
            }
            else
            {
                pos = new Vector3((pX.x + pY.x) * 0.5f, quotaYAlbero, (pX.z + pY.z) * 0.5f);
            }
        }
        else if (muroRiferimentoX != null)
        {
            Vector3 dirX = GetHorizontalNormal(muroRiferimentoX) * (invertiDirezioneX ? -1f : 1f);
            Vector3 pX = muroRiferimentoX.position + dirX * distanzaDaMuroX;
            pos = new Vector3(pX.x, quotaYAlbero, pX.z);
        }
        else if (muroRiferimentoY != null)
        {
            Vector3 dirY = GetHorizontalNormal(muroRiferimentoY) * (invertiDirezioneY ? -1f : 1f);
            Vector3 pY = muroRiferimentoY.position + dirY * distanzaDaMuroY;
            pos = new Vector3(pY.x, quotaYAlbero, pY.z);
        }
        else
        {
            pos.y = quotaYAlbero;
        }

        return pos;
    }

    private Vector3 GetHorizontalNormal(Transform wall)
    {
        Vector3 n = wall.forward;
        n.y = 0f;
        if (n.sqrMagnitude < 0.0001f)
        {
            n = wall.up;
            n.y = 0f;
        }
        if (n.sqrMagnitude < 0.0001f)
        {
            n = Vector3.forward;
        }
        return n.normalized;
    }

    private void CacheLightParents()
    {
        originalLightParents.Clear();
        foreach (Light l in luciSullAlbero)
        {
            if (l != null && !originalLightParents.ContainsKey(l))
            {
                originalLightParents.Add(l, l.transform.parent);
            }
        }
    }

    private void CollegaLuciSullAlbero(Transform treeRoot)
    {
        if (treeRoot == null) return;

        float gScale = Mathf.Max(0.1f, scalaGeneraleAlbero);
        float hMult = Mathf.Max(0.1f, moltiplicatoreAltezzaAlbero) * gScale;
        float wMult = Mathf.Max(0.1f, moltiplicatoreLarghezzaAlbero) * gScale;
        int tiers = Mathf.Max(2, numeroPianiAlbero);
        float totalHeight = (0.55f + (tiers - 1) * 0.35f + 0.55f) * hMult;

        int maxLights = Mathf.Min(3, luciSullAlbero.Count);
        float[] frazioniAltezza = new float[] { 0.32f, 0.58f, 0.82f };
        float[] frazioniRaggio = new float[] { 0.34f, 0.22f, 0.12f };

        for (int i = 0; i < maxLights; i++)
        {
            Light l = luciSullAlbero[i];
            if (l == null) continue;

            if (!originalLightParents.ContainsKey(l))
            {
                originalLightParents.Add(l, l.transform.parent);
            }

            float angolo = i * (Mathf.PI * 2f / 3f);
            float raggio = frazioniRaggio[i] * wMult;
            Vector3 offsetLocale = new Vector3(
                Mathf.Cos(angolo) * raggio,
                frazioniAltezza[i] * totalHeight,
                Mathf.Sin(angolo) * raggio
            );

            l.transform.SetParent(treeRoot, false);
            l.transform.localPosition = offsetLocale;
            l.transform.localRotation = Quaternion.identity;
        }
    }

    private void RestoreLightParents()
    {
        foreach (var kvp in originalLightParents)
        {
            if (kvp.Key != null)
            {
                kvp.Key.transform.SetParent(kvp.Value, true);
            }
        }
    }

    private void EnsureReactiveLightsRegistered()
    {
        foreach (Light l in luciSullAlbero)
        {
            if (l != null && !reactiveLights.Contains(l))
            {
                reactiveLights.Add(l);
            }
        }

        if (hiddenPropRoot != null)
        {
            Light[] childLights = hiddenPropRoot.GetComponentsInChildren<Light>(true);
            foreach (Light l in childLights)
            {
                if (l != null && !reactiveLights.Contains(l))
                {
                    reactiveLights.Add(l);
                }
            }
        }
    }

    private bool IsSpecialLight(Light l)
    {
        return (reactiveLights != null && reactiveLights.Contains(l)) ||
               (luciSullAlbero != null && luciSullAlbero.Contains(l));
    }

    private void CacheSpecialLights()
    {
        savedSpecialLights.Clear();
        HashSet<Light> seen = new HashSet<Light>();

        if (reactiveLights != null)
        {
            foreach (Light l in reactiveLights)
            {
                if (l != null && seen.Add(l))
                {
                    savedSpecialLights.Add(new SavedLightState
                    {
                        light = l,
                        wasLightEnabled = l.enabled,
                        originalIntensity = l.intensity,
                        originalColor = l.color
                    });
                }
            }
        }

        if (luciSullAlbero != null)
        {
            foreach (Light l in luciSullAlbero)
            {
                if (l != null && seen.Add(l))
                {
                    savedSpecialLights.Add(new SavedLightState
                    {
                        light = l,
                        wasLightEnabled = l.enabled,
                        originalIntensity = l.intensity,
                        originalColor = l.color
                    });
                }
            }
        }
    }

    private void SetSpecialLightsActive(bool active)
    {
        HashSet<GameObject> toggledObjects = new HashSet<GameObject>();

        foreach (var entry in savedSpecialLights)
        {
            if (entry.light == null) continue;
            entry.light.enabled = active;
            if (toggledObjects.Add(entry.light.gameObject))
            {
                entry.light.gameObject.SetActive(active);
            }
        }

        if (reactiveLights != null)
        {
            foreach (Light l in reactiveLights)
            {
                if (l == null) continue;
                l.enabled = active;
                if (toggledObjects.Add(l.gameObject))
                {
                    l.gameObject.SetActive(active);
                }
            }
        }

        if (luciSullAlbero != null)
        {
            foreach (Light l in luciSullAlbero)
            {
                if (l == null) continue;
                l.enabled = active;
                if (toggledObjects.Add(l.gameObject))
                {
                    l.gameObject.SetActive(active);
                }
            }
        }
    }

    private void RestoreSpecialLightsVisuals()
    {
        foreach (var entry in savedSpecialLights)
        {
            if (entry.light != null)
            {
                entry.light.intensity = entry.originalIntensity;
                entry.light.color = entry.originalColor;
            }
        }
    }

    private void CacheSceneLights()
    {
        savedSceneLights.Clear();
        Light[] allLights = FindObjectsOfType<Light>(true);
        foreach (Light l in allLights)
        {
            if (l == null) continue;
            if (IsSpecialLight(l)) continue;

            savedSceneLights.Add(new SavedLightState
            {
                light = l,
                wasLightEnabled = l.enabled,
                originalIntensity = l.intensity,
                originalColor = l.color
            });
        }
    }

    private void SetSceneLightsEnabled(bool enabled)
    {
        foreach (var entry in savedSceneLights)
        {
            if (entry.light != null)
            {
                entry.light.enabled = enabled;
            }
        }
    }

    private void RestoreSceneLights()
    {
        foreach (var entry in savedSceneLights)
        {
            if (entry.light != null)
            {
                entry.light.enabled = entry.wasLightEnabled;
                entry.light.intensity = entry.originalIntensity;
                entry.light.color = entry.originalColor;
            }
        }
    }

    private void CacheRobotJoints()
    {
        initialJointLocalRotations.Clear();
        foreach (var j in robotJoints)
        {
            if (j.joint != null && !initialJointLocalRotations.ContainsKey(j.joint))
            {
                initialJointLocalRotations.Add(j.joint, j.joint.localRotation);
            }
        }
    }

    private void RestoreRobotJoints()
    {
        foreach (var kvp in initialJointLocalRotations)
        {
            if (kvp.Key != null)
            {
                kvp.Key.localRotation = kvp.Value;
            }
        }
    }

    private float ComputeMusicEnergy()
    {
        if (musicSource == null || !musicSource.isPlaying)
        {
            return 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.PI * 2f * beatFrequencyHz);
        }

        musicSource.GetSpectrumData(spectrumBuffer, 0, FFTWindow.BlackmanHarris);

        float sum = 0f;
        int bins = Mathf.Min(24, spectrumBuffer.Length);
        for (int i = 0; i < bins; i++)
        {
            sum += spectrumBuffer[i];
        }

        float raw = Mathf.Clamp01((sum / bins) * beatSensitivity);
        return Mathf.Lerp(currentAudioEnergy, raw, Time.deltaTime * 18f);
    }

    private void UpdateReactiveLights(float energy)
    {
        if (reactiveLights.Count == 0) return;

        colorTimer += Time.deltaTime * (1.5f + energy * 5f);
        if (colorTimer >= 1f)
        {
            colorTimer = 0f;
            if (partyColors != null && partyColors.Length > 0)
            {
                colorIndex = (colorIndex + 1) % partyColors.Length;
            }
        }

        Color targetCol = (partyColors != null && partyColors.Length > 0) ? partyColors[colorIndex] : Color.white;

        for (int i = 0; i < reactiveLights.Count; i++)
        {
            Light l = reactiveLights[i];
            if (l == null) continue;

            float pulse = Mathf.Clamp01(energy * (0.75f + 0.25f * Mathf.Sin(Time.time * 12f + i)));
            float inst = Mathf.Lerp(minReactiveIntensity, maxReactiveIntensity, pulse);

            l.intensity = Mathf.Lerp(l.intensity, inst, Time.deltaTime * lightSmoothSpeed);
            l.color = Color.Lerp(l.color, targetCol, Time.deltaTime * lightSmoothSpeed * 0.5f);
        }
    }

    private void UpdateRobotDance(float energy)
    {
        float punch = Mathf.Pow(Mathf.Clamp01(energy), 0.7f);

        for (int i = 0; i < robotJoints.Count; i++)
        {
            JointBeatConfig cfg = robotJoints[i];
            if (cfg.joint == null) continue;
            if (!initialJointLocalRotations.TryGetValue(cfg.joint, out Quaternion baseRot)) continue;

            float wave = Mathf.Sin(Time.time * Mathf.PI * 2f * beatFrequencyHz + cfg.phaseOffset);
            float mod = wave * (0.35f + 0.85f * punch) * danceMasterAmplitude;

            Quaternion offsetRot = Quaternion.Euler(cfg.eulerAmplitude * mod);
            cfg.joint.localRotation = Quaternion.Slerp(
                cfg.joint.localRotation,
                baseRot * offsetRot,
                Time.deltaTime * danceSmoothSpeed
            );
        }
    }

    private Mesh CreateConeMesh(int segments = 24, float radius = 0.5f, float height = 1.0f)
    {
        Mesh mesh = new Mesh();
        mesh.name = "ProceduralCone";

        List<Vector3> vertices = new List<Vector3>();
        List<int> triangles = new List<int>();

        Vector3 apex = new Vector3(0f, height, 0f);
        Vector3 baseCenter = Vector3.zero;

        int apexIndex = 0;
        vertices.Add(apex);

        int baseStartIndex = 1;
        for (int i = 0; i <= segments; i++)
        {
            float angle = (i / (float)segments) * Mathf.PI * 2f;
            vertices.Add(new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
        }

        int centerIndex = vertices.Count;
        vertices.Add(baseCenter);

        for (int i = 0; i < segments; i++)
        {
            int a = baseStartIndex + i;
            int b = baseStartIndex + i + 1;

            triangles.Add(apexIndex);
            triangles.Add(b);
            triangles.Add(a);

            triangles.Add(centerIndex);
            triangles.Add(a);
            triangles.Add(b);
        }

        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private GameObject BuildDisguisedTreeRig(Vector3 position)
    {
        float gScale = Mathf.Max(0.1f, scalaGeneraleAlbero);
        float hMult = Mathf.Max(0.1f, moltiplicatoreAltezzaAlbero) * gScale;
        float wMult = Mathf.Max(0.1f, moltiplicatoreLarghezzaAlbero) * gScale;
        int tiers = Mathf.Max(2, numeroPianiAlbero);

        GameObject root = new GameObject("Env_Calibration_Node_99");
        root.transform.SetPositionAndRotation(position, Quaternion.identity);

        float trunkHeight = 0.25f * hMult;
        GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        trunk.name = "Base_Post_A";
        trunk.transform.SetParent(root.transform, false);
        trunk.transform.localScale = new Vector3(0.14f * wMult, trunkHeight, 0.14f * wMult);
        trunk.transform.localPosition = new Vector3(0f, trunkHeight, 0f);

        Material treeMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        treeMat.color = new Color(0.08f, 0.42f, 0.18f);

        float stepY = 0.35f * hMult;
        float coneHeight = 0.55f * hMult;
        float startY = 0.55f * hMult;

        for (int tier = 0; tier < tiers; tier++)
        {
            GameObject coneObj = new GameObject($"Tier_Cap_{tier}");
            coneObj.transform.SetParent(root.transform, false);

            float progress = (tiers > 1) ? (tier / (float)(tiers - 1)) : 0f;
            float baseWidth = Mathf.Lerp(0.95f, 0.35f, progress) * wMult;

            coneObj.transform.localScale = new Vector3(baseWidth, coneHeight, baseWidth);
            coneObj.transform.localPosition = new Vector3(0f, startY + tier * stepY, 0f);

            MeshFilter mf = coneObj.AddComponent<MeshFilter>();
            mf.sharedMesh = CreateConeMesh(24, 0.5f, 1.0f);

            MeshRenderer mr = coneObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = treeMat;
        }

        return root;
    }
}