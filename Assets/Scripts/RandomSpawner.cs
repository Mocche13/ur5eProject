using System.Collections.Generic;
using UnityEngine;

public class RandomSpawner : MonoBehaviour
{
    [Header("Oggetti e Quantità")]
    public GameObject[] prefabsDaSpawnare;
    public int[] quantitaPerOggetto;

    [Header("Genitore Gerarchia")]
    [Tooltip("Trascina qui l'oggetto Batch. Se lasciato vuoto, userà l'oggetto su cui è montato questo script.")]
    public Transform contenitoreBatch;

    [Header("Area e Piano di Appoggio")]
    public Transform superficieTavolo;
    public Vector2 dimensioniTavolo = new Vector2(0.5f, 0.8f);
    public Vector3 offsetSpawn = Vector3.zero;
    public float altezzaPartenzaRaycast = 0.5f;
    public LayerMask layerPiano = ~0;

    [Header("Scala Oggetti")]
    public Vector3 scalaCustom = Vector3.one;

    [Header("Parametri di Spaziatura")]
    public float distanzaMinima = 0.08f;
    public int tentativiMassimi = 30;

    [Header("Pulizia Extra al Reset")]
    [Tooltip("Se attivo, al reset cancella anche qualsiasi oggetto in scena che corrisponda ai prefabsDaSpawnare (anche se spostato sul tavolo nero o non tracciato in lista).")]
    public bool cancellaTuttiGliOggettiDeiPrefab = true;
    [Tooltip("Se attivo, cancella al reset anche oggetti con 'capsul' o 'capsule' nel nome (case-insensitive).")]
    public bool cancellaAncheNomiConCapsula = true;
    [Tooltip("Opzionale: trascina qui il tavolo nero per distruggere eventuali oggetti appoggiati sopra di esso al reset.")]
    public Transform tavoloNero;
    public float raggioPuliziaTavoloNero = 1.5f;
    public float altezzaMaxSopraTavoloNero = 0.30f;

    private readonly List<GameObject> oggettiGenerati = new List<GameObject>();

    void Start()
    {
        GeneraOggettiRandomici();
    }

    /// <summary>Elimina le capsule generate in precedenza e le rigenera da capo.</summary>
    public void RigeneraOggetti()
    {
        PulisciOggettiGenerati();
        GeneraOggettiRandomici();
    }

    public void PulisciOggettiGenerati()
    {
        for (int i = oggettiGenerati.Count - 1; i >= 0; i--)
        {
            if (oggettiGenerati[i] != null)
            {
                Destroy(oggettiGenerati[i]);
            }
        }
        oggettiGenerati.Clear();

        if (cancellaTuttiGliOggettiDeiPrefab || cancellaAncheNomiConCapsula)
        {
            GameObject[] tuttiGliOggetti = FindObjectsByType<GameObject>(FindObjectsSortMode.None);

            for (int i = 0; i < tuttiGliOggetti.Length; i++)
            {
                GameObject go = tuttiGliOggetti[i];
                if (go == null) continue;
                if (!go.scene.IsValid()) continue;
                if (go == gameObject || (contenitoreBatch != null && go == contenitoreBatch.gameObject)) continue;
                if (tavoloNero != null && (go.transform == tavoloNero || go.transform.IsChildOf(tavoloNero))) continue;

                if (CorrispondeAiPrefab(go))
                {
                    Destroy(go);
                }
            }
        }

        if (tavoloNero != null)
        {
            Collider[] vicini = Physics.OverlapSphere(tavoloNero.position, raggioPuliziaTavoloNero);
            for (int i = 0; i < vicini.Length; i++)
            {
                if (vicini[i] == null) continue;
                GameObject targetObj = vicini[i].gameObject;
                if (targetObj == null || targetObj == gameObject) continue;
                if (targetObj.transform == tavoloNero || targetObj.transform.IsChildOf(tavoloNero)) continue;
                if (targetObj.GetComponentInParent<UR5eRobotModel>() != null) continue;
                if (targetObj.GetComponentInParent<RandomSpawner>() != null) continue;
                if (targetObj.GetComponentInParent<RobotBeaconController>() != null) continue;

                float dy = targetObj.transform.position.y - tavoloNero.position.y;
                if (dy >= -0.05f && dy <= altezzaMaxSopraTavoloNero)
                {
                    Destroy(targetObj);
                }
            }
        }
    }

    private bool CorrispondeAiPrefab(GameObject go)
    {
        string goName = go.name;
        string lowerName = goName.ToLowerInvariant();

        if (cancellaAncheNomiConCapsula && (lowerName.Contains("capsul") || lowerName.Contains("capsule")))
        {
            return true;
        }

        if (cancellaTuttiGliOggettiDeiPrefab && prefabsDaSpawnare != null)
        {
            for (int p = 0; p < prefabsDaSpawnare.Length; p++)
            {
                GameObject prefab = prefabsDaSpawnare[p];
                if (prefab == null) continue;

                string basePrefabName = prefab.name.EndsWith("_prefab")
                    ? prefab.name.Substring(0, prefab.name.Length - "_prefab".Length)
                    : prefab.name;

                if (goName == prefab.name ||
                    goName.StartsWith(prefab.name + " (") ||
                    goName.StartsWith(prefab.name + "_") ||
                    goName == basePrefabName ||
                    goName.StartsWith(basePrefabName + " (") ||
                    goName.StartsWith(basePrefabName + "_"))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public void GeneraOggettiRandomici()
    {
        if (prefabsDaSpawnare == null || quantitaPerOggetto == null || prefabsDaSpawnare.Length != quantitaPerOggetto.Length)
        {
            Debug.LogError("Il numero di prefabs e delle quantità deve essere uguale!", this);
            return;
        }

        // Se non assegni nulla nell'Inspector, usa questo stesso GameObject come padre
        Transform parentTarget = contenitoreBatch != null ? contenitoreBatch : transform;

        Vector3 centroArea = superficieTavolo
            ? superficieTavolo.position + offsetSpawn
            : transform.position + offsetSpawn;

        List<Vector3> posizioniOccupate = new List<Vector3>();

        for (int i = 0; i < prefabsDaSpawnare.Length; i++)
        {
            int quantita = quantitaPerOggetto[i];
            GameObject prefab = prefabsDaSpawnare[i];

            if (prefab == null) continue;

            for (int q = 0; q < quantita; q++)
            {
                bool trovato = false;
                Vector3 posizioneAppoggio = Vector3.zero;

                for (int tentativo = 0; tentativo < tentativiMassimi; tentativo++)
                {
                    float randomX = Random.Range(-dimensioniTavolo.x / 2f, dimensioniTavolo.x / 2f);
                    float randomZ = Random.Range(-dimensioniTavolo.y / 2f, dimensioniTavolo.y / 2f);

                    Vector3 origineRaggio = new Vector3(
                        centroArea.x + randomX,
                        centroArea.y + altezzaPartenzaRaycast,
                        centroArea.z + randomZ
                    );

                    if (Physics.Raycast(origineRaggio, Vector3.down, out RaycastHit hit, altezzaPartenzaRaycast * 2f, layerPiano))
                    {
                        if (superficieTavolo != null && hit.transform != superficieTavolo && !hit.transform.IsChildOf(superficieTavolo))
                        {
                            continue;
                        }

                        Vector3 candidatoXZ = new Vector3(hit.point.x, 0f, hit.point.z);

                        bool troppoVicino = false;
                        foreach (Vector3 posEsistente in posizioniOccupate)
                        {
                            Vector3 esistenteXZ = new Vector3(posEsistente.x, 0f, posEsistente.z);
                            if (Vector3.Distance(candidatoXZ, esistenteXZ) < distanzaMinima)
                            {
                                troppoVicino = true;
                                break;
                            }
                        }

                        if (!troppoVicino)
                        {
                            posizioneAppoggio = hit.point;
                            trovato = true;
                            break;
                        }
                    }
                }

                if (trovato)
                {
                    posizioniOccupate.Add(posizioneAppoggio);

                    Quaternion rotazioneCasuale = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    GameObject istanza = Instantiate(prefab, posizioneAppoggio, rotazioneCasuale);
                    istanza.transform.localScale = scalaCustom;

                    // Calcola l'altezza del bounding box dopo aver applicato la scala
                    float offsetY = CalcolaMezzaAltezza(istanza);
                    istanza.transform.position = new Vector3(
                        posizioneAppoggio.x,
                        posizioneAppoggio.y + offsetY,
                        posizioneAppoggio.z
                    );

                    // Rende la capsula figlia di Batch mantenendo posizione e scala nel mondo
                    istanza.transform.SetParent(parentTarget, true);
                    oggettiGenerati.Add(istanza);
                }
                else
                {
                    Debug.LogWarning($"Nessuna posizione libera trovata per {prefab.name}.", this);
                }
            }
        }
    }

    float CalcolaMezzaAltezza(GameObject obj)
    {
        Collider col = obj.GetComponentInChildren<Collider>();
        if (col != null)
        {
            return col.bounds.extents.y;
        }

        Renderer rend = obj.GetComponentInChildren<Renderer>();
        if (rend != null)
        {
            return rend.bounds.extents.y;
        }

        return 0f;
    }
}