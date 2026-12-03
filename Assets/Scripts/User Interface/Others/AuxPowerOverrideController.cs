using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.XR.Interaction.Toolkit;

[RequireComponent(typeof(AudioSource))]
public class AuxPowerOverrideController : MonoBehaviour
{
    [Header("Distanza Interazione Scatola")]
    [Tooltip("Distanza massima in metri da cui è possibile cliccare o attivare la scatola")]
    public float maxInteractionDistance = 1.5f;
    [Tooltip("Opzionale: trascina qui la testa del giocatore (Main Camera) o la mano. Se vuoto usa Camera.main.")]
    public Transform playerReference;

    [Header("Effetto Blackout Iniziale")]
    [Tooltip("Secondi di buio totale prima che si accendano albero, luci e musica")]
    public float blackoutDuration = 2.0f;

    [Header("Audio & Sincronizzazione")]
    public AudioClip christmasMusic;
    [Range(0f, 1f)]
    public float volume = 0.7f;
    [Range(1f, 50f)]
    public float beatSensitivity = 18f;

    [Header("Buio Ambientale & Luci della Stanza")]
    [Tooltip("Abbassa la luce ambientale globale (Skybox/Environment) per rendere la stanza davvero buia")]
    [Range(0f, 1f)]
    public float christmasAmbientIntensity = 0.05f;

    [Tooltip("Luci principali della stanza che si spengono quando parte il Natale")]
    public Light[] roomLightsToTurnOff;
    [Range(0f, 0.5f)]
    public float dimmedRoomIntensity = 0f;

    [Tooltip("Luci della stanza che normalmente sono SPENTE e si accendono/pulsano solo col Natale")]
    public Light[] roomLightsToPulse;
    public bool colorCycleRoomLights = true;
    public float pulseMinIntensity = 0.2f;
    public float pulseMaxIntensity = 1.8f;

    [Header("Posizione, Albero & Intensità Lucine")]
    public Transform treeSpawnPoint;
    public float treeHeight = 2.8f;
    public int lightBulbsCount = 50;
    [Range(0.05f, 1.5f)]
    public float treeLightMaxIntensity = 0.45f;
    [Range(0.5f, 3.0f)]
    public float treeLightRange = 1.4f;
    public bool useURP = true;

    [Header("Pacchi Regalo")]
    public bool generateGifts = true;
    public int giftCount = 6;

    [Header("Feedback Tasto sulla Scatola")]
    public Vector3 pressedOffset = new Vector3(0f, -0.015f, 0f);
    public float vrCooldown = 0.5f;

    private AudioSource audioSource;
    private GameObject treeRoot;
    private List<Renderer> lightRenderers = new List<Renderer>();
    private List<Color> lightColors = new List<Color>();
    private List<Light> treePointLights = new List<Light>();

    private float[] originalOffLightIntensities;
    private Color[] originalPulseLightColors;
    private float originalAmbientIntensity;
    private float originalReflectionIntensity;

    private bool isChristmasActive = false;
    private bool isTransitioning = false;
    private Vector3 initialButtonPos;
    private float lastTriggerTime = -1f;

    private float[] spectrumData = new float[64];
    private float currentBeatIntensity = 0f;
    private int colorStepIndex = 0;
    private float lastBeatPeakTime = 0f;

    private readonly Color[] partyPalette = {
        Color.red,
        Color.green,
        new Color(0.1f, 0.5f, 1f),   // Blu elettrico
        new Color(1f, 0.8f, 0.1f),   // Oro caldo
        new Color(0.9f, 0.1f, 0.8f), // Magenta
        Color.cyan
    };

    void Start()
    {
        initialButtonPos = transform.localPosition;
        if (playerReference == null && Camera.main != null)
            playerReference = Camera.main.transform;

        SetupAudio();
        SaveRoomInitialState();
        BuildProceduralTree();

        // Stato normale iniziale: albero nascosto e tutte le luci natalizie spente
        treeRoot.SetActive(false);
        SetRoomPulseLightsState(false);
    }

    void Update()
    {
        if (!isChristmasActive || isTransitioning) return;

        AnalyzeAudioSpectrum();
        AnimateLightsToMusic();
    }

    void SetupAudio()
    {
        audioSource = GetComponent<AudioSource>();
        audioSource.clip = christmasMusic;
        audioSource.volume = volume;
        audioSource.loop = true;
        audioSource.playOnAwake = false;
    }

    void SaveRoomInitialState()
    {
        originalAmbientIntensity = RenderSettings.ambientIntensity;
        originalReflectionIntensity = RenderSettings.reflectionIntensity;

        if (roomLightsToTurnOff != null && roomLightsToTurnOff.Length > 0)
        {
            originalOffLightIntensities = new float[roomLightsToTurnOff.Length];
            for (int i = 0; i < roomLightsToTurnOff.Length; i++)
            {
                if (roomLightsToTurnOff[i] != null)
                    originalOffLightIntensities[i] = roomLightsToTurnOff[i].intensity;
            }
        }

        if (roomLightsToPulse != null && roomLightsToPulse.Length > 0)
        {
            originalPulseLightColors = new Color[roomLightsToPulse.Length];
            for (int i = 0; i < roomLightsToPulse.Length; i++)
            {
                if (roomLightsToPulse[i] != null)
                    originalPulseLightColors[i] = roomLightsToPulse[i].color;
            }
        }
    }

    // Controlla se l'utente o il controller sono entro la distanza consentita
    bool IsWithinInteractionDistance(Transform interactorTransform = null)
    {
        Transform targetToCheck = interactorTransform != null ? interactorTransform : playerReference;
        if (targetToCheck == null) return true; // Se non trova riferimenti, permette il click

        float distance = Vector3.Distance(transform.position, targetToCheck.position);
        return distance <= maxInteractionDistance;
    }

    /// <summary>
    /// Chiamato dall'evento Select Entered di XR Simple Interactable (passando opzionalmente SelectEnterEventArgs)
    /// </summary>
    public void ToggleOverride()
    {
        if (!IsWithinInteractionDistance()) return;
        ExecuteToggle();
    }

    // Overload dedicato per XR Interaction Toolkit: verifica la distanza esatta del controller che ha cliccato
    public void ToggleOverrideFromXR(SelectEnterEventArgs args)
    {
        Transform controllerTransform = args.interactorObject != null ? args.interactorObject.transform : null;
        if (!IsWithinInteractionDistance(controllerTransform)) return;
        ExecuteToggle();
    }

    void ExecuteToggle()
    {
        if (isTransitioning) return;
        if (Time.time - lastTriggerTime < vrCooldown) return;
        lastTriggerTime = Time.time;

        isChristmasActive = !isChristmasActive;
        transform.localPosition = isChristmasActive ? initialButtonPos + pressedOffset : initialButtonPos;

        if (isChristmasActive)
        {
            StartCoroutine(ActivateChristmasSequence());
        }
        else
        {
            DeactivateChristmasMode();
        }
    }

    IEnumerator ActivateChristmasSequence()
    {
        isTransitioning = true;

        // 1. Blackout totale
        RenderSettings.ambientIntensity = 0f;
        RenderSettings.reflectionIntensity = 0f;
        SetRoomOffLights(false, 0f);
        SetRoomPulseLightsState(false);
        treeRoot.SetActive(false);

        if (blackoutDuration > 0f)
        {
            yield return new WaitForSeconds(blackoutDuration);
        }

        // 2. Riaccensione natalizia
        RenderSettings.ambientIntensity = christmasAmbientIntensity;
        RenderSettings.reflectionIntensity = christmasAmbientIntensity;
        SetRoomOffLights(false, dimmedRoomIntensity);
        SetRoomPulseLightsState(true);
        treeRoot.SetActive(true);

        if (christmasMusic != null)
            audioSource.Play();

        isTransitioning = false;
    }

    void DeactivateChristmasMode()
    {
        StopAllCoroutines();
        isTransitioning = false;

        // Ripristina la stanza normale e rispegne completamente le luci natalizie
        RenderSettings.ambientIntensity = originalAmbientIntensity;
        RenderSettings.reflectionIntensity = originalReflectionIntensity;
        SetRoomOffLights(true, 0f);
        SetRoomPulseLightsState(false);

        treeRoot.SetActive(false);
        audioSource.Stop();
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player") || other.name.Contains("Controller") || other.name.Contains("Hand"))
        {
            if (IsWithinInteractionDistance(other.transform))
                ExecuteToggle();
        }
    }

    void OnMouseDown()
    {
        if (IsWithinInteractionDistance())
            ExecuteToggle();
    }

    void SetRoomOffLights(bool turnOn, float offIntensity)
    {
        if (roomLightsToTurnOff == null) return;
        for (int i = 0; i < roomLightsToTurnOff.Length; i++)
        {
            if (roomLightsToTurnOff[i] != null)
                roomLightsToTurnOff[i].intensity = turnOn ? originalOffLightIntensities[i] : offIntensity;
        }
    }

    void SetRoomPulseLightsState(bool enabledState)
    {
        if (roomLightsToPulse == null) return;
        for (int i = 0; i < roomLightsToPulse.Length; i++)
        {
            if (roomLightsToPulse[i] != null)
            {
                roomLightsToPulse[i].enabled = enabledState;
                if (!enabledState)
                {
                    roomLightsToPulse[i].intensity = 0f;
                    roomLightsToPulse[i].color = originalPulseLightColors[i];
                }
            }
        }
    }

    void AnalyzeAudioSpectrum()
    {
        if (!audioSource.isPlaying) return;

        audioSource.GetSpectrumData(spectrumData, 0, FFTWindow.BlackmanHarris);

        float bassEnergy = 0f;
        for (int i = 0; i < 6; i++)
            bassEnergy += spectrumData[i];

        float targetIntensity = Mathf.Clamp01(bassEnergy * beatSensitivity);

        if (targetIntensity > 0.65f && currentBeatIntensity <= 0.65f && (Time.time - lastBeatPeakTime > 0.25f))
        {
            colorStepIndex = (colorStepIndex + 1) % partyPalette.Length;
            lastBeatPeakTime = Time.time;
        }

        currentBeatIntensity = Mathf.Lerp(currentBeatIntensity, targetIntensity, Time.deltaTime * 15f);
    }

    void AnimateLightsToMusic()
    {
        for (int i = 0; i < lightRenderers.Count; i++)
        {
            float shimmer = (i % 2 == 0) ? currentBeatIntensity : (1f - currentBeatIntensity * 0.4f) * currentBeatIntensity;
            float emissionStrength = Mathf.Lerp(0.4f, 2.2f, shimmer);
            lightRenderers[i].material.SetColor("_EmissionColor", lightColors[i] * emissionStrength);
        }

        for (int i = 0; i < treePointLights.Count; i++)
        {
            treePointLights[i].range = treeLightRange;
            treePointLights[i].intensity = Mathf.Lerp(treeLightMaxIntensity * 0.2f, treeLightMaxIntensity, currentBeatIntensity);
        }

        if (roomLightsToPulse != null)
        {
            for (int i = 0; i < roomLightsToPulse.Length; i++)
            {
                if (roomLightsToPulse[i] != null && roomLightsToPulse[i].enabled)
                {
                    roomLightsToPulse[i].intensity = Mathf.Lerp(pulseMinIntensity, pulseMaxIntensity, currentBeatIntensity);

                    if (colorCycleRoomLights)
                    {
                        Color targetColor = partyPalette[(colorStepIndex + i) % partyPalette.Length];
                        roomLightsToPulse[i].color = Color.Lerp(roomLightsToPulse[i].color, targetColor, Time.deltaTime * 10f);
                    }
                }
            }
        }
    }

    void BuildProceduralTree()
    {
        Transform spawnParent = treeSpawnPoint != null ? treeSpawnPoint : this.transform;

        treeRoot = new GameObject("ProceduralChristmasTree");
        treeRoot.transform.SetParent(spawnParent);
        treeRoot.transform.localPosition = Vector3.zero;
        treeRoot.transform.localRotation = Quaternion.identity;

        string litShader = useURP ? "Universal Render Pipeline/Lit" : "Standard";

        // 1. Tronco
        GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        trunk.name = "Trunk";
        trunk.transform.SetParent(treeRoot.transform);
        float trunkHeight = treeHeight * 0.16f;
        trunk.transform.localPosition = new Vector3(0, trunkHeight / 2f, 0);
        trunk.transform.localScale = new Vector3(treeHeight * 0.1f, trunkHeight / 2f, treeHeight * 0.1f);
        Destroy(trunk.GetComponent<Collider>());

        Material trunkMat = new Material(Shader.Find(litShader));
        trunkMat.color = new Color(0.25f, 0.14f, 0.06f);
        trunkMat.SetFloat("_Smoothness", 0.1f);
        trunk.GetComponent<Renderer>().material = trunkMat;

        // 2. Chioma conica a 5 balze sovrapposte
        int tiers = 5;
        Material foliageMat = new Material(Shader.Find(litShader));
        foliageMat.color = new Color(0.05f, 0.28f, 0.1f);
        foliageMat.SetFloat("_Smoothness", 0.15f);

        float foliageStartY = trunkHeight * 0.85f;
        float foliageTotalHeight = treeHeight - foliageStartY;
        float baseMaxRadius = treeHeight * 0.36f;

        for (int i = 0; i < tiers; i++)
        {
            float t = (float)i / tiers;
            float tierBottomY = foliageStartY + (foliageTotalHeight * t * 0.85f);
            float tierHeight = (foliageTotalHeight / tiers) * 1.45f;
            float bottomRadius = Mathf.Lerp(baseMaxRadius, treeHeight * 0.08f, t);
            float topRadius = (i == tiers - 1) ? 0.005f : bottomRadius * 0.22f;

            GameObject coneTier = new GameObject($"FoliageCone_{i}");
            coneTier.transform.SetParent(treeRoot.transform);
            coneTier.transform.localPosition = new Vector3(0, tierBottomY, 0);

            MeshFilter mf = coneTier.AddComponent<MeshFilter>();
            MeshRenderer mr = coneTier.AddComponent<MeshRenderer>();
            mf.mesh = CreateConeMesh(bottomRadius, topRadius, tierHeight, 24);
            mr.material = foliageMat;
        }

        // 3. Puntale luminoso
        GameObject star = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        star.name = "StarTopper";
        star.transform.SetParent(treeRoot.transform);
        star.transform.localPosition = new Vector3(0, treeHeight + 0.04f, 0);
        star.transform.localScale = Vector3.one * (treeHeight * 0.075f);
        Destroy(star.GetComponent<Collider>());

        Material starMat = new Material(Shader.Find(litShader));
        starMat.color = new Color(1f, 0.9f, 0.2f);
        starMat.EnableKeyword("_EMISSION");
        starMat.SetColor("_EmissionColor", new Color(1f, 0.85f, 0.1f) * 2.0f);
        star.GetComponent<Renderer>().material = starMat;

        // 4. Spirale di lucine colorate sull'albero
        Color[] palette = { Color.red, Color.yellow, Color.cyan, Color.green, new Color(1f, 0.45f, 0f) };

        for (int i = 0; i < lightBulbsCount; i++)
        {
            float t = (float)i / lightBulbsCount;
            float angle = t * Mathf.PI * 12f;
            float y = Mathf.Lerp(foliageStartY + 0.05f, treeHeight - 0.08f, t);

            float heightRatio = (y - foliageStartY) / foliageTotalHeight;
            float coneRadiusAtY = Mathf.Lerp(baseMaxRadius * 0.95f, 0.03f, heightRatio);

            Vector3 bulbPos = new Vector3(Mathf.Cos(angle) * coneRadiusAtY, y, Mathf.Sin(angle) * coneRadiusAtY);

            GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = $"LightBulb_{i}";
            bulb.transform.SetParent(treeRoot.transform);
            bulb.transform.localPosition = bulbPos;
            bulb.transform.localScale = Vector3.one * (treeHeight * 0.022f);
            Destroy(bulb.GetComponent<Collider>());

            Color chosenColor = palette[i % palette.Length];
            Material bulbMat = new Material(Shader.Find(litShader));
            bulbMat.color = chosenColor;
            bulbMat.EnableKeyword("_EMISSION");
            bulbMat.SetColor("_EmissionColor", chosenColor * 1.8f);

            Renderer rend = bulb.GetComponent<Renderer>();
            rend.material = bulbMat;
            lightRenderers.Add(rend);
            lightColors.Add(chosenColor);

            if (i % 10 == 0)
            {
                Light ptLight = bulb.AddComponent<Light>();
                ptLight.type = LightType.Point;
                ptLight.color = chosenColor;
                ptLight.range = treeLightRange;
                ptLight.intensity = treeLightMaxIntensity;
                treePointLights.Add(ptLight);
            }
        }

        // 5. Pacchi regalo
        if (generateGifts)
            BuildGiftBoxes();
    }

    Mesh CreateConeMesh(float bottomRadius, float topRadius, float height, int segments)
    {
        Mesh mesh = new Mesh();
        int vertexCount = (segments + 1) * 2 + 1;
        Vector3[] vertices = new Vector3[vertexCount];
        List<int> triangles = new List<int>();

        for (int i = 0; i <= segments; i++)
        {
            float angle = ((float)i / segments) * Mathf.PI * 2f;
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);

            vertices[i] = new Vector3(cos * bottomRadius, 0f, sin * bottomRadius);
            vertices[i + segments + 1] = new Vector3(cos * topRadius, height, sin * topRadius);
        }

        int bottomCenterIndex = vertexCount - 1;
        vertices[bottomCenterIndex] = Vector3.zero;

        for (int i = 0; i < segments; i++)
        {
            int b0 = i;
            int b1 = i + 1;
            int t0 = i + segments + 1;
            int t1 = i + segments + 2;

            triangles.Add(b0);
            triangles.Add(t0);
            triangles.Add(t1);

            triangles.Add(b0);
            triangles.Add(t1);
            triangles.Add(b1);

            triangles.Add(bottomCenterIndex);
            triangles.Add(b0);
            triangles.Add(b1);
        }

        mesh.vertices = vertices;
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateNormals();
        return mesh;
    }

    void BuildGiftBoxes()
    {
        GameObject giftsRoot = new GameObject("ProceduralGifts");
        giftsRoot.transform.SetParent(treeRoot.transform);
        giftsRoot.transform.localPosition = Vector3.zero;
        giftsRoot.transform.localRotation = Quaternion.identity;

        string litShader = useURP ? "Universal Render Pipeline/Lit" : "Standard";

        Color[] boxColors = {
            new Color(0.75f, 0.1f, 0.12f),
            new Color(0.1f, 0.45f, 0.2f),
            new Color(0.12f, 0.25f, 0.65f),
            new Color(0.85f, 0.75f, 0.65f),
            new Color(0.55f, 0.15f, 0.55f)
        };

        Color[] ribbonColors = {
            new Color(0.95f, 0.8f, 0.2f),
            Color.white,
            new Color(0.85f, 0.1f, 0.1f),
            new Color(0.85f, 0.85f, 0.9f)
        };

        float minRadius = treeHeight * 0.12f;
        float maxRadius = treeHeight * 0.32f;

        for (int i = 0; i < giftCount; i++)
        {
            float baseAngle = ((float)i / giftCount) * Mathf.PI * 2f;
            float angle = baseAngle + Random.Range(-0.25f, 0.25f);
            float dist = Random.Range(minRadius, maxRadius);

            float scaleFactor = treeHeight / 2.8f;
            Vector3 boxSize = new Vector3(
                Random.Range(0.22f, 0.42f) * scaleFactor,
                Random.Range(0.16f, 0.34f) * scaleFactor,
                Random.Range(0.22f, 0.42f) * scaleFactor
            );

            GameObject giftObj = new GameObject($"GiftBox_{i}");
            giftObj.transform.SetParent(giftsRoot.transform);
            giftObj.transform.localPosition = new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
            giftObj.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Box";
            box.transform.SetParent(giftObj.transform);
            box.transform.localPosition = new Vector3(0f, boxSize.y / 2f, 0f);
            box.transform.localScale = boxSize;
            Destroy(box.GetComponent<Collider>());

            Material boxMat = new Material(Shader.Find(litShader));
            boxMat.color = boxColors[i % boxColors.Length];
            boxMat.SetFloat("_Smoothness", 0.2f);
            box.GetComponent<Renderer>().material = boxMat;

            Material ribbonMat = new Material(Shader.Find(litShader));
            ribbonMat.color = ribbonColors[i % ribbonColors.Length];
            ribbonMat.SetFloat("_Metallic", 0.5f);
            ribbonMat.SetFloat("_Smoothness", 0.7f);

            float ribbonWidth = Mathf.Min(boxSize.x, boxSize.z) * 0.16f;
            float ribbonThickness = 0.008f * scaleFactor;

            GameObject ribbonX = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ribbonX.name = "RibbonX";
            ribbonX.transform.SetParent(giftObj.transform);
            ribbonX.transform.localPosition = new Vector3(0f, boxSize.y / 2f, 0f);
            ribbonX.transform.localScale = new Vector3(boxSize.x + ribbonThickness, boxSize.y + ribbonThickness, ribbonWidth);
            Destroy(ribbonX.GetComponent<Collider>());
            ribbonX.GetComponent<Renderer>().material = ribbonMat;

            GameObject ribbonZ = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ribbonZ.name = "RibbonZ";
            ribbonZ.transform.SetParent(giftObj.transform);
            ribbonZ.transform.localPosition = new Vector3(0f, boxSize.y / 2f, 0f);
            ribbonZ.transform.localScale = new Vector3(ribbonWidth, boxSize.y + ribbonThickness, boxSize.z + ribbonThickness);
            Destroy(ribbonZ.GetComponent<Collider>());
            ribbonZ.GetComponent<Renderer>().material = ribbonMat;

            float bowY = boxSize.y + ribbonThickness;
            for (int b = -1; b <= 1; b += 2)
            {
                GameObject loop = GameObject.CreatePrimitive(PrimitiveType.Cube);
                loop.name = "BowLoop";
                loop.transform.SetParent(giftObj.transform);
                loop.transform.localPosition = new Vector3(b * ribbonWidth * 0.6f, bowY + ribbonWidth * 0.35f, 0f);
                loop.transform.localRotation = Quaternion.Euler(0f, 0f, -b * 28f);
                loop.transform.localScale = new Vector3(ribbonWidth * 1.4f, ribbonWidth * 0.5f, ribbonWidth * 0.9f);
                Destroy(loop.GetComponent<Collider>());
                loop.GetComponent<Renderer>().material = ribbonMat;
            }
        }
    }

    // Visualizza nell'Editor un cerchio giallo attorno alla scatola per regolare a occhio la distanza di attivazione
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, maxInteractionDistance);
    }
}