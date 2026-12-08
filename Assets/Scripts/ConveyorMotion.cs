using UnityEngine;

public class ConveyorMtion : MonoBehaviour
{
    [Tooltip("Speed in mm/s")]
    public float speed = 0.25f;

    [Tooltip("Direction of the conveyor motion")]
    public Vector3 direction = Vector3.right;

    [Tooltip("Optional: filter for the only objects that can move onto the surface (insert their tags)")]
    // In our project the only objects that have to move onto the conveyor surface are the
    //capsules that are tagged as 'Pickable' so that is the only name reported in the row below
    public string targetTag = "Pickable";

    void OnTriggerStay(Collider other)
    {
        // Se hai impostato un Tag, ignora il robot o altri pezzi dell'impalcatura
        if (!string.IsNullOrEmpty(targetTag) && !other.CompareTag(targetTag))
            return;

        // Sposta la capsula lungo la direzione scelta
        Vector3 moveDir = transform.TransformDirection(direction.normalized);
        other.transform.position += moveDir * speed * Time.deltaTime;
    }

    // Freccia verde nell'editor per vedere subito da che parte va il nastro
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Vector3 moveDir = transform.TransformDirection(direction.normalized);
        Gizmos.DrawRay(transform.position + Vector3.up * 0.05f, moveDir * 0.5f);
    }
}
