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
    /// Builds the game UI from code (no prefabs): uGUI, the Montserrat font (Resources/Slipline/Fonts,
    /// SIL Open Font Licence) and sprites generated at startup. Layout units are points on a 390-wide
    /// portrait screen. The look: a deep purple-to-plum backdrop with drifting specks, coral pill
    /// buttons with white text, light letter-spaced captions.
    /// </summary>
    public static class UIKit
    {
        public static readonly Color Accent = new Color(0.925f, 0.353f, 0.365f);      // coral
        public static readonly Color AccentDim = new Color(0.925f, 0.353f, 0.365f, 0.2f);
        public static readonly Color Panel = new Color(0.115f, 0.075f, 0.2f, 0.82f);  // deep purple glass
        public static readonly Color PanelLight = new Color(1f, 1f, 1f, 0.09f);        // light glass
        public static readonly Color Text = new Color(0.98f, 0.97f, 1f);
        public static readonly Color Muted = new Color(0.75f, 0.69f, 0.86f);           // lavender grey
        public static readonly Color Danger = new Color(1f, 0.42f, 0.42f);
        public static readonly Color Good = new Color(0.55f, 0.92f, 0.75f);
        public static readonly Color Dim = new Color(0.08f, 0.05f, 0.14f, 0.6f);
        public static readonly Color DarkText = new Color(0.98f, 0.97f, 1f);           // text on coral: white
        public static readonly Color BgTop = new Color(0.135f, 0.1f, 0.25f);
        public static readonly Color BgBottom = new Color(0.3f, 0.11f, 0.2f);
        public static readonly Color Glow = new Color(0.62f, 0.22f, 0.3f);

        static Font font, light, medium, bold;
        static Sprite rounded, circle, pill, ring;

        /// <summary>Unity's built-in font (the developer overlay uses it for its maths symbols).</summary>
        public static Font Font
        {
            get
            {
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        static Font Load(ref Font f, string name)
        {
            if (f == null) f = Resources.Load<Font>("Slipline/Fonts/" + name);
            return f != null ? f : Font;
        }

        public static Font Light => Load(ref light, "Montserrat-Light");
        public static Font Medium => Load(ref medium, "Montserrat-Medium");
        public static Font Bold => Load(ref bold, "Montserrat-Bold");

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

        /// <summary>Fully rounded ends whatever the size (with the Pill component).</summary>
        public static Sprite PillSprite
        {
            get
            {
                if (pill == null) pill = MakeRounded(128, 64);
                return pill;
            }
        }

        /// <summary>A pill outline, for secondary buttons.</summary>
        public static Sprite Ring
        {
            get
            {
                if (ring == null) ring = MakeRounded(128, 64, 5f);
                return ring;
            }
        }

        static Sprite MakeRounded(int size, int radius, float ringWidth = 0f)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "UIRounded" + size };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // distance outside the rounded rectangle
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius), cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy)) - radius;
                    float a = Mathf.Clamp01(0.5f - d);
                    if (ringWidth > 0f) a *= Mathf.Clamp01(d + ringWidth + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            float b = Mathf.Min(radius, size / 2 - 1);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        /// <summary>Letter-spaced caption ("M A I N   M E N U" style, with thin spaces).</summary>
        public static string Spaced(string s, int gap = 2)
        {
            var sb = new System.Text.StringBuilder(s.Length * 4);
            string g = new string('\u2009', gap);
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0) sb.Append(s[i] == ' ' || s[i - 1] == ' ' ? " " : g);
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------------------------------
        // Backdrop: the purple gradient with a warm glow low on the right, and drifting specks

        static Texture2D backFull, backVignette;

        static Texture2D MakeBackdrop(bool vignette)
        {
            const int w = 48, h = 192;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = vignette ? "UIBackdropVignette" : "UIBackdrop" };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w, v = (y + 0.5f) / h; // v = 0 at the bottom
                    float t = Mathf.SmoothStep(0f, 1f, 1f - v);
                    var c = Color.Lerp(BgTop, BgBottom, t);
                    // warm glow towards the bottom right, a little light at the top left
                    float gd = Mathf.Sqrt((u - 0.95f) * (u - 0.95f) * 0.6f + (v + 0.05f) * (v + 0.05f));
                    c = Color.Lerp(c, Glow, 0.45f * Mathf.Clamp01(1f - gd / 0.55f));
                    float td = Mathf.Sqrt((u - 0.1f) * (u - 0.1f) * 0.6f + (v - 1f) * (v - 1f));
                    c = Color.Lerp(c, new Color(0.22f, 0.17f, 0.38f), 0.35f * Mathf.Clamp01(1f - td / 0.5f));
                    float a = 0.95f;
                    if (vignette)
                    {
                        // clear in the middle band so the car shows; solid behind the buttons and the title
                        float low = 1f - Mathf.SmoothStep(0.3f, 0.5f, v);
                        float high = Mathf.SmoothStep(0.7f, 0.9f, v);
                        a = Mathf.Lerp(0.22f, 0.95f, Mathf.Max(low, high * 0.92f));
                    }
                    c.a = a;
                    px[y * w + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>Full-screen backdrop. vignette: see-through in the middle band (menu and garage).</summary>
        public static RectTransform Backdrop(Transform parent, string name, bool vignette)
        {
            var rt = Stretch(Node(parent, name));
            var img = rt.gameObject.AddComponent<RawImage>();
            if (vignette) { if (backVignette == null) backVignette = MakeBackdrop(true); img.texture = backVignette; }
            else { if (backFull == null) backFull = MakeBackdrop(false); img.texture = backFull; }
            img.raycastTarget = false;
            var specks = Stretch(Node(rt, "Specks"));
            specks.gameObject.AddComponent<Canvas>(); // own canvas: the moving specks don't rebuild the rest of the UI
            specks.gameObject.AddComponent<Specks>();
            return rt;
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

        /// <summary>A picture stored in Resources as the bytes of a PNG file, drawn in its own colours.</summary>
        public static RectTransform Picture(Transform parent, string name, string path)
        {
            var rt = Node(parent, name);
            var file = Resources.Load<TextAsset>(path);
            if (file == null) return rt;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            tex.LoadImage(file.bytes, true);
            var img = rt.gameObject.AddComponent<RawImage>();
            img.texture = tex;
            img.raycastTarget = false;
            return rt;
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Bold, bool shadow = false)
        {
            var rt = Node(parent, "Label");
            var t = rt.gameObject.AddComponent<Text>();
            // Bold: Montserrat Bold; Normal: Medium; Italic: Light, slanted
            t.font = style == FontStyle.Bold || style == FontStyle.BoldAndItalic ? Bold : style == FontStyle.Italic ? Light : Medium;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = style == FontStyle.Italic || style == FontStyle.BoldAndItalic ? FontStyle.Italic : FontStyle.Normal;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = true;
            if (shadow)
            {
                var s = rt.gameObject.AddComponent<Shadow>();
                s.effectColor = new Color(0.06f, 0.02f, 0.1f, 0.5f);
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

        /// <summary>A button; pill-shaped unless a sprite is given. Labels use Montserrat Medium.</summary>
        public static Btn Button(Transform parent, string text, Color bg, Color fg, int size, Action onClick, Sprite sprite = null)
        {
            var img = Image(parent, "Button", bg, sprite != null ? sprite : PillSprite, true);
            if (sprite == null) img.gameObject.AddComponent<Pill>();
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
            var label = Fill(Label(img.transform, text, size, fg, TextAnchor.MiddleCenter, FontStyle.Normal));
            return new Btn { button = b, bg = img, label = label };
        }

        /// <summary>Main action: coral pill, white text.</summary>
        public static Btn Primary(Transform parent, string text, int size, Action onClick) => Button(parent, text, Accent, Text, size, onClick);

        /// <summary>Secondary action: a glass pill with a coral outline.</summary>
        public static Btn Ghost(Transform parent, string text, int size, Action onClick)
        {
            var b = Button(parent, text, new Color(0.1f, 0.06f, 0.18f, 0.55f), Text, size, onClick);
            var outline = Image(b.rt, "Outline", new Color(Accent.r, Accent.g, Accent.b, 0.9f), Ring);
            outline.gameObject.AddComponent<Pill>();
            Stretch(outline.rectTransform);
            outline.transform.SetAsFirstSibling();
            return b;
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

    /// <summary>Keeps a pill-sprite image fully rounded at any size (corner radius = half the shorter side).</summary>
    public class Pill : MonoBehaviour
    {
        Image img;
        void OnEnable() => Fit();
        void OnRectTransformDimensionsChange() => Fit();
        void Fit()
        {
            if (img == null) img = GetComponent<Image>();
            if (img == null || img.sprite == null) return;
            var r = ((RectTransform)transform).rect;
            float radius = Mathf.Min(r.width, r.height) * 0.5f;
            if (radius > 0.5f) img.pixelsPerUnitMultiplier = img.sprite.border.x / radius;
        }
    }

    /// <summary>Faint specks of light drifting up the backdrop and twinkling.</summary>
    public class Specks : MonoBehaviour
    {
        struct Speck { public RectTransform rt; public Image img; public float x, y, speed, size, phase, rate, alpha; }
        Speck[] specks;
        RectTransform area;

        void Start()
        {
            area = (RectTransform)transform;
            var rng = new System.Random(7);
            specks = new Speck[34];
            for (int i = 0; i < specks.Length; i++)
            {
                var img = UIKit.Image(transform, "Speck", Color.white, UIKit.Circle);
                var s = new Speck
                {
                    img = img, rt = img.rectTransform,
                    x = (float)rng.NextDouble(), y = (float)rng.NextDouble(),
                    speed = 0.004f + 0.01f * (float)rng.NextDouble(),
                    size = 1.6f + 2.6f * (float)(rng.NextDouble() * rng.NextDouble()),
                    phase = 6.28f * (float)rng.NextDouble(), rate = 0.6f + 1.4f * (float)rng.NextDouble(),
                    alpha = 0.12f + 0.38f * (float)rng.NextDouble(),
                };
                s.rt.anchorMin = s.rt.anchorMax = Vector2.zero;
                s.rt.sizeDelta = new Vector2(s.size, s.size);
                specks[i] = s;
            }
        }

        void Update()
        {
            if (specks == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f), t = Time.unscaledTime;
            var size = area.rect.size;
            for (int i = 0; i < specks.Length; i++)
            {
                ref var s = ref specks[i];
                s.y += s.speed * dt;
                if (s.y > 1.02f) s.y -= 1.04f;
                float drift = Mathf.Sin(t * 0.25f + s.phase) * 0.01f;
                s.rt.anchoredPosition = new Vector2((s.x + drift) * size.x, s.y * size.y);
                float tw = 0.55f + 0.45f * Mathf.Sin(t * s.rate + s.phase);
                s.img.color = new Color(1f, 0.9f, 0.95f, s.alpha * tw);
            }
        }
    }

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
