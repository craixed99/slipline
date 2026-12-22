using System.Collections.Generic;
using UnityEngine;
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Slipline
{
    /// <summary>
    /// Screen areas owned by UI (pause button, handbrake button): a touch that starts in one of them
    /// never steers. Also a small multi-touch reader shared by the steering slider and the handbrake.
    /// </summary>
    public static class TouchZones
    {
        static readonly List<RectTransform> blockers = new List<RectTransform>();

        public static void Block(RectTransform rt) { if (rt != null && !blockers.Contains(rt)) blockers.Add(rt); }
        public static void Unblock(RectTransform rt) => blockers.Remove(rt);

        public static bool IsBlocked(Vector2 screenPos)
        {
            for (int i = blockers.Count - 1; i >= 0; i--)
            {
                var rt = blockers[i];
                if (rt == null) { blockers.RemoveAt(i); continue; }
                if (rt.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, null)) return true;
            }
            return false;
        }

        public struct Contact
        {
            public int id;
            public Vector2 pos;
            public bool began, held;
        }

        static readonly List<Contact> contacts = new List<Contact>(10);
        static int frame = -1;

        /// <summary>Every finger (and the mouse, id -1) this frame: down, held or just released.</summary>
        public static List<Contact> All()
        {
            if (frame == Time.frameCount) return contacts;
            frame = Time.frameCount;
            contacts.Clear();
            bool anyTouch = false;
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var ts = Touchscreen.current;
            if (ts != null)
            {
                foreach (var t in ts.touches)
                {
                    bool held = t.press.isPressed;
                    if (!held && !t.press.wasReleasedThisFrame) continue;
                    anyTouch = true;
                    contacts.Add(new Contact { id = t.touchId.ReadValue(), pos = t.position.ReadValue(), began = t.press.wasPressedThisFrame, held = held });
                }
            }
            var m = Mouse.current;
            if (!anyTouch && m != null && (m.leftButton.isPressed || m.leftButton.wasReleasedThisFrame))
                contacts.Add(new Contact { id = -1, pos = m.position.ReadValue(), began = m.leftButton.wasPressedThisFrame, held = m.leftButton.isPressed });
#elif ENABLE_LEGACY_INPUT_MANAGER
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                anyTouch = true;
                contacts.Add(new Contact { id = t.fingerId, pos = t.position, began = t.phase == TouchPhase.Began, held = t.phase != TouchPhase.Ended && t.phase != TouchPhase.Canceled });
            }
            if (!anyTouch && (Input.GetMouseButton(0) || Input.GetMouseButtonUp(0)))
                contacts.Add(new Contact { id = -1, pos = Input.mousePosition, began = Input.GetMouseButtonDown(0), held = Input.GetMouseButton(0) });
#endif
            return contacts;
        }
    }
}
