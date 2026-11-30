using System.Collections.Generic;
using UnityEngine;

public class RadialCapsuleCarousel : MonoBehaviour
{
    [Header("Dati Capsule (inserisci le 7 capsule)")]
    public List<CapsuleData> capsules = new List<CapsuleData>();

    [Header("Impostazioni Anello Radiale")]
    public float radius = 0.6f;
    public float heightOffset = 1.2f;
    [Range(60f, 360f)]
    public float arcAngle = 360f;
    public float ringSmoothSpeed = 8f;

    [Header("Animazione Singola Capsula")]
    public float selfSpinSpeed = 45f;
    public float selectedScaleMultiplier = 1.35f;

    [Header("Audio Scorrimento (Ruota)")]
    public AudioSource wheelAudioSource;
    [Tooltip("Suono breve di scatto/tick tipo ruota della fortuna o menu sci-fi")]
    public AudioClip wheelTickClip;
    [Tooltip("Ogni quanti gradi di rotazione emettere un tick (es. 15-20°)")]
    public float degreesPerTick = 18f;
    [Range(0f, 1f)]
    public float tickVolume = 0.7f;

    [Header("Riferimenti UI")]
    public CapsuleCatalogUI catalogUI;

    private List<Transform> spawnedSlots = new List<Transform>();
    private List<Vector3> baseScales = new List<Vector3>();
    private int selectedIndex = 0;
    private float currentRingAngle = 0f;
    private float targetRingAngle = 0f;
    private float lastTickAngle = 0f;

    void Start()
    {
        if (wheelAudioSource == null)
        {
            wheelAudioSource = GetComponent<AudioSource>();
            if (wheelAudioSource == null) wheelAudioSource = gameObject.AddComponent<AudioSource>();
            wheelAudioSource.playOnAwake = false;
        }
        BuildCarousel();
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

            GameObject instance = Instantiate(data.prefab3D, slot.transform);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;

            SphereCollider col = slot.GetComponent<SphereCollider>();
            if (col == null) col = slot.AddComponent<SphereCollider>();
            col.radius = 0.25f;

            CapsuleItemInteractable interactable = slot.AddComponent<CapsuleItemInteractable>();
            interactable.Setup(i, this);

            spawnedSlots.Add(slot.transform);
            baseScales.Add(slot.transform.localScale);
        }

        UpdateRingTargets(true);
        lastTickAngle = currentRingAngle;
    }

    void Update()
    {
        if (spawnedSlots.Count == 0) return;

        currentRingAngle = Mathf.LerpAngle(currentRingAngle, targetRingAngle, Time.deltaTime * ringSmoothSpeed);

        // Emette un "tick" ogni volta che l'anello ruota di degreesPerTick
        if (Mathf.Abs(Mathf.DeltaAngle(lastTickAngle, currentRingAngle)) >= degreesPerTick)
        {
            lastTickAngle = currentRingAngle;
            PlayWheelTick();
        }

        PositionSlots(currentRingAngle);
    }

    private void PlayWheelTick()
    {
        if (wheelAudioSource != null && wheelTickClip != null)
        {
            // Leggera variazione di pitch per un effetto meccanico più realistico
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
                heightOffset,
                Mathf.Cos(finalRad) * radius
            );
            spawnedSlots[i].localPosition = localPos;

            spawnedSlots[i].Rotate(Vector3.up, selfSpinSpeed * Time.deltaTime, Space.Self);

            float targetMult = (i == selectedIndex) ? selectedScaleMultiplier : 1f;
            Vector3 desiredScale = baseScales[i] * targetMult;
            spawnedSlots[i].localScale = Vector3.Lerp(spawnedSlots[i].localScale, desiredScale, Time.deltaTime * 10f);
        }
    }

    public void OnCapsuleClicked(int index)
    {
        if (index < 0 || index >= spawnedSlots.Count) return;

        if (selectedIndex == index)
        {
            if (catalogUI != null)
            {
                catalogUI.ShowDetails(capsules[index]);
            }
        }
        else
        {
            selectedIndex = index;
            UpdateRingTargets(false);
        }
    }

    public void SelectNext()
    {
        if (spawnedSlots.Count == 0) return;
        selectedIndex = (selectedIndex + 1) % spawnedSlots.Count;
        UpdateRingTargets(false);
        if (catalogUI != null && catalogUI.IsOpen())
            catalogUI.ShowDetails(capsules[selectedIndex]);
    }

    public void SelectPrevious()
    {
        if (spawnedSlots.Count == 0) return;
        selectedIndex = (selectedIndex - 1 + spawnedSlots.Count) % spawnedSlots.Count;
        UpdateRingTargets(false);
        if (catalogUI != null && catalogUI.IsOpen())
            catalogUI.ShowDetails(capsules[selectedIndex]);
    }

    public Transform GetSelectedSlotTransform()
    {
        if (selectedIndex >= 0 && selectedIndex < spawnedSlots.Count)
            return spawnedSlots[selectedIndex];
        return null;
    }

    private void UpdateRingTargets(bool instant)
    {
        int count = spawnedSlots.Count;
        if (count == 0) return;

        float stepDeg = (arcAngle >= 359f) ? (360f / count) : (arcAngle / Mathf.Max(1, count - 1));
        float selectedBaseDeg = (arcAngle >= 359f) ? (selectedIndex * stepDeg) : (-arcAngle * 0.5f + selectedIndex * stepDeg);

        targetRingAngle = -selectedBaseDeg;
        if (instant) currentRingAngle = targetRingAngle;
    }
}