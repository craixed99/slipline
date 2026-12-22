using System.Collections.Generic;
using Slipline.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Slipline
{
    /// <summary>
    /// In-run HUD: score and best, the drift in progress with its multiplier, speed, the course
    /// progress and clock (start to finish), the countdown, score popups, the steering slider under the
    /// thumb, the handbrake button and the pause button. Kept to the top third and the corners, so the
    /// car and the road ahead stay clear.
    /// </summary>
    public class HudView : MonoBehaviour
    {
        GameManager gm;
        RectTransform root, canvasRoot;
        Canvas canvas;
        Text best, pending, mult, countdown, hint, fps, progressLabel, clock;
        RectTransform multBar, multFill, progress, progressFill;
        UIKit.Btn pause;
        Image hbButton, hbFill;
        Text hbLabel;
        RectTransform sliderLine, sliderKnob, sliderCentre;
        float pendingShown, multPulse, fpsT;
        int fpsFrames;

        class Popup { public Text text; public float age; public RectTransform rt; }
        readonly List<Popup> popups = new List<Popup>();
        RectTransform popupRoot;
        // Drifto style: speed on the car's left, score and multiplier on its right, moving with the car
        RectTransform tagLeft, tagRight;
        Text tagSpeed, tagScore, tagMult;

        public void Init(GameManager gm, Canvas canvas, RectTransform safe)
        {
            this.gm = gm;
            this.canvas = canvas;
            canvasRoot = (RectTransform)canvas.transform;
            root = UIKit.Stretch(UIKit.Node(safe, "Hud"));

            // steering slider (drawn in screen space, under everything else)
            var sliderRoot = UIKit.Stretch(UIKit.Node(canvasRoot, "Slider"));
            sliderRoot.SetAsFirstSibling();
            sliderLine = UIKit.Image(sliderRoot, "Line", new Color(1f, 1f, 1f, 0.28f), UIKit.Rounded).rectTransform;
            sliderCentre = UIKit.Image(sliderRoot, "Centre", new Color(1f, 1f, 1f, 0.6f)).rectTransform;
            sliderKnob = UIKit.Image(sliderRoot, "Knob", new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.92f), UIKit.Circle).rectTransform;
            foreach (var r in new[] { sliderLine, sliderKnob, sliderCentre }) { r.anchorMin = r.anchorMax = Vector2.zero; r.pivot = new Vector2(0.5f, 0.5f); }

            // pause
            pause = UIKit.Ghost(root, "II", 17, gm.Pause);
            UIKit.Place(pause.rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -10f), new Vector2(46f, 46f));
            TouchZones.Block(pause.rt);

            // best score at the top; the live score and speed ride next to the car
            best = UIKit.Label(root, "", 13, UIKit.Muted, TextAnchor.UpperCenter, FontStyle.Bold, true);
            UIKit.Place(best.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(220f, 18f));

            var tags = UIKit.Stretch(UIKit.Node(canvasRoot, "CarTags"));
            tags.SetSiblingIndex(1); // above the slider, under the rest of the HUD
            tagLeft = UIKit.Node(tags, "Speed");
            tagLeft.anchorMin = tagLeft.anchorMax = new Vector2(0.5f, 0.5f);
            tagLeft.pivot = new Vector2(1f, 0.5f); tagLeft.sizeDelta = new Vector2(100f, 44f);
            tagSpeed = UIKit.Label(tagLeft, "0", 22, UIKit.Text, TextAnchor.UpperRight, FontStyle.Bold, true);
            UIKit.Place(tagSpeed.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(100f, 26f));
            var unit = UIKit.Label(tagLeft, "km/h", 11, UIKit.Muted, TextAnchor.UpperRight, FontStyle.Bold, true);
            UIKit.Place(unit.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -25f), new Vector2(100f, 16f));
            tagRight = UIKit.Node(tags, "Score");
            tagRight.anchorMin = tagRight.anchorMax = new Vector2(0.5f, 0.5f);
            tagRight.pivot = new Vector2(0f, 0.5f); tagRight.sizeDelta = new Vector2(120f, 50f);
            tagScore = UIKit.Label(tagRight, "0", 24, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold, true);
            UIKit.Place(tagScore.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(140f, 28f));
            tagMult = UIKit.Label(tagRight, "\u00d71", 13, UIKit.Accent, TextAnchor.UpperLeft, FontStyle.Bold, true);
            UIKit.Place(tagMult.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -27f), new Vector2(40f, 18f));

            // course progress and clock (start to finish)
            progress = UIKit.Image(root, "Progress", new Color(1f, 1f, 1f, 0.18f), UIKit.Rounded).rectTransform;
            UIKit.Row(progress, true, 74f, 6f, 20f);
            progressFill = UIKit.Image(progress, "Fill", UIKit.Accent, UIKit.Rounded).rectTransform;
            progressFill.GetComponent<Image>().pixelsPerUnitMultiplier = 6f;
            progress.GetComponent<Image>().pixelsPerUnitMultiplier = 6f;
            progressFill.anchorMin = Vector2.zero; progressFill.anchorMax = new Vector2(0f, 1f);
            progressFill.offsetMin = progressFill.offsetMax = Vector2.zero; progressFill.pivot = new Vector2(0f, 0.5f);
            progressLabel = UIKit.Label(root, "", 12, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold, true);
            UIKit.Row(progressLabel.rectTransform, true, 84f, 18f, 20f);
            clock = UIKit.Label(root, "", 12, UIKit.Text, TextAnchor.UpperRight, FontStyle.Bold, true);
            UIKit.Row(clock.rectTransform, true, 84f, 18f, 20f);

            // drift in progress and multiplier
            pending = UIKit.Label(root, "", 30, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            UIKit.Place(pending.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -120f), new Vector2(300f, 40f));
            mult = tagMult;
            multBar = UIKit.Image(tagRight, "MultBar", new Color(1f, 1f, 1f, 0.2f), UIKit.Rounded).rectTransform;
            multBar.GetComponent<Image>().pixelsPerUnitMultiplier = 8f;
            UIKit.Place(multBar, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(30f, -36f), new Vector2(50f, 4f));
            multFill = UIKit.Image(multBar, "Fill", UIKit.Text, UIKit.Rounded).rectTransform;
            multFill.GetComponent<Image>().pixelsPerUnitMultiplier = 8f;
            multFill.anchorMin = Vector2.zero; multFill.anchorMax = new Vector2(0f, 1f);
            multFill.offsetMin = multFill.offsetMax = Vector2.zero;

            popupRoot = UIKit.Node(root, "Popups");
            UIKit.Place(popupRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -206f), new Vector2(340f, 120f));

            countdown = UIKit.Label(root, "", 96, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            UIKit.Place(countdown.rectTransform, new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 120f));
            hint = UIKit.Label(root, "", 15, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            UIKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(330f, 60f));

            fps = UIKit.Label(root, "", 11, UIKit.Muted, TextAnchor.LowerLeft, FontStyle.Bold, true);
            UIKit.Place(fps.rectTransform, Vector2.zero, Vector2.zero, new Vector2(12f, 6f), new Vector2(120f, 16f));

            // handbrake
            // outer image: the touch area and a thin ring; inner disc: the fill that lights up
            hbButton = UIKit.Image(root, "Handbrake", new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.75f), UIKit.Circle, true);
            hbFill = UIKit.Image(hbButton.transform, "Fill", new Color(0.1f, 0.06f, 0.18f, 0.78f), UIKit.Circle);
            UIKit.Stretch(hbFill.rectTransform, 2.5f, 2.5f, 2.5f, 2.5f);
            hbLabel = UIKit.Fill(UIKit.Label(hbButton.transform, "HAND\nBRAKE", 12, UIKit.Text));
            hbLabel.lineSpacing = 0.9f;
            TouchZones.Block(hbButton.rectTransform);
            gm.Handbrake.button = hbButton.rectTransform;
            ApplySettings();
        }

        public void ApplySettings()
        {
            if (hbButton == null) return;
            var s = SaveSystem.Data.settings;
            hbButton.gameObject.SetActive(false); // no handbrake: steering alone drifts the car, as in Drifto
            bool left = s.handbrakeButton == 2;
            UIKit.Place(hbButton.rectTransform, new Vector2(left ? 0f : 1f, 0f), new Vector2(left ? 0f : 1f, 0f), new Vector2(left ? 20f : -20f, 34f), new Vector2(88f, 88f));
            fps.gameObject.SetActive(s.showFps);
        }

        public void Show(bool on)
        {
            root.gameObject.SetActive(on);
            if (tagLeft != null) tagLeft.parent.gameObject.SetActive(on);
            if (!on) SetSlider(false);
            if (on) { foreach (var p in popups) Destroy(p.text.gameObject); popups.Clear(); pendingShown = 0f; }
        }

        /// <summary>Keeps the speed and score tags beside the car on screen.</summary>
        void LateUpdate()
        {
            if (gm == null || !root.gameObject.activeSelf || gm.Car == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            var t = gm.Car.transform;
            var right = cam.transform.right; right.y = 0f; right.Normalize();
            Vector3 centre = t.position + Vector3.up * 0.7f;
            PlaceTag(tagLeft, cam, centre - right * 1.35f);
            PlaceTag(tagRight, cam, centre + right * 1.35f);
        }

        static void PlaceTag(RectTransform tag, Camera cam, Vector3 world)
        {
            var sp = cam.WorldToScreenPoint(world);
            bool visible = sp.z > 0f;
            tag.gameObject.SetActive(visible);
            if (!visible) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)tag.parent, sp, null, out var local))
                tag.anchoredPosition = local;
        }

        void Update()
        {
            if (gm == null || !root.gameObject.activeSelf) return;
            var run = gm.Run;
            var sim = gm.Car.Sim;
            if (run == null || sim == null) return;
            var sc = run.scorer;

            tagScore.text = UIKit.Score(sc.total);
            long b = SaveSystem.Records(run.mode, gm.level).Best;
            best.text = sc.total > b && b > 0 ? "NEW BEST" : "BEST " + UIKit.Score(b);
            best.color = sc.total > b && b > 0 ? UIKit.Accent : UIKit.Muted;
            tagSpeed.text = Mathf.RoundToInt(sim.speed * 3.6f).ToString();

            bool sprint = run.mode == GameMode.Sprint;
            progress.gameObject.SetActive(sprint);
            progressLabel.gameObject.SetActive(sprint);
            clock.gameObject.SetActive(sprint);
            if (sprint)
            {
                progressFill.anchorMax = new Vector2(run.Progress, 1f);
                progressFill.offsetMax = Vector2.zero;
                progressLabel.text = UIKit.Km(run.Distance) + " / " + UIKit.Km(run.finishS - run.startS);
                clock.text = UIKit.Time(Mathf.Max(0.01f, run.time));
            }

            // drift pot: counts up smoothly
            int pv = sc.PendingValue;
            pendingShown = pv > 0 ? Mathf.Lerp(pendingShown, pv, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime)) : 0f;
            pending.text = pv > 0 ? "+" + UIKit.Score(Mathf.RoundToInt(pendingShown)) : "";
            bool showMult = true;
            mult.text = "\u00d7" + sc.mult;
            multPulse = Mathf.MoveTowards(multPulse, 0f, Time.unscaledDeltaTime * 3f);
            mult.rectTransform.localScale = Vector3.one * (1f + multPulse * 0.5f);
            multBar.gameObject.SetActive(showMult);
            multFill.anchorMax = new Vector2(Mathf.Clamp01(sc.MultProgress), 1f);
            multFill.offsetMax = Vector2.zero;

            // events → popups
            foreach (var e in sc.events)
            {
                if (gm.Sfx != null) gm.Sfx.OnScore(e);
                switch (e.type)
                {
                    case ScoreEventType.Bank: AddPopup(e.label + "  +" + UIKit.Score(e.amount), UIKit.Accent, 20); break;
                    case ScoreEventType.Fail: AddPopup(e.label + (e.amount > 0 ? "  -" + UIKit.Score(e.amount) : ""), UIKit.Danger, 20); break;
                    case ScoreEventType.Close: AddPopup("CLOSE!", UIKit.Text, 15); break;
                    case ScoreEventType.Multiplier: multPulse = 1f; break;
                }
            }
            sc.events.Clear();
            UpdatePopups();

            // countdown and first-run hint
            if (run.phase == RunPhase.Countdown)
            {
                int n = Mathf.CeilToInt(run.countdown);
                countdown.text = n.ToString();
                countdown.color = UIKit.Text;
                countdown.rectTransform.localScale = Vector3.one * (1f + 0.35f * (run.countdown - Mathf.Floor(run.countdown)));
                hint.text = SaveSystem.Records(run.mode, gm.level).runs < 3
                    ? "Slide a thumb on the lower screen to steer.\nSteer hard to kick the back out."
                    : "";
            }
            else if (run.phase == RunPhase.Driving && run.time < 0.8f)
            {
                countdown.text = "GO!";
                countdown.color = UIKit.Accent;
                countdown.rectTransform.localScale = Vector3.one * (1f + run.time * 0.4f);
                hint.text = "";
            }
            else if (run.phase == RunPhase.Finished)
            {
                countdown.text = "FINISH";
                countdown.color = UIKit.Accent;
                countdown.rectTransform.localScale = Vector3.one * 0.6f;
            }
            else if (run.phase == RunPhase.Crashed)
            {
                countdown.text = run.endReason;
                countdown.color = UIKit.Danger;
                countdown.rectTransform.localScale = Vector3.one * 0.45f;
            }
            else { countdown.text = ""; hint.text = ""; }

            // handbrake button feedback
            bool hb = gm.Handbrake.ButtonHeld;
            hbFill.color = hb ? UIKit.Accent : new Color(0.1f, 0.06f, 0.18f, 0.78f);
            hbButton.color = hb ? UIKit.Accent : new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.75f);
            hbLabel.color = hb ? UIKit.DarkText : UIKit.Text;

            // steering slider under the thumb
            var st = gm.Steering;
            SetSlider(st.Touching && gm.state == GameManager.State.Playing);
            if (st.Touching)
            {
                float k = canvas.scaleFactor > 0f ? 1f / canvas.scaleFactor : 1f;
                float half = Screen.width * st.halfWidth * k;
                var o = st.Origin * k;
                sliderLine.anchoredPosition = o; sliderLine.sizeDelta = new Vector2(half * 2f, 6f);
                sliderCentre.anchoredPosition = o; sliderCentre.sizeDelta = new Vector2(2f, 18f);
                sliderKnob.anchoredPosition = new Vector2(Mathf.Clamp(st.Thumb.x * k, o.x - half, o.x + half), o.y);
                sliderKnob.sizeDelta = new Vector2(30f, 30f);
            }

            // fps
            fpsFrames++; fpsT += Time.unscaledDeltaTime;
            if (fpsT >= 0.5f) { fps.text = Mathf.RoundToInt(fpsFrames / fpsT) + " FPS"; fpsFrames = 0; fpsT = 0f; }
        }

        void SetSlider(bool on)
        {
            if (sliderLine == null) return;
            sliderLine.gameObject.SetActive(on);
            sliderKnob.gameObject.SetActive(on);
            sliderCentre.gameObject.SetActive(on);
        }

        void AddPopup(string text, Color c, int size)
        {
            var t = UIKit.Label(popupRoot, text, size, c, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(340f, 28f);
            popups.Insert(0, new Popup { text = t, rt = rt });
            while (popups.Count > 3) { Destroy(popups[popups.Count - 1].text.gameObject); popups.RemoveAt(popups.Count - 1); }
        }

        void UpdatePopups()
        {
            for (int i = popups.Count - 1; i >= 0; i--)
            {
                var p = popups[i];
                p.age += Time.unscaledDeltaTime;
                if (p.age > 1.8f) { Destroy(p.text.gameObject); popups.RemoveAt(i); continue; }
                var c = p.text.color;
                c.a = p.age < 1.3f ? 1f : 1f - (p.age - 1.3f) / 0.5f;
                p.text.color = c;
                float pop = p.age < 0.12f ? 1f + (0.12f - p.age) * 3f : 1f;
                p.rt.localScale = Vector3.one * pop;
                p.rt.anchoredPosition = Vector2.Lerp(p.rt.anchoredPosition, new Vector2(0f, -i * 28f), 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
            }
        }
    }
}
