using UnityEngine;
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Slipline
{
    /// <summary>
    /// Handbrake: hold the on-screen button (any finger, so it works alongside the steering thumb),
    /// Space, or a gamepad's south button / left trigger. Locks the rear wheels and cuts rear grip
    /// (VehicleParams.handbrakeGrip), to throw the car into a slide or tighten one.
    /// </summary>
    public class HandbrakeInput : MonoBehaviour
    {
        [Tooltip("On-screen button (set by the HUD). Null or hidden: keys and gamepad only.")]
        public RectTransform button;
        public bool inputEnabled = true;

        /// <summary>0..1.</summary>
        public float Value { get; private set; }
        public bool ButtonHeld { get; private set; }

        void Update()
        {
            bool held = false;
            if (button != null && button.gameObject.activeInHierarchy)
                foreach (var c in TouchZones.All())
                    if (c.held && RectTransformUtility.RectangleContainsScreenPoint(button, c.pos, null)) { held = true; break; }
            ButtonHeld = held;
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k != null && (k.spaceKey.isPressed || k.downArrowKey.isPressed || k.sKey.isPressed)) held = true;
            var g = Gamepad.current;
            if (g != null && (g.buttonSouth.isPressed || g.leftTrigger.ReadValue() > 0.4f)) held = true;
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S)) held = true;
#endif
            Value = inputEnabled && held ? 1f : 0f;
        }
    }
}
