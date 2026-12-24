using System.Reflection;
using System.Text;
using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Development overlay for the physics milestone, usable on a phone: telemetry, the steering
    /// slider drawn under the thumb, camera / slider-mode / bot toggles and live tuning sliders.
    /// Laid out inside Screen.safeArea, so it clears the Dynamic Island and the home indicator.
    /// Uses IMGUI on purpose: it is a tool, not game UI, and needs no assets.
    /// </summary>
    public class DevHud : MonoBehaviour
    {
        public VehicleController car;
        public ChaseCamera chase;
        public GameManager bootstrap;
        [Tooltip("Pixels to leave free at the top (the game HUD).")]
        public float topOffset;
        public bool drawSlider;
        public bool showReadout = true;
        public SliderSteering steering;

        bool showStats = true, showTune;
        Vector2 tuneScroll;
        VehicleParams defaults;
        float fps, fpsT; int frames; float worstMs, worstAcc;
        GUIStyle label, button, big, box;
        float scale = 1f;
        Texture2D white;

        static readonly (string field, string label, float min, float max)[] Params =
        {
            ("grip", "Grip (µ)", 0.8f, 2.6f),
            ("rearGripBias", "Rear grip bias", 0.6f, 1.15f),
            ("powerOversteer", "Power oversteer", 0f, 1.6f),
            ("peakSlipRear", "Rear peak slip", 0.04f, 0.22f),
            ("slideRatioRear", "Rear slide ratio", 0.35f, 1f),
            ("maxDriftAngle", "Max drift angle", 0.4f, 1.4f),
            ("analogAngle", "Slider sets angle", 0f, 1f),
            ("minDriftFraction", "Min drift fraction", 0f, 0.8f),
            ("analogCurve", "Slider angle curve", 0.5f, 3f),
            ("analogPull", "Slide exit pull", 0.2f, 2.5f),
            ("driftDamping", "Drift damping", 0f, 8f),
            ("counterAssist", "Counter-steer assist", 0f, 1.5f),
            ("antiSpin", "Anti-spin", 0f, 30f),
            ("driftCarve", "Drift carve (tighter line)", 0f, 2f),
            ("slideScrub", "Slide scrub", 0f, 12f),
            ("scrubCurve", "Scrub curve", 0f, 4f),
            ("maxSteer", "Max steer (rad)", 0.3f, 0.9f),
            ("rackSpeed", "Steering rack speed", 1.5f, 10f),
            ("steerSpeedRef", "Speed-sensitive steer", 8f, 40f),
            ("topSpeed", "Top speed (m/s)", 18f, 48f),
            ("engineForce", "Engine force (N)", 4000f, 20000f),
            ("inertia", "Yaw inertia", 900f, 4500f),
        };

        void Start()
        {
            defaults = car.tuning.parameters.Clone();
            white = Texture2D.whiteTexture;
        }

        void Update()
        {
            frames++; fpsT += Time.unscaledDeltaTime;
            worstAcc = Mathf.Max(worstAcc, Time.unscaledDeltaTime * 1000f);
            if (fpsT >= 0.5f) { fps = frames / fpsT; worstMs = worstAcc; frames = 0; fpsT = 0; worstAcc = 0; }
        }

        void Styles()
        {
            scale = Mathf.Max(1f, Screen.dpi > 0 ? Screen.dpi / 160f : Screen.height / 900f);
            int fs = Mathf.RoundToInt(11 * scale);
            label = new GUIStyle(GUI.skin.label) { fontSize = fs, richText = true, wordWrap = false };
            label.normal.textColor = Color.white;
            button = new GUIStyle(GUI.skin.button) { fontSize = fs, fixedHeight = 30 * scale };
            big = new GUIStyle(label) { fontSize = Mathf.RoundToInt(22 * scale), alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold };
            box = new GUIStyle(GUI.skin.box);
            box.normal.background = MakeTex(new Color(0.05f, 0.06f, 0.08f, 0.62f));
            GUI.skin.horizontalSlider.fixedHeight = 22 * scale;
            GUI.skin.horizontalSliderThumb.fixedHeight = 22 * scale;
            GUI.skin.horizontalSliderThumb.fixedWidth = 22 * scale;
        }

        static Texture2D MakeTex(Color c)
        {
            var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t;
        }

        void OnGUI()
        {
            if (car == null || car.Session == null) return;
            if (label == null) Styles();
            var safe = Screen.safeArea;
            // IMGUI's origin is top-left; safeArea's is bottom-left
            float top = Screen.height - safe.yMax + topOffset, left = safe.xMin, width = safe.width;
            var sim = car.Sim;
            float pad = 8 * scale;

            // ---- big readout ----
            if (showReadout) GUI.Label(new Rect(left, top + pad, width, 40 * scale),
                $"{sim.speed * 3.6f:F0} km/h   {(sim.DriftDeg > 2 ? sim.DriftDeg.ToString("F0") + "°" : "")}", big);

            // ---- buttons ----
            float by = top + (showReadout ? 44 : 4) * scale, bw = (width - pad * 6) / 5f;
            float bx = left + pad;
            if (GUI.Button(new Rect(bx, by, bw, button.fixedHeight), $"Cam: {chase.preset}", button)) chase.Cycle();
            bx += bw + pad;
            if (GUI.Button(new Rect(bx, by, bw, button.fixedHeight), $"Slider: {steering.mode}", button))
                steering.mode = steering.mode == SliderSteering.SliderMode.Dynamic ? SliderSteering.SliderMode.Fixed : SliderSteering.SliderMode.Dynamic;
            bx += bw + pad;
            if (GUI.Button(new Rect(bx, by, bw, button.fixedHeight), car.botDriving ? "Bot: ON" : "Bot: off", button)) car.botDriving = !car.botDriving;
            bx += bw + pad;
            if (GUI.Button(new Rect(bx, by, bw, button.fixedHeight), showTune ? "Stats" : "Tune", button)) showTune = !showTune;
            bx += bw + pad;
            if (GUI.Button(new Rect(bx, by, bw, button.fixedHeight), showStats ? "Hide" : "Show", button)) showStats = !showStats;

            // second row: car and paint
            float by2 = by + button.fixedHeight + pad * 0.5f;
            float bw2 = (width - pad * 3) / 2f;
            if (bootstrap != null)
            {
                var entry = CarCatalog.Get(bootstrap.CarIndex);
                if (GUI.Button(new Rect(left + pad, by2, bw2, button.fixedHeight), $"Car: {entry.displayName}", button)) bootstrap.NextCar();
                string paintName = car.visual != null && entry.paints.Length > 0 ? entry.paints[car.visual.PaintIndex].name : "-";
                if (GUI.Button(new Rect(left + pad * 2 + bw2, by2, bw2, button.fixedHeight), $"Paint: {paintName}", button)) bootstrap.NextPaint();
                by = by2;
            }

            float panelTop = by + button.fixedHeight + pad;
            if (showStats && !showTune) DrawStats(new Rect(left + pad, panelTop, Mathf.Min(width - pad * 2, 300 * scale), 280 * scale));
            if (showStats && showTune) DrawTune(new Rect(left + pad, panelTop, width - pad * 2, Screen.height * 0.42f));

            if (drawSlider) DrawSlider();
        }

        void DrawStats(Rect r)
        {
            var sim = car.Sim; var q = car.Session.q;
            var sb = new StringBuilder();
            sb.AppendLine($"FPS {fps:F0}  worst {worstMs:F0} ms");
            sb.AppendLine($"speed {sim.speed:F1} m/s   long {sim.vLong:F1}  lat {sim.vLat:F1}");
            sb.AppendLine($"drift {sim.slipAngle * Mathf.Rad2Deg:F1}°  limit {sim.driftLimit * Mathf.Rad2Deg:F0}°");
            sb.AppendLine($"yaw rate {sim.r * Mathf.Rad2Deg:F0}°/s");
            sb.AppendLine($"steer in {car.LastSteer:F2}  smooth {sim.steerInput:F2}  wheel {sim.steerAngle * Mathf.Rad2Deg:F1}°");
            sb.AppendLine($"slip F {sim.frontSlip * Mathf.Rad2Deg:F1}°  R {sim.rearSlip * Mathf.Rad2Deg:F1}°");
            sb.AppendLine($"sliding F {sim.frontSliding:F2}  R {sim.rearSliding:F2}");
            sb.AppendLine($"accel lat {sim.ay / 9.81f:F2} g  long {sim.ax / 9.81f:F2} g");
            sb.AppendLine($"road {(RoadFeature)q.feature}  R {(Mathf.Abs(q.k) > 1e-4f ? (1f / Mathf.Abs(q.k)).ToString("F0") + " m" : "—")}");
            sb.AppendLine($"lateral {q.lateral:F1} / {q.half:F1} m{(car.Session.onGrass ? "  GRASS" : "")}");
            sb.AppendLine($"distance {q.s:F0} m   respawns {car.OffRoadCount}");
            GUI.Box(r, GUIContent.none, box);
            GUI.Label(new Rect(r.x + 8, r.y + 6, r.width - 16, r.height - 12), sb.ToString(), label);
        }

        void DrawTune(Rect r)
        {
            GUI.Box(r, GUIContent.none, box);
            var p = car.tuning.parameters;
            float rowH = 44 * scale;
            var view = new Rect(0, 0, r.width - 30 * scale, rowH * Params.Length + 50 * scale);
            tuneScroll = GUI.BeginScrollView(new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 8), tuneScroll, view);
            float y = 0;
            foreach (var (field, name, min, max) in Params)
            {
                var fi = typeof(VehicleParams).GetField(field, BindingFlags.Public | BindingFlags.Instance);
                float v = (float)fi.GetValue(p);
                float d = (float)fi.GetValue(defaults);
                string mark = Mathf.Abs(v - d) > 1e-6f ? "<color=#ffd23f>" : "<color=#ffffff>";
                GUI.Label(new Rect(4, y, view.width, 20 * scale), $"{mark}{name}</color>  <b>{v:0.###}</b>", label);
                float nv = GUI.HorizontalSlider(new Rect(4, y + 20 * scale, view.width - 8, 22 * scale), v, min, max);
                if (Mathf.Abs(nv - v) > 1e-6f) fi.SetValue(p, nv);
                y += rowH;
            }
            if (GUI.Button(new Rect(4, y + 4, view.width * 0.48f, button.fixedHeight), "Reset all", button))
                car.tuning.parameters = defaults.Clone();
            if (GUI.Button(new Rect(view.width * 0.52f, y + 4, view.width * 0.48f, button.fixedHeight), "Copy JSON", button))
                GUIUtility.systemCopyBuffer = JsonUtility.ToJson(car.tuning.parameters, true);
            GUI.EndScrollView();
        }

        void DrawSlider()
        {
            if (steering == null || !steering.Touching) return;
            float half = Screen.width * steering.halfWidth;
            // input coordinates are bottom-left; GUI is top-left
            var o = new Vector2(steering.Origin.x, Screen.height - steering.Origin.y);
            var t = new Vector2(steering.Thumb.x, o.y);
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, 0.25f);
            GUI.DrawTexture(new Rect(o.x - half, o.y - 3 * scale, half * 2, 6 * scale), white);
            GUI.color = new Color(1, 1, 1, 0.6f);
            GUI.DrawTexture(new Rect(o.x - 1.5f * scale, o.y - 12 * scale, 3 * scale, 24 * scale), white);
            GUI.color = new Color(1f, 0.82f, 0.25f, 0.95f);
            float k = 16 * scale;
            GUI.DrawTexture(new Rect(Mathf.Clamp(t.x, o.x - half, o.x + half) - k * 0.5f, t.y - k * 0.5f, k, k), white);
            GUI.color = old;
        }
    }
}
