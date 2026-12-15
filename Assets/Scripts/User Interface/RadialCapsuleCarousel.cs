using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class RadialCapsuleCarousel : MonoBehaviour
{
    [Header("Ancoraggio Controller Sinistro")]
    [Tooltip("Trascina qui il Transform del Controller Sinistro (es. LeftHand Controller)")]
    public Transform leftControllerAnchor;
    [Tooltip("Altezza sopra il controller sinistro (in metri, es. 0.10)")]
    public float heightAboveController = 0.10f;
    public float selectedHeight = 0.065f;
    [Tooltip("Spostamento in avanti rispetto al controller sinistro (in metri, es. 0.05)")]
    public float forwardOffsetFromController = 0.05f;
    [Tooltip("Raggio dell'anello attorno al controller sinistro (in metri, es. 0.15)")]
    public float radius = 0.15f;
    [Tooltip("Scala generale delle miniature sul controller (es. 0.15)")]
    public float miniCapsuleScale = 0.15f;

    [Header("Dati Capsule (inserisci le 7 capsule)")]
    public List<CapsuleData> capsules = new List<CapsuleData>();

    [Header("Rotazione & Evidenziazione Selezione")]
    [Range(60f, 360f)]
    public float arcAngle = 360f;
    public float ringSmoothSpeed = 8f;
    public float continuousOrbitSpeed = 25f;
    public float selfSpinSpeed = 45f;
    [Tooltip("Ingrandimento della capsula selezionata al centro sopra la mano")]
    public float selectedScaleMultiplier = 2.5f;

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

            foreach (var childCol in instance.GetComponentsInChildren<Collider>())
            {
                childCol.enabled = false;
            }

            SphereCollider col = slot.GetComponent<SphereCollider>();
            if (col == null) col = slot.AddComponent<SphereCollider>();
            col.radius = 0.045f;

            XRSimpleInteractable xrInteractable = instance.GetComponentInChildren<XRSimpleInteractable>(true);
            if (xrInteractable == null)
            {
                xrInteractable = slot.GetComponent<XRSimpleInteractable>();
                if (xrInteractable == null)
                    xrInteractable = slot.AddComponent<XRSimpleInteractable>();
            }

            bool wasEnabled = xrInteractable.enabled;
            xrInteractable.enabled = false;
            xrInteractable.colliders.Clear();
            xrInteractable.colliders.Add(col);
            xrInteractable.enabled = wasEnabled;

            CapsuleItemInteractable interactable = slot.GetComponent<CapsuleItemInteractable>();
            if (interactable == null) interactable = slot.AddComponent<CapsuleItemInteractable>();
            interactable.Setup(i, this, xrInteractable);

            spawnedSlots.Add(slot.transform);
            baseScales.Add(slot.transform.localScale);
        }
    }

    void LateUpdate()
    {
        if (leftControllerAnchor != null)
        {
            Vector3 flatForward = leftControllerAnchor.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            transform.position = leftControllerAnchor.position
                               + Vector3.up * (selectedIndex >= 0 ? selectedHeight : heightAboveController)
                               + flatForward * forwardOffsetFromController;

            transform.rotation = Quaternion.LookRotation(flatForward);
        }
    }

    void Update()
    {
        if (!isVisible || spawnedSlots.Count == 0) return;

        if (isOrbitingContinuously)
        {
            currentRingAngle = (currentRingAngle + continuousOrbitSpeed * Time.deltaTime) % 360f;
            PositionOrbitingSlots(currentRingAngle);
        }
        else if (selectedIndex >= 0 && selectedIndex < spawnedSlots.Count)
        {
            Transform selectedSlot = spawnedSlots[selectedIndex];
            selectedSlot.localPosition = Vector3.Lerp(selectedSlot.localPosition, Vector3.zero, Time.deltaTime * ringSmoothSpeed);
            selectedSlot.Rotate(Vector3.up, selfSpinSpeed * Time.deltaTime, Space.Self);

            Vector3 targetScale = baseScales[selectedIndex] * selectedScaleMultiplier;
            selectedSlot.localScale = Vector3.Lerp(selectedSlot.localScale, targetScale, Time.deltaTime * 10f);
        }
    }

    private void PositionOrbitingSlots(float ringOffsetDeg)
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
            spawnedSlots[i].localScale = Vector3.Lerp(spawnedSlots[i].localScale, baseScales[i], Time.deltaTime * 10f);
        }
    }

    public void OnCapsuleClicked(int index)
    {
        if (peetaDirector != null && peetaDirector.IsLaunching) return;
        if (index < 0 || index >= spawnedSlots.Count) return;

        FocusCapsuleByIndex(index);

        if (peetaDirector != null && capsules[index] != null)
        {
            peetaDirector.NotifyCapsuleSelectedFromController(capsules[index].capsuleName);
        }
    }

    public void ShowAllOrbiting()
    {
        isVisible = true;
        isOrbitingContinuously = true;
        selectedIndex = -1;

        for (int i = 0; i < spawnedSlots.Count; i++)
        {
            spawnedSlots[i].gameObject.SetActive(true);
        }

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

        for (int i = 0; i < spawnedSlots.Count; i++)
        {
            spawnedSlots[i].gameObject.SetActive(i == selectedIndex);
        }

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