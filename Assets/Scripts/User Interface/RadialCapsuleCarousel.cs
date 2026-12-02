using System.Collections.Generic;
using UnityEngine;

public class RadialCapsuleCarousel : MonoBehaviour
{
    [Header("Dati Capsule (inserisci le 7 capsule)")]
    public List<CapsuleData> capsules = new List<CapsuleData>();

    [Header("Impostazioni Anello Radiale")]
    public float radius = 1.2f;
    public float heightOffset = 1.2f;
    [Range(60f, 360f)]
    public float arcAngle = 360f;
    public float ringSmoothSpeed = 6f;

    [Header("Rotazione Giostra & Capsula")]
    [Tooltip("Velocità di rotazione continua attorno all'utente (gradi/sec)")]
    public float continuousOrbitSpeed = 18f;
    public float selfSpinSpeed = 40f;
    public float selectedScaleMultiplier = 1.6f;

    [Header("Riferimenti UI")]
    public CapsuleCatalogUI catalogUI;

    private List<Transform> spawnedSlots = new List<Transform>();
    private List<Vector3> baseScales = new List<Vector3>();
    private int selectedIndex = -1;
    private float currentRingAngle = 0f;
    private float targetRingAngle = 0f;
    private bool isVisible = false;
    private bool isOrbitingContinuously = false;

    void Start()
    {
        BuildCarousel();
        HideCarousel(); // Parte nascosto finché non chiami PEETA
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

            spawnedSlots.Add(slot.transform);
            baseScales.Add(slot.transform.localScale);
        }
    }

    void Update()
    {
        if (!isVisible || spawnedSlots.Count == 0) return;

        if (isOrbitingContinuously)
        {
            // Rotazione continua e fluida attorno a te
            currentRingAngle = (currentRingAngle + continuousOrbitSpeed * Time.deltaTime) % 360f;
        }
        else
        {
            // Si ferma allineando la capsula scelta davanti a te
            currentRingAngle = Mathf.LerpAngle(currentRingAngle, targetRingAngle, Time.deltaTime * ringSmoothSpeed);
        }

        PositionSlots(currentRingAngle);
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

            // Ingrandisce solo se una capsula specifica è in focus
            float targetMult = (!isOrbitingContinuously && i == selectedIndex) ? selectedScaleMultiplier : 1f;
            Vector3 desiredScale = baseScales[i] * targetMult;
            spawnedSlots[i].localScale = Vector3.Lerp(spawnedSlots[i].localScale, desiredScale, Time.deltaTime * 8f);
        }
    }

    // --- METODI CHIAMATI DA PEETA ---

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

        if (foundIndex < 0 || foundIndex >= spawnedSlots.Count) return;

        isVisible = true;
        isOrbitingContinuously = false;
        selectedIndex = foundIndex;

        foreach (var slot in spawnedSlots)
            slot.gameObject.SetActive(true);

        // Calcola la direzione dal centro del carosello verso la Main Camera
        // (se la camera è fuori dal centro, porta la capsula sul lato verso il giocatore)
        float camAngleDeg = 0f;
        if (Camera.main != null)
        {
            Vector3 toCam = Camera.main.transform.position - transform.position;
            toCam.y = 0f;
            if (toCam.sqrMagnitude > 0.01f)
            {
                camAngleDeg = Mathf.Atan2(toCam.x, toCam.z) * Mathf.Rad2Deg;
            }
            else
            {
                // Se il giocatore è esattamente al centro del carosello, porta la capsula davanti al suo sguardo
                Vector3 camForward = Camera.main.transform.forward;
                camForward.y = 0f;
                if (camForward.sqrMagnitude > 0.001f)
                    camAngleDeg = Mathf.Atan2(camForward.x, camForward.z) * Mathf.Rad2Deg;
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

    // Mantenuto vuoto per compatibilità con CapsuleItemInteractable
    public void OnCapsuleClicked(int index) { }
}