using System.Collections.Generic;
using UnityEngine;

public class RadialCapsuleCarousel : MonoBehaviour
{
    [Header("Ancoraggio Controller Sinistro")]
    [Tooltip("Trascina qui il Transform del Controller Sinistro (es. LeftHand Controller)")]
    public Transform leftControllerAnchor;
    [Tooltip("Altezza sopra il controller sinistro (in metri, es. 0.12)")]
    public float heightAboveController = 0.12f;
    [Tooltip("Raggio dell'anello attorno al controller sinistro (in metri, es. 0.16)")]
    public float radius = 0.16f;
    [Tooltip("Scala generale delle miniature sul controller (es. 0.35)")]
    public float miniCapsuleScale = 0.35f;

    [Header("Dati Capsule (inserisci le 7 capsule)")]
    public List<CapsuleData> capsules = new List<CapsuleData>();

    [Header("Rotazione & Evidenziazione Selezione")]
    [Range(60f, 360f)]
    public float arcAngle = 360f;
    public float ringSmoothSpeed = 8f;
    public float continuousOrbitSpeed = 25f;
    public float selfSpinSpeed = 45f;
    [Tooltip("Ingrandimento della capsula selezionata")]
    public float selectedScaleMultiplier = 2.2f;
    [Tooltip("Riduzione delle capsule NON selezionate per far risaltare quella scelta")]
    public float unselectedScaleMultiplier = 0.75f;

    [Header("Audio Scorrimento (Opzionale)")]
    public AudioSource wheelAudioSource;
    public AudioClip wheelTickClip;
    public float degreesPerTick = 25f;
    [Range(0f, 1f)]
    public float tickVolume = 0.35f;

    [Header("Riferimenti UI & PEETA")]
    public CapsuleCatalogUI catalogUI;
    public PeetaDirector peetaDirector;

    private List<Transform> spawnedSlots = new List<Transform>();
    private List<Vector3> baseScales = new List<Vector3>();
    private int selectedIndex = -1;
    private float currentRingAngle = 0f;
    private float targetRingAngle = 0f;
    private float lastTickAngle = 0f;
    private bool isVisible = true;
    private bool isOrbitingContinuously = true;

    void Start()
    {
        if (wheelAudioSource == null)
        {
            wheelAudioSource = GetComponent<AudioSource>();
            if (wheelAudioSource == null) wheelAudioSource = gameObject.AddComponent<AudioSource>();
            wheelAudioSource.playOnAwake = false;
        }
        BuildCarousel();
        ShowAllOrbiting();
    }

    public void BuildCarousel()
    {
        foreach (Transform child in transform)
        {
            Destroy(child.gameObject);
        }
        spawnedSlots.Clear();
        baseScales.Clear();

        if (capsules == null || capsules.Count == 0) return;

        for (int i = 0; i < capsules.Count; i++)
        {
            CapsuleData data = capsules[i];
            if (data == null || data.prefab3D == null) continue;

            GameObject slot = new GameObject($"Slot_{data.capsuleName}");
            slot.transform.SetParent(transform, false);
            slot.transform.localScale = Vector3.one * miniCapsuleScale;

            GameObject instance = Instantiate(data.prefab3D, slot.transform);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;

            // Collider dimensionato per il raggio del controller destro
            SphereCollider col = slot.GetComponent<SphereCollider>();
            if (col == null) col = slot.AddComponent<SphereCollider>();
            col.radius = 0.15f;

            CapsuleItemInteractable interactable = slot.GetComponent<CapsuleItemInteractable>();
            if (interactable == null) interactable = slot.AddComponent<CapsuleItemInteractable>();
            interactable.Setup(i, this);

            spawnedSlots.Add(slot.transform);
            baseScales.Add(slot.transform.localScale);
        }
    }

    void LateUpdate()
    {
        // Segue continuamente il controller sinistro mantenendosi orizzontale
        if (leftControllerAnchor != null)
        {
            transform.position = leftControllerAnchor.position + Vector3.up * heightAboveController;
            Vector3 flatForward = leftControllerAnchor.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(flatForward);
        }
    }

    void Update()
    {
        if (!isVisible || spawnedSlots.Count == 0) return;

        if (isOrbitingContinuously)
        {
            currentRingAngle = (currentRingAngle + continuousOrbitSpeed * Time.deltaTime) % 360f;
        }
        else
        {
            currentRingAngle = Mathf.LerpAngle(currentRingAngle, targetRingAngle, Time.deltaTime * ringSmoothSpeed);

            if (Mathf.Abs(Mathf.DeltaAngle(lastTickAngle, currentRingAngle)) >= degreesPerTick)
            {
                lastTickAngle = currentRingAngle;
                PlayWheelTick();
            }
        }

        PositionSlots(currentRingAngle);
    }

    private void PlayWheelTick()
    {
        if (wheelAudioSource != null && wheelTickClip != null)
        {
            wheelAudioSource.pitch = Random.Range(0.95f, 1.05f);
            wheelAudioSource.PlayOneShot(wheelTickClip, tickVolume);
        }
    }

    private void PositionSlots(float ringOffsetDeg)
    {
        int count = spawnedSlots.Count;
        float stepDeg = (arcAngle >= 359f) ? (360f / count) : (arcAngle / Mathf.Max(1, count - 1));

        for (int i = 0; i < count; i++)
        {
            float baseDeg = (arcAngle >= 359f) ? (i * stepDeg) : (-arcAngle * 0.5f + i * stepDeg);
            float finalRad = (baseDeg + ringOffsetDeg) * Mathf.Deg2Rad;

            Vector3 localPos = new Vector3(
                Mathf.Sin(finalRad) * radius,
                0f,
                Mathf.Cos(finalRad) * radius
            );
            spawnedSlots[i].localPosition = localPos;
            spawnedSlots[i].Rotate(Vector3.up, selfSpinSpeed * Time.deltaTime, Space.Self);

            // Contrasto scala: se una capsula è selezionata diventa 2.2x, le altre 0.75x
            float targetMult = 1f;
            if (!isOrbitingContinuously && selectedIndex >= 0)
            {
                targetMult = (i == selectedIndex) ? selectedScaleMultiplier : unselectedScaleMultiplier;
            }

            Vector3 desiredScale = baseScales[i] * targetMult;
            spawnedSlots[i].localScale = Vector3.Lerp(spawnedSlots[i].localScale, desiredScale, Time.deltaTime * 10f);
        }
    }

    // --- SELEZIONE DA CONTROLLER VR ---
    public void OnCapsuleClicked(int index)
    {
        if (index < 0 || index >= spawnedSlots.Count) return;

        FocusCapsuleByIndex(index);

        if (peetaDirector != null && capsules[index] != null)
        {
            peetaDirector.NotifyCapsuleSelectedFromController(capsules[index].capsuleName);
        }
    }

    // --- METODI CHIAMATI DA PEETA (VOCE) ---
    public void ShowAllOrbiting()
    {
        isVisible = true;
        isOrbitingContinuously = true;
        selectedIndex = -1;

        foreach (var slot in spawnedSlots)
            slot.gameObject.SetActive(true);

        if (catalogUI != null)
            catalogUI.HideDetails();
    }

    public void FocusCapsuleByName(string capsuleName)
    {
        int foundIndex = -1;
        for (int i = 0; i < capsules.Count; i++)
        {
            if (capsules[i] != null && capsules[i].capsuleName.ToLower().Contains(capsuleName.ToLower()))
            {
                foundIndex = i;
                break;
            }
        }

        if (foundIndex >= 0)
            FocusCapsuleByIndex(foundIndex);
    }

    public void FocusCapsuleByIndex(int index)
    {
        if (index < 0 || index >= spawnedSlots.Count) return;

        isVisible = true;
        isOrbitingContinuously = false;
        selectedIndex = index;
        lastTickAngle = currentRingAngle;

        foreach (var slot in spawnedSlots)
            slot.gameObject.SetActive(true);

        // Porta la capsula selezionata sul lato del carosello rivolto verso gli occhi dell'utente
        float camAngleDeg = 0f;
        if (Camera.main != null)
        {
            Vector3 toCamWorld = Camera.main.transform.position - transform.position;
            toCamWorld.y = 0f;
            if (toCamWorld.sqrMagnitude > 0.001f)
            {
                Vector3 toCamLocal = transform.InverseTransformDirection(toCamWorld.normalized);
                camAngleDeg = Mathf.Atan2(toCamLocal.x, toCamLocal.z) * Mathf.Rad2Deg;
            }
        }

        int count = spawnedSlots.Count;
        float stepDeg = (arcAngle >= 359f) ? (360f / count) : (arcAngle / Mathf.Max(1, count - 1));
        float selectedBaseDeg = (arcAngle >= 359f) ? (selectedIndex * stepDeg) : (-arcAngle * 0.5f + selectedIndex * stepDeg);
        targetRingAngle = camAngleDeg - selectedBaseDeg;

        if (catalogUI != null)
            catalogUI.ShowDetails(capsules[selectedIndex]);
    }

    public void HideCarousel()
    {
        isVisible = false;
        isOrbitingContinuously = false;
        selectedIndex = -1;

        foreach (var slot in spawnedSlots)
            slot.gameObject.SetActive(false);

        if (catalogUI != null)
            catalogUI.HideDetails();
    }

    public Transform GetSelectedSlotTransform()
    {
        if (selectedIndex >= 0 && selectedIndex < spawnedSlots.Count)
            return spawnedSlots[selectedIndex];
        return null;
    }
}