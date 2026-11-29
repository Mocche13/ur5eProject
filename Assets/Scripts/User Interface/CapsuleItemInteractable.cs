using UnityEngine;
using UnityEngine.InputSystem;

public class CapsuleItemInteractable : MonoBehaviour
{
    private int index;
    private RadialCapsuleCarousel carousel;

    public void Setup(int itemIndex, RadialCapsuleCarousel parentCarousel)
    {
        index = itemIndex;
        carousel = parentCarousel;
    }

    void Update()
    {
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            if (Camera.main == null) return;
            Ray ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(ray, out RaycastHit hit, 10f))
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform))
                {
                    TriggerSelect();
                }
            }
        }
    }

    public void TriggerSelect()
    {
        if (carousel != null) carousel.OnCapsuleClicked(index);
    }
}