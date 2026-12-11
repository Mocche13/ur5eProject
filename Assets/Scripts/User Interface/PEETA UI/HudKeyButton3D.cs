using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(BoxCollider))]
public class HudKeyButton3D : MonoBehaviour
{
    public enum KeyAction { Digit, Clear, Confirm, Back }

    public CapsuleCatalogUI catalogUI;
    public KeyAction action = KeyAction.Digit;
    public string digitValue = "0";

    private Vector3 initialLocalPos;
    private XRSimpleInteractable xrInteractable;

    void Awake()
    {
        initialLocalPos = transform.localPosition;

        // Disattiva eventuali oggetti di testo generati per errore a livello root/pavimento
        xrInteractable = GetComponent<XRSimpleInteractable>();
        if (xrInteractable == null)
            xrInteractable = gameObject.AddComponent<XRSimpleInteractable>();

        xrInteractable.selectEntered.AddListener(_ => PressButton());
    }

    void Update()
    {
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Camera.main != null)
        {
            Ray ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(ray, out RaycastHit hit, 10f) &&
                (hit.transform == transform || hit.transform.IsChildOf(transform)))
            {
                PressButton();
            }
        }
    }

    public void PressButton()
    {
        if (catalogUI == null) return;

        StopAllCoroutines();
        StartCoroutine(AnimatePress());

        switch (action)
        {
            case KeyAction.Digit:
                catalogUI.OnKeypadDigitPressed(digitValue);
                break;
            case KeyAction.Clear:
                catalogUI.OnKeypadClearPressed();
                break;
            case KeyAction.Confirm:
                catalogUI.OnKeypadConfirmPressed();
                break;
            case KeyAction.Back:
                catalogUI.OnBackPressed();
                break;
        }
    }

    private System.Collections.IEnumerator AnimatePress()
    {
        transform.localPosition = initialLocalPos + new Vector3(0f, 0f, 0.004f);
        yield return new WaitForSeconds(0.08f);
        transform.localPosition = initialLocalPos;
    }
}