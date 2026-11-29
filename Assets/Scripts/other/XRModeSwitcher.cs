using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

public class XRModeSwitcher : MonoBehaviour
{
    [Header("Tasto per cambiare modalità al volo")]
    public KeyCode toggleKey = KeyCode.Tab;

    [Header("Riferimenti XR")]
    public Transform xrOrigin;
    public Transform mainCamera;
    public GameObject leftController;
    public GameObject rightController;
    public GameObject xrInteractionSimulator; // L'HUD visivo dei controller
    public XRDeviceSimulator xrDeviceSimulator;

    [Header("Movimento Tastiera / Mouse")]
    public float moveSpeed = 2.5f;
    public float sprintMultiplier = 2f;
    public float verticalSpeed = 2.0f;
    public float lookSpeed = 0.15f;

    [Header("Stato iniziale")]
    public bool startInMouseKeyboardMode = true;

    private bool isMouseMode;
    private float yaw = 0f;
    private float pitch = 0f;

    void Start()
    {
        if (xrOrigin != null) yaw = xrOrigin.eulerAngles.y;
        isMouseMode = startInMouseKeyboardMode;
        ApplyMode();
    }

    void Update()
    {
        bool tabPressed = (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
                          || Input.GetKeyDown(toggleKey);

        if (tabPressed)
        {
            isMouseMode = !isMouseMode;
            ApplyMode();
        }

        if (isMouseMode)
        {
            HandleDesktopMovement();
        }
    }

    private void HandleDesktopMovement()
    {
        if (xrOrigin == null || Keyboard.current == null) return;

        // 1. Movimento orizzontale (WASD / Frecce)
        Vector2 moveInput = Vector2.zero;
        if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) moveInput.y += 1f;
        if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) moveInput.y -= 1f;
        if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) moveInput.x += 1f;
        if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) moveInput.x -= 1f;

        // 2. Movimento verticale (E = Sali, Q = Scendi)
        float verticalInput = 0f;
        if (Keyboard.current.eKey.isPressed) verticalInput += 1f;
        if (Keyboard.current.qKey.isPressed) verticalInput -= 1f;

        float currentMultiplier = Keyboard.current.leftShiftKey.isPressed ? sprintMultiplier : 1f;

        Transform refTransform = mainCamera != null ? mainCamera : xrOrigin;
        Vector3 forward = Vector3.ProjectOnPlane(refTransform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(refTransform.right, Vector3.up).normalized;

        Vector3 horizontalDelta = (forward * moveInput.y + right * moveInput.x).normalized * (moveSpeed * currentMultiplier);
        Vector3 verticalDelta = Vector3.up * (verticalInput * verticalSpeed * currentMultiplier);

        xrOrigin.position += (horizontalDelta + verticalDelta) * Time.deltaTime;

        // 3. Rotazione visuale con Tasto Destro del mouse tenuto premuto
        if (Mouse.current != null && Mouse.current.rightButton.isPressed)
        {
            Vector2 mouseDelta = Mouse.current.delta.ReadValue();
            yaw += mouseDelta.x * lookSpeed;
            pitch -= mouseDelta.y * lookSpeed;
            pitch = Mathf.Clamp(pitch, -80f, 80f);

            xrOrigin.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (mainCamera != null)
            {
                mainCamera.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
        }
    }

    private void ApplyMode()
    {
        if (leftController != null) leftController.SetActive(!isMouseMode);
        if (rightController != null) rightController.SetActive(!isMouseMode);
        if (xrInteractionSimulator != null) xrInteractionSimulator.SetActive(!isMouseMode);

        if (xrDeviceSimulator != null)
        {
            xrDeviceSimulator.enabled = !isMouseMode;
        }

        if (isMouseMode)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}