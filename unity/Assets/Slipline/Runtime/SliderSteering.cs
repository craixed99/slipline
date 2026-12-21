using UnityEngine;
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Slipline
{
    /// <summary>
    /// One-thumb analog steering slider, the control scheme documented in docs/drifto-reference.md.
    ///
    /// Touch: put a thumb down anywhere in the lower part of the screen and slide sideways. The
    /// distance from the slider centre sets the steering amount (analog). In Dynamic mode the
    /// centre is wherever the thumb first lands; in Fixed mode it is the middle of the screen.
    /// Lifting the thumb centres the steering (unconfirmed against the reference; see the doc).
    ///
    /// Also reads keyboard (← → / A D, ramped like a thumb) and gamepad left stick, so the
    /// game can be driven in the editor or on Steam-style setups.
    ///
    /// Output: <see cref="Steer"/> in -1..1, positive = left (the physics convention).
    /// </summary>
    public class SliderSteering : MonoBehaviour
    {
        public enum SliderMode { Dynamic, Fixed }

        public SliderMode mode = SliderMode.Dynamic;
        [Tooltip("Slider half-width as a fraction of screen width: this far from the centre = full lock.")]
        [Range(0.08f, 0.5f)] public float halfWidth = 0.22f;
        [Tooltip("Fraction of the half-width ignored around the centre.")]
        [Range(0f, 0.3f)] public float deadZone = 0.04f;
        [Tooltip("1 = linear. Above 1 = finer control near the centre.")]
        [Range(0.5f, 3f)] public float responseCurve = 1.2f;
        [Tooltip("Touches starting in the top part of the screen (HUD buttons) do not steer.")]
        [Range(0f, 0.5f)] public float topReserved = 0.18f;
        public bool invert;
        [Tooltip("Keyboard ramp speed (full lock per second), to imitate a thumb.")]
        public float keyRate = 4f;

        /// <summary>Steering, -1..1, positive = left.</summary>
        public float Steer { get; private set; }
        public bool Touching { get; private set; }
        /// <summary>Slider centre and thumb position in screen pixels (for drawing the slider).</summary>
        public Vector2 Origin { get; private set; }
        public Vector2 Thumb { get; private set; }
        /// <summary>Set false to ignore player input (e.g. bot driving).</summary>
        public bool inputEnabled = true;

        float keySteer;
        bool tracking;

        void Update()
        {
            float raw = 0f; bool any = false;

            // ---- touch / mouse (pointer) ----
            if (ReadPointer(out bool down, out bool held, out Vector2 pos))
            {
                if (down && pos.y < Screen.height * (1f - topReserved))
                {
                    tracking = true;
                    Origin = mode == SliderMode.Dynamic ? pos : new Vector2(Screen.width * 0.5f, pos.y);
                }
                if (tracking && held)
                {
                    Thumb = pos;
                    float half = Mathf.Max(1f, Screen.width * halfWidth);
                    float x = Mathf.Clamp((pos.x - Origin.x) / half, -1f, 1f);
                    raw = Shape(x);
                    any = true;
                }
            }
            if (!held_) tracking = false;
            Touching = tracking;

            // ---- keyboard / gamepad ----
            float key = ReadKeys();
            float pad = ReadPad();
            keySteer = Mathf.MoveTowards(keySteer, key, keyRate * Time.unscaledDeltaTime);
            if (!any && Mathf.Abs(pad) > 0.05f) { raw = Shape(pad); any = true; }
            if (!any && (Mathf.Abs(keySteer) > 0.001f)) { raw = keySteer; any = true; }

            // screen right = steer right = negative in the physics convention
            float s = -raw;
            if (invert) s = -s;
            Steer = inputEnabled ? s : 0f;
        }

        float Shape(float x)
        {
            float a = Mathf.Abs(x);
            if (a <= deadZone) return 0f;
            a = (a - deadZone) / (1f - deadZone);
            return Mathf.Sign(x) * Mathf.Pow(a, responseCurve);
        }

        bool held_;

        bool ReadPointer(out bool down, out bool held, out Vector2 pos)
        {
            down = false; held = false; pos = default;
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var ts = Touchscreen.current;
            if (ts != null && (ts.primaryTouch.press.isPressed || ts.primaryTouch.press.wasReleasedThisFrame))
            {
                held = ts.primaryTouch.press.isPressed;
                down = ts.primaryTouch.press.wasPressedThisFrame;
                pos = ts.primaryTouch.position.ReadValue();
                held_ = held;
                return true;
            }
            var m = Mouse.current;
            if (m != null)
            {
                held = m.leftButton.isPressed;
                down = m.leftButton.wasPressedThisFrame;
                pos = m.position.ReadValue();
                held_ = held;
                return true;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.touchCount > 0)
            {
                var t = Input.GetTouch(0);
                down = t.phase == TouchPhase.Began;
                held = t.phase != TouchPhase.Ended && t.phase != TouchPhase.Canceled;
                pos = t.position;
                held_ = held;
                return true;
            }
            held = Input.GetMouseButton(0);
            down = Input.GetMouseButtonDown(0);
            pos = Input.mousePosition;
            held_ = held;
            return true;
#endif
            held_ = false;
            return false;
        }

        static float ReadKeys()
        {
            float v = 0f;
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.leftArrowKey.isPressed || k.aKey.isPressed) v -= 1f;
                if (k.rightArrowKey.isPressed || k.dKey.isPressed) v += 1f;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) v -= 1f;
            if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) v += 1f;
#endif
            return v;
        }

        static float ReadPad()
        {
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var g = Gamepad.current;
            if (g != null) return g.leftStick.ReadValue().x;
#endif
            return 0f;
        }
    }
}
