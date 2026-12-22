using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace Slipline
{
    /// <summary>
    /// Builds the game UI from code (no prefabs or art assets): uGUI with the built-in font and
    /// rounded sprites generated at startup. Layout units are points on a 390-wide portrait screen.
    /// </summary>
    public static class UIKit
    {
        public static readonly Color Accent = new Color(1f, 0.69f, 0.13f);
        public static readonly Color AccentDim = new Color(1f, 0.69f, 0.13f, 0.2f);
        public static readonly Color Panel = new Color(0.07f, 0.08f, 0.1f, 0.88f);
        public static readonly Color PanelLight = new Color(0.17f, 0.19f, 0.23f, 0.92f);
        public static readonly Color Text = new Color(0.97f, 0.97f, 0.98f);
        public static readonly Color Muted = new Color(0.68f, 0.71f, 0.76f);
        public static readonly Color Danger = new Color(1f, 0.36f, 0.32f);
        public static readonly Color Good = new Color(0.45f, 0.9f, 0.55f);
        public static readonly Color Dim = new Color(0f, 0f, 0f, 0.55f);
        public static readonly Color DarkText = new Color(0.08f, 0.08f, 0.1f);

        static Font font;
        static Sprite rounded, circle;

        public static Font Font
        {
            get
            {
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        /// <summary>Rounded rectangle, 9-sliced (corner radius about 14 points).</summary>
        public static Sprite Rounded
        {
            get
            {
                if (rounded == null) rounded = MakeRounded(64, 22);
                return rounded;
            }
        }

        public static Sprite Circle
        {
            get
            {
                if (circle == null) circle = MakeRounded(128, 64);
                return circle;
            }
        }

        static Sprite MakeRounded(int size, int radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "UIRounded" + size };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // distance outside the rounded rectangle
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius), cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy)) - radius;
                    byte a = (byte)(Mathf.Clamp01(0.5f - d) * 255f);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            float b = Mathf.Min(radius, size / 2 - 1);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        // ---------------------------------------------------------------------------------------

        public static Canvas CreateCanvas(Transform parent, string name, int order)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            c.pixelPerfect = false;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(390f, 844f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f; // portrait: scale by width
            go.AddComponent<GraphicRaycaster>();
            return c;
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var module = go.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
        }

        public static RectTransform Node(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Fill the parent, with insets (left, bottom, right, top).</summary>
        public static RectTransform Stretch(RectTransform rt, float l = 0, float b = 0, float r = 0, float t = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        /// <summary>Anchor at a point of the parent (0..1), placed by its pivot.</summary>
        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor; rt.anchorMax = anchor; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        /// <summary>Spans the parent's width (with side margins), at a height from its top or bottom.</summary>
        public static RectTransform Row(RectTransform rt, bool fromTop, float y, float height, float margin = 16f)
        {
            float a = fromTop ? 1f : 0f;
            rt.anchorMin = new Vector2(0f, a); rt.anchorMax = new Vector2(1f, a);
            rt.pivot = new Vector2(0.5f, fromTop ? 1f : 0f);
            rt.offsetMin = new Vector2(margin, 0f); rt.offsetMax = new Vector2(-margin, 0f);
            rt.anchoredPosition = new Vector2(0f, fromTop ? -y : y);
            rt.sizeDelta = new Vector2(-2f * margin, height);
            return rt;
        }

        public static Image Image(Transform parent, string name, Color color, Sprite sprite = null, bool raycast = false)
        {
            var rt = Node(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = raycast;
            if (sprite != null && sprite.border != Vector4.zero) { img.type = UnityEngine.UI.Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1.5f; }
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Bold, bool shadow = false)
        {
            var rt = Node(parent, "Label");
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = true;
            if (shadow)
            {
                var s = rt.gameObject.AddComponent<Shadow>();
                s.effectColor = new Color(0f, 0f, 0f, 0.55f);
                s.effectDistance = new Vector2(1.2f, -1.6f);
            }
            return t;
        }

        public static Text Fill(Text t) { Stretch(t.rectTransform); return t; }

        public class Btn
        {
            public Button button;
            public Image bg;
            public Text label;
            public RectTransform rt => (RectTransform)button.transform;
        }

        /// <summary>Raised on every button press, with the button's label (for the click sound).</summary>
        public static event Action<string> Clicked;

        public static Btn Button(Transform parent, string text, Color bg, Color fg, int size, Action onClick, Sprite sprite = null)
        {
            var img = Image(parent, "Button", bg, sprite != null ? sprite : Rounded, true);
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = Color.white;
            cb.selectedColor = Color.white;
            cb.pressedColor = new Color(0.78f, 0.78f, 0.78f);
            cb.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            cb.fadeDuration = 0.06f;
            b.colors = cb;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => Clicked?.Invoke(text));
            if (onClick != null) b.onClick.AddListener(() => onClick());
            var label = Fill(Label(img.transform, text, size, fg));
            return new Btn { button = b, bg = img, label = label };
        }

        // ---------------------------------------------------------------------------------------

        public static string Score(long v) => v.ToString("N0", CultureInfo.InvariantCulture);

        public static string Time(float seconds)
        {
            if (seconds <= 0f) return "-";
            int m = (int)(seconds / 60f);
            float s = seconds - m * 60;
            return m.ToString(CultureInfo.InvariantCulture) + ":" + s.ToString("00.0", CultureInfo.InvariantCulture);
        }

        public static string Km(float metres) => metres < 1000f
            ? Mathf.RoundToInt(metres).ToString(CultureInfo.InvariantCulture) + " m"
            : (metres / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " km";
    }

    /// <summary>Keeps its RectTransform inside Screen.safeArea (Dynamic Island, home indicator).</summary>
    /// <summary>
    /// Keeps its rect inside the screen's safe area (clear of the Dynamic Island, status bar and home
    /// indicator). On iOS that comes from Screen.safeArea; in the web build Unity reports the whole
    /// screen, so the page's CSS safe-area insets are read instead (Plugins/WebGL/SliplinePage.jslib).
    /// </summary>
    public class SafeArea : MonoBehaviour
    {
        Rect last;
        Vector2Int lastSize;
        float poll;

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern float SliplineSafeInset(int side);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int SliplineStandalone();
#endif

        static Rect Current()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            float top = SliplineSafeInset(0), right = SliplineSafeInset(1), bottom = SliplineSafeInset(2), left = SliplineSafeInset(3);
            // a Home Screen web app draws under the status bar; if the page reports no inset there,
            // keep a status-bar-sized margin anyway
            if (SliplineStandalone() == 1 && top < 1f) top = Screen.height * 0.055f;
            return new Rect(left, bottom, Screen.width - left - right, Screen.height - top - bottom);
#else
            return Screen.safeArea;
#endif
        }

        void Update()
        {
            poll -= Time.unscaledDeltaTime;
            var size = new Vector2Int(Screen.width, Screen.height);
            if (poll > 0f && size == lastSize) return;
            poll = 0.5f;
            var safe = Current();
            if (safe == last && size == lastSize) return;
            last = safe; lastSize = size;
            var rt = (RectTransform)transform;
            if (size.x <= 0 || size.y <= 0) return;
            rt.anchorMin = new Vector2(safe.xMin / size.x, safe.yMin / size.y);
            rt.anchorMax = new Vector2(safe.xMax / size.x, safe.yMax / size.y);
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }
    }
}
