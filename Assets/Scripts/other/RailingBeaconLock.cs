using UnityEngine;

[ExecuteAlways]
public class RailingBeaconLock : MonoBehaviour
{
    [Header("Ringhiera di Protezione")]
    [Tooltip("Oggetto o tratto della ringhiera su cui appoggiare la base")]
    public Transform ringhieraTarget;
    [Tooltip("Opzionale: Renderer specifico della ringhiera (se vuoto lo cerca automaticamente)")]
    public Renderer ringhieraRenderer;
    [Tooltip("Opzionale: Collider specifico della ringhiera (usato come fallback se non c'è Renderer)")]
    public Collider ringhieraCollider;

    [Header("Base della Torretta")]
    [Tooltip("Opzionale: Renderer della staffa/base (se vuoto usa i bounds combinati della torretta)")]
    public Renderer baseTorrettaRenderer;
    public bool parentaAllaRinghiera = true;

    [Header("Posizionamento Relativo sulla Ringhiera")]
    [Tooltip("Spostamento lungo l'asse locale X della ringhiera (metri)")]
    public float offsetLocaleX = 0f;
    [Tooltip("Spostamento lungo l'asse locale Z della ringhiera (metri)")]
    public float offsetLocaleZ = 0f;
    [Tooltip("Piccola correzione verticale fine (es. -0.001 o +0.001 per smussi/contatto)")]
    public float offsetVerticaleFine = 0f;
    [Tooltip("Rotazione locale aggiuntiva della torretta rispetto alla ringhiera (gradi)")]
    public Vector3 rotazioneLocaleAggiuntiva = Vector3.zero;

    [Header("Comportamento")]
    public bool aggiornaInEditMode = true;
    public bool allineaAllAvvioPlay = true;
    [Tooltip("Attivalo solo se la ringhiera si sposta o cambia scala durante la simulazione")]
    public bool mantieniAgganciatoOgniFrame = false;

    void OnEnable()
    {
        ResolveReferences();

        if (!Application.isPlaying && aggiornaInEditMode)
        {
            SnapBaseToRailing();
        }
    }

    void Start()
    {
        ResolveReferences();

        if (Application.isPlaying && allineaAllAvvioPlay)
        {
            SnapBaseToRailing();
        }
    }

    void LateUpdate()
    {
        if (!Application.isPlaying)
        {
            if (aggiornaInEditMode)
            {
                SnapBaseToRailing();
            }
            return;
        }

        if (mantieniAgganciatoOgniFrame)
        {
            SnapBaseToRailing();
        }
    }

    [ContextMenu("Snap Base To Railing")]
    public void SnapBaseToRailing()
    {
        if (ringhieraTarget == null) return;

        ResolveReferences();

        if (parentaAllaRinghiera && transform.parent != ringhieraTarget)
        {
            transform.SetParent(ringhieraTarget, true);
        }

        // Allinea orientamento locale alla ringhiera
        Quaternion targetRot = ringhieraTarget.rotation * Quaternion.Euler(rotazioneLocaleAggiuntiva);
        transform.rotation = targetRot;

        // Quota Y superiore della ringhiera
        float railingTopY = GetRailingTopY();

        // Posizione XZ sul piano locale della ringhiera
        Vector3 anchorXZ = ringhieraTarget.TransformPoint(new Vector3(offsetLocaleX, 0f, offsetLocaleZ));

        // Porta temporaneamente il pivot all'ancora XZ e alla quota superiore della ringhiera
        transform.position = new Vector3(anchorXZ.x, railingTopY, anchorXZ.z);

        // Calcola quanto la faccia inferiore della base sta sotto o sopra il pivot della torretta
        float bottomY = GetBeaconBottomY();
        float pivotToBottomDelta = bottomY - transform.position.y;

        // Sposta verticalmente in modo che bottomY coincida esattamente con railingTopY + offsetVerticaleFine
        transform.position = new Vector3(
            anchorXZ.x,
            railingTopY - pivotToBottomDelta + offsetVerticaleFine,
            anchorXZ.z
        );
    }

    private void ResolveReferences()
    {
        if (ringhieraTarget == null) return;

        if (ringhieraRenderer == null)
        {
            ringhieraRenderer = ringhieraTarget.GetComponent<Renderer>();
            if (ringhieraRenderer == null)
            {
                ringhieraRenderer = ringhieraTarget.GetComponentInChildren<Renderer>();
            }
        }

        if (ringhieraCollider == null)
        {
            ringhieraCollider = ringhieraTarget.GetComponent<Collider>();
            if (ringhieraCollider == null)
            {
                ringhieraCollider = ringhieraTarget.GetComponentInChildren<Collider>();
            }
        }

        if (baseTorrettaRenderer == null)
        {
            Transform bracket = transform.Find("Mount_Bracket");
            if (bracket != null)
            {
                baseTorrettaRenderer = bracket.GetComponent<Renderer>();
            }
        }
    }

    private float GetRailingTopY()
    {
        if (ringhieraRenderer != null)
        {
            return ringhieraRenderer.bounds.max.y;
        }
        if (ringhieraCollider != null)
        {
            return ringhieraCollider.bounds.max.y;
        }
        return ringhieraTarget.position.y;
    }

    private float GetBeaconBottomY()
    {
        if (baseTorrettaRenderer != null)
        {
            return baseTorrettaRenderer.bounds.min.y;
        }

        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            float minY = float.PositiveInfinity;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i].bounds.min.y < minY)
                {
                    minY = renderers[i].bounds.min.y;
                }
            }
            if (!float.IsPositiveInfinity(minY))
            {
                return minY;
            }
        }

        return transform.position.y;
    }
}