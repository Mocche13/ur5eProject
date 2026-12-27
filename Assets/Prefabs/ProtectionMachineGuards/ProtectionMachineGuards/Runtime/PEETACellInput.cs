using UnityEngine;

namespace PEETA.ProtectionMachineGuards
{
    /// <summary>Attach XRI Select Entered to Interact, or invoke it from your existing input system.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class PEETACellInput : MonoBehaviour
    {
        public enum Command { Door, Start, Stop, Reset, Emergency }
        public PEETACellController controller;
        public Command command;
        public Transform movingPart, releasedAnchor, pressedAnchor;
        [Min(.01f)] public float pressDuration = .15f;
        [Min(.01f)] public float pressResponse = 20f;
        [Tooltip("Optional desktop test. Requires the legacy input path to support OnMouseDown.")]
        public bool enableDesktopClick = true;
        private Vector3 restLocal, pressDelta;
        private bool initialised;
        private float pressedUntil;
        private int lastInteractionFrame = -1;

        private void Awake()
        {
            if (!controller) controller = GetComponentInParent<PEETACellController>();
            if (movingPart && movingPart.parent && releasedAnchor && pressedAnchor)
            {
                restLocal = movingPart.localPosition;
                pressDelta = movingPart.parent.InverseTransformPoint(pressedAnchor.position) -
                    movingPart.parent.InverseTransformPoint(releasedAnchor.position);
                initialised = true;
            }
        }
        private void Update()
        {
            if (!initialised || !controller) return;
            bool down = command == Command.Emergency ? controller.EmergencyLatched : Time.time < pressedUntil;
            movingPart.localPosition = Vector3.Lerp(movingPart.localPosition, restLocal + (down ? pressDelta : Vector3.zero),
                1f - Mathf.Exp(-pressResponse * Time.deltaTime));
        }
        private void OnMouseDown() { if (enableDesktopClick) Interact(); }
        public void Interact()
        {
            if (!controller || !Application.isPlaying || lastInteractionFrame == Time.frameCount) return;
            lastInteractionFrame = Time.frameCount;
            pressedUntil = Time.time + pressDuration;
            switch (command)
            {
                case Command.Door: controller.ToggleDoor(); break;
                case Command.Start: controller.RequestStart(); break;
                case Command.Stop: controller.RequestStop(); break;
                case Command.Reset: controller.RequestReset(); break;
                // Second deliberate selection represents the release action in this virtual demonstration.
                case Command.Emergency:
                    if (controller.EmergencyLatched) controller.ReleaseEmergency(); else controller.EngageEmergency();
                    break;
            }
        }
    }
}
