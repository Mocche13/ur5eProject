using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class CapsuleItemInteractable : MonoBehaviour
{
    private int index;
    private RadialCapsuleCarousel carousel;
    private XRSimpleInteractable xrInteractable;
    private int lastTriggerFrame = -1;

    public void Setup(int itemIndex, RadialCapsuleCarousel parentCarousel, XRSimpleInteractable interactable = null)
    {
        if (xrInteractable != null)
            xrInteractable.activated.RemoveListener(OnXRActivated);

        index = itemIndex;
        carousel = parentCarousel;
        xrInteractable = interactable != null ? interactable : GetComponentInChildren<XRSimpleInteractable>(true);

        if (xrInteractable != null)
            xrInteractable.activated.AddListener(OnXRActivated);
    }

    void OnDestroy()
    {
        if (xrInteractable != null)
            xrInteractable.activated.RemoveListener(OnXRActivated);
    }

    private void OnXRActivated(ActivateEventArgs args)
    {
        TriggerSelect();
    }

    void Update()
    {
        if (xrInteractable != null && xrInteractable.isHovered)
        {
            var hoveringInteractors = xrInteractable.interactorsHovering;
            for (int i = 0; i < hoveringInteractors.Count; i++)
            {
                if (hoveringInteractors[i] is XRBaseInputInteractor inputInteractor)
                {
                    bool triggerPressed =
                        inputInteractor.activateInput.ReadWasPerformedThisFrame() ||
                        inputInteractor.logicalActivateState.wasPerformedThisFrame ||
                        (inputInteractor is NearFarInteractor nearFar && nearFar.uiPressInput.ReadWasPerformedThisFrame()) ||
                        (inputInteractor is XRRayInteractor rayInteractor && rayInteractor.uiPressInput.ReadWasPerformedThisFrame());

                    if (triggerPressed)
                    {
                        TriggerSelect();
                        return;
                    }
                }
            }
        }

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
        if (lastTriggerFrame == Time.frameCount) return;
        lastTriggerFrame = Time.frameCount;
        if (carousel != null) carousel.OnCapsuleClicked(index);
    }
}