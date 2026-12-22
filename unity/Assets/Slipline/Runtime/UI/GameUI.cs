using System;
using System.Collections.Generic;
using Slipline.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Slipline
{
    /// <summary>
    /// All screens: main menu (mode select, play), garage (car, paint, stats), settings, records
    /// (top 10 per mode), pause and results, plus the in-run HUD (HudView). Screens are built once
    /// at startup and shown or hidden as the GameManager changes state.
    /// </summary>
    public class GameUI : MonoBehaviour
    {
        GameManager gm;
        Canvas canvas;
        RectTransform safe, dimmer;
        RectTransform menu, garage, settings, records, pause, results;
        HudView hud;
        RectTransform returnTo; // screen to go back to from settings

        public bool OnMainMenu => menu != null && menu.gameObject.activeSelf;

        public void Init(GameManager gm)
        {
            this.gm = gm;
            UIKit.EnsureEventSystem();
            canvas = UIKit.CreateCanvas(transform, "Canvas", 10);
            dimmer = UIKit.Stretch(UIKit.Image(canvas.transform, "Dimmer", UIKit.Dim).rectTransform);
            safe = UIKit.Stretch(UIKit.Node(canvas.transform, "SafeArea"));
            safe.gameObject.AddComponent<SafeArea>();

            hud = safe.gameObject.AddComponent<HudView>();
            hud.Init(gm, canvas, safe);
            BuildMenu();
            BuildGarage();
            BuildSettings();
            BuildRecords();
            BuildPause();
            BuildResults();
            gm.StateChanged += OnState;
        }

        public void ApplySettings() { if (hud != null) hud.ApplySettings(); }

        void ShowOnly(RectTransform screen, bool dim)
        {
            foreach (var s in new[] { menu, garage, settings, records, pause, results })
                if (s != null) s.gameObject.SetActive(s == screen);
            dimmer.gameObject.SetActive(dim);
        }

        void OnState(GameManager.State s)
        {
            switch (s)
            {
                case GameManager.State.Menu:
                    hud.Show(false);
                    ShowMenu();
                    break;
                case GameManager.State.Playing:
                case GameManager.State.Ending:
                    gm.Chase.SetMenuFraming(null);
                    ShowOnly(null, false);
                    hud.Show(true);
                    break;
                case GameManager.State.Paused:
                    ShowOnly(pause, true);
                    break;
                case GameManager.State.Results:
                    hud.Show(false);
                    ShowResults(gm.LastResult);
                    break;
            }
        }

        // ------------------------------------------------------------------------------------
        // Shared pieces

        RectTransform MakeScreen(string name)
        {
            var rt = UIKit.Stretch(UIKit.Node(safe, name));
            rt.gameObject.SetActive(false);
            return rt;
        }

        Text Title(RectTransform screen, string text, Action back)
        {
            var t = UIKit.Label(screen, text, 22, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            UIKit.Row(t.rectTransform, true, 12f, 44f);
            if (back != null)
            {
                var b = UIKit.Button(screen, "< BACK", UIKit.Panel, UIKit.Text, 14, back);
                UIKit.Place(b.rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -12f), new Vector2(84f, 44f));
            }
            return t;
        }

        // ------------------------------------------------------------------------------------
        // Main menu

        Text menuCar, endlessBest, sprintBest;
        UIKit.Btn endlessCard, sprintCard;

        void BuildMenu()
        {
            menu = MakeScreen("Menu");
            var title = UIKit.Label(menu, "SLIPLINE", 46, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            UIKit.Row(title.rectTransform, true, 34f, 56f);
            var sub = UIKit.Label(menu, "D R I F T", 14, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            UIKit.Row(sub.rectTransform, true, 88f, 20f);

            // mode cards
            endlessCard = ModeCard(menu, "ENDLESS", "Drift until you leave the road", out endlessBest, () => SelectMode(GameMode.Endless));
            UIKit.Place(endlessCard.rt, new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(-5f, 196f), new Vector2(170f, 100f));
            sprintCard = ModeCard(menu, "START TO FINISH", "3 km course · same road every time", out sprintBest, () => SelectMode(GameMode.Sprint));
            UIKit.Place(sprintCard.rt, new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(5f, 196f), new Vector2(170f, 100f));

            var play = UIKit.Button(menu, "PLAY", UIKit.Accent, UIKit.DarkText, 26, () => gm.StartRun());
            UIKit.Row(play.rt, false, 112f, 66f, 20f);

            float w = (390f - 40f - 16f) / 3f;
            var g = UIKit.Button(menu, "GARAGE", UIKit.Panel, UIKit.Text, 14, ShowGarage);
            UIKit.Place(g.rt, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(20f, 40f), new Vector2(w, 54f));
            var r = UIKit.Button(menu, "RECORDS", UIKit.Panel, UIKit.Text, 14, () => ShowRecords(gm.mode));
            UIKit.Place(r.rt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(w, 54f));
            var st = UIKit.Button(menu, "SETTINGS", UIKit.Panel, UIKit.Text, 14, () => ShowSettings(menu));
            UIKit.Place(st.rt, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-20f, 40f), new Vector2(w, 54f));

            // chosen car, tap for the garage
            var carChip = UIKit.Button(menu, "", new Color(0.07f, 0.08f, 0.1f, 0.6f), UIKit.Text, 13, ShowGarage);
            UIKit.Place(carChip.rt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 310f), new Vector2(260f, 34f));
            menuCar = carChip.label;
        }

        UIKit.Btn ModeCard(RectTransform parent, string title, string desc, out Text bestLabel, Action onClick)
        {
            var b = UIKit.Button(parent, "", UIKit.Panel, UIKit.Text, 14, onClick);
            var t = UIKit.Label(b.rt, title, 15, UIKit.Text, TextAnchor.UpperLeft);
            UIKit.Row(t.rectTransform, true, 12f, 20f, 12f);
            var d = UIKit.Label(b.rt, desc, 11, UIKit.Muted, TextAnchor.UpperLeft, FontStyle.Normal);
            UIKit.Row(d.rectTransform, true, 34f, 30f, 12f);
            bestLabel = UIKit.Label(b.rt, "", 13, UIKit.Text, TextAnchor.LowerLeft);
            UIKit.Row(bestLabel.rectTransform, false, 10f, 20f, 12f);
            b.label.text = "";
            return b;
        }

        void SelectMode(GameMode m)
        {
            gm.SelectMode(m);
            RefreshMenu();
        }

        void ShowMenu()
        {
            ShowOnly(menu, false);
            gm.Chase.SetMenuFraming(0.12f);
            RefreshMenu();
        }

        void RefreshMenu()
        {
            var e = SaveSystem.Data.endless; var s = SaveSystem.Data.sprint;
            endlessBest.text = e.Best > 0 ? "BEST " + UIKit.Score(e.Best) : "No runs yet";
            sprintBest.text = s.Best > 0 ? "BEST " + UIKit.Score(s.Best) + (s.bestTime > 0 ? "  ·  " + UIKit.Time(s.bestTime) : "") : "No runs yet";
            foreach (var (card, m) in new[] { (endlessCard, GameMode.Endless), (sprintCard, GameMode.Sprint) })
            {
                bool on = gm.mode == m;
                card.bg.color = on ? new Color(0.24f, 0.18f, 0.05f, 0.92f) : UIKit.Panel;
                card.rt.GetChild(1).GetComponent<Text>().color = on ? UIKit.Accent : UIKit.Text;
            }
            var entry = CarCatalog.Get(gm.CarIndex);
            string paint = entry.paints.Length > 0 ? entry.paints[gm.PaintIndex % entry.paints.Length].name : "";
            menuCar.text = entry.displayName + "  ·  " + paint + "   >";
        }

        // ------------------------------------------------------------------------------------
        // Garage

        Text carName, carInfo, carTagline, lockLabel, paintName;
        UIKit.Btn selectBtn;
        readonly List<Image> statFills = new List<Image>();
        RectTransform swatchRow;
        readonly List<UIKit.Btn> swatches = new List<UIKit.Btn>();
        readonly List<Image> swatchRings = new List<Image>();

        void BuildGarage()
        {
            garage = MakeScreen("Garage");
            Title(garage, "GARAGE", CloseGarage);

            var panel = UIKit.Image(garage, "Panel", UIKit.Panel, UIKit.Rounded);
            UIKit.Row(panel.rectTransform, false, 16f, 372f, 12f);
            var p = panel.rectTransform;

            var prev = UIKit.Button(p, "<", UIKit.PanelLight, UIKit.Text, 26, () => BrowseCar(-1));
            UIKit.Place(prev.rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -14f), new Vector2(50f, 50f));
            var next = UIKit.Button(p, ">", UIKit.PanelLight, UIKit.Text, 26, () => BrowseCar(1));
            UIKit.Place(next.rt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-12f, -14f), new Vector2(50f, 50f));
            carName = UIKit.Label(p, "", 24, UIKit.Text, TextAnchor.MiddleCenter);
            UIKit.Row(carName.rectTransform, true, 14f, 30f, 70f);
            carInfo = UIKit.Label(p, "", 12, UIKit.Accent, TextAnchor.MiddleCenter);
            UIKit.Row(carInfo.rectTransform, true, 44f, 18f, 70f);
            carTagline = UIKit.Label(p, "", 13, UIKit.Muted, TextAnchor.MiddleCenter, FontStyle.Italic);
            UIKit.Row(carTagline.rectTransform, true, 72f, 20f, 16f);

            string[] stats = { "TOP SPEED", "ACCELERATION", "GRIP", "DRIFT" };
            for (int i = 0; i < stats.Length; i++)
            {
                float y = 104f + i * 24f;
                var l = UIKit.Label(p, stats[i], 11, UIKit.Muted, TextAnchor.MiddleLeft);
                UIKit.Place(l.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -y), new Vector2(110f, 16f));
                var bar = UIKit.Image(p, "Bar", new Color(1f, 1f, 1f, 0.12f), UIKit.Rounded);
                bar.pixelsPerUnitMultiplier = 8f;
                var br = bar.rectTransform;
                br.anchorMin = new Vector2(0f, 1f); br.anchorMax = new Vector2(1f, 1f); br.pivot = new Vector2(0f, 1f);
                br.offsetMin = new Vector2(130f, 0f); br.offsetMax = new Vector2(-20f, 0f);
                br.anchoredPosition = new Vector2(130f, -y - 5f); br.sizeDelta = new Vector2(-150f, 6f);
                var fill = UIKit.Image(br, "Fill", UIKit.Accent, UIKit.Rounded);
                fill.pixelsPerUnitMultiplier = 8f;
                fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
                statFills.Add(fill);
            }

            paintName = UIKit.Label(p, "", 12, UIKit.Muted, TextAnchor.MiddleCenter);
            UIKit.Row(paintName.rectTransform, true, 206f, 18f, 16f);
            swatchRow = UIKit.Node(p, "Swatches");
            UIKit.Row(swatchRow, true, 228f, 44f, 16f);

            lockLabel = UIKit.Label(p, "", 12, UIKit.Muted, TextAnchor.MiddleCenter);
            UIKit.Row(lockLabel.rectTransform, false, 78f, 18f, 16f);
            selectBtn = UIKit.Button(p, "SELECT", UIKit.Accent, UIKit.DarkText, 20, () => { gm.ConfirmCar(); CloseGarage(); });
            UIKit.Row(selectBtn.rt, false, 14f, 58f, 16f);
        }

        void ShowGarage()
        {
            ShowOnly(garage, false);
            gm.Chase.SetMenuFraming(0.42f, 6.5f, 9f);
            RefreshGarage();
        }

        void CloseGarage()
        {
            gm.ConfirmCar(); // a locked car on show reverts to the chosen one
            ShowMenu();
        }

        void BrowseCar(int dir)
        {
            gm.PreviewCar(gm.CarIndex + dir);
            RefreshGarage();
        }

        void RefreshGarage()
        {
            var e = CarCatalog.Get(gm.CarIndex);
            carName.text = e.displayName;
            carInfo.text = e.category.ToUpperInvariant() + "  ·  " + e.drivetrain;
            carTagline.text = e.tagline;

            // stats, relative to the rest of the garage
            float[] vals = new float[4], lo = { float.MaxValue, float.MaxValue, float.MaxValue, float.MaxValue }, hi = new float[4];
            foreach (var c in CarCatalog.All)
            {
                var v = Stats(c);
                for (int i = 0; i < 4; i++) { lo[i] = Mathf.Min(lo[i], v[i]); hi[i] = Mathf.Max(hi[i], v[i]); }
            }
            vals = Stats(e);
            for (int i = 0; i < 4; i++)
            {
                float t = hi[i] > lo[i] ? (vals[i] - lo[i]) / (hi[i] - lo[i]) : 0.5f;
                statFills[i].rectTransform.anchorMax = new Vector2(Mathf.Lerp(0.25f, 1f, t), 1f);
                statFills[i].rectTransform.offsetMax = Vector2.zero;
            }

            // paint swatches
            while (swatches.Count < e.paints.Length)
            {
                int index = swatches.Count;
                var ring = UIKit.Image(swatchRow, "Ring", Color.white, UIKit.Circle);
                var b = UIKit.Button(swatchRow, "", Color.white, Color.white, 10, () => { gm.SetPaint(index); RefreshGarage(); }, UIKit.Circle);
                swatches.Add(b); swatchRings.Add(ring);
            }
            int n = e.paints.Length;
            float spacing = 46f, x0 = -(n - 1) * spacing * 0.5f;
            for (int i = 0; i < swatches.Count; i++)
            {
                bool on = i < n;
                swatches[i].rt.gameObject.SetActive(on);
                swatchRings[i].gameObject.SetActive(on && i == gm.PaintIndex);
                if (!on) continue;
                UIKit.Place(swatches[i].rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x0 + i * spacing, 0f), new Vector2(34f, 34f));
                UIKit.Place(swatchRings[i].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x0 + i * spacing, 0f), new Vector2(42f, 42f));
                var col = e.paints[i].color; col.a = 1f;
                swatches[i].bg.color = col;
            }
            paintName.text = n > 0 ? e.paints[gm.PaintIndex % n].name.ToUpperInvariant() : "";

            bool unlocked = SaveSystem.IsUnlocked(e);
            selectBtn.button.interactable = unlocked;
            selectBtn.label.text = unlocked ? (SaveSystem.Data.car == e.id ? "SELECTED" : "SELECT") : "LOCKED";
            lockLabel.text = unlocked ? "" : "Score " + UIKit.Score(e.unlockScore) + " in one run to unlock  ·  your best " + UIKit.Score(SaveSystem.BestAnyMode);
        }

        static float[] Stats(CarEntry c)
        {
            var p = c.physics;
            return new[]
            {
                p.topSpeed,
                p.engineForce / Mathf.Max(1f, p.mass),
                p.grip * p.rearGripBias,
                p.powerOversteer + p.maxDriftAngle,
            };
        }

        // ------------------------------------------------------------------------------------
        // Settings

        class SettingRow { public Text value; public Func<string> get; }
        readonly List<SettingRow> settingRows = new List<SettingRow>();
        int resetTaps;

        void BuildSettings()
        {
            settings = MakeScreen("Settings");
            Title(settings, "SETTINGS", CloseSettings);
            var s = SaveSystem.Data.settings;
            float y = 64f;
            string[] onOff = { "Off", "On" };
            AddSetting("Music", ref y, () => new[] { "Off", "Quiet", "Full" }[s.music], () => s.music = (s.music + 1) % 3);
            AddSetting("Sound", ref y, () => new[] { "Off", "Quiet", "Full" }[s.sound], () => s.sound = (s.sound + 1) % 3);
            AddSetting("Steering slider", ref y, () => new[] { "Follows thumb", "Fixed centre" }[s.steerMode], () => s.steerMode = (s.steerMode + 1) % 2);
            AddSetting("Steering sensitivity", ref y, () => new[] { "Low", "Medium", "High" }[s.sensitivity], () => s.sensitivity = (s.sensitivity + 1) % 3);
            AddSetting("Invert steering", ref y, () => onOff[s.invertSteering ? 1 : 0], () => s.invertSteering = !s.invertSteering);
            AddSetting("Handbrake button", ref y, () => new[] { "Hidden", "Right", "Left" }[s.handbrakeButton], () => s.handbrakeButton = (s.handbrakeButton + 1) % 3);
            AddSetting("Camera", ref y, () => new[] { "Close", "Regular", "Far" }[s.camera], () => s.camera = (s.camera + 1) % 3);
            AddSetting("Graphics", ref y, () => new[] { "Low", "Balanced", "High" }[s.quality], () => s.quality = (s.quality + 1) % 3);
            AddSetting("Show FPS", ref y, () => onOff[s.showFps ? 1 : 0], () => s.showFps = !s.showFps);
            AddSetting("Developer overlay", ref y, () => onOff[s.devOverlay ? 1 : 0], () => s.devOverlay = !s.devOverlay);
            AddSetting("Records", ref y, () => resetTaps == 0 ? "Reset" : resetTaps == 1 ? "Tap to confirm" : "Cleared", () =>
            {
                resetTaps++;
                if (resetTaps == 2) SaveSystem.ResetRecords();
                if (resetTaps > 2) resetTaps = 0;
            });

            var help = UIKit.Label(settings,
                "STEER  Put a thumb down on the lower screen and slide left or right.\n" +
                "HANDBRAKE  Hold the round button (Space on a keyboard).\n" +
                "Drift through corners to fill the pot; it banks when the drift ends, times the multiplier. " +
                "Running wide onto the grass or spinning loses it.",
                11, UIKit.Muted, TextAnchor.UpperLeft, FontStyle.Normal);
            UIKit.Row(help.rectTransform, true, y + 8f, 90f, 22f);
        }

        void AddSetting(string label, ref float y, Func<string> get, Action cycle)
        {
            var bg = UIKit.Image(settings, "Row", UIKit.Panel, UIKit.Rounded);
            UIKit.Row(bg.rectTransform, true, y, 40f, 16f);
            var l = UIKit.Label(bg.rectTransform, label, 15, UIKit.Text, TextAnchor.MiddleLeft);
            UIKit.Stretch(l.rectTransform, 16f, 0f, 150f, 0f);
            var row = new SettingRow { get = get };
            var b = UIKit.Button(bg.rectTransform, get(), UIKit.PanelLight, UIKit.Accent, 14, null);
            UIKit.Place(b.rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-4f, 0f), new Vector2(140f, 33f));
            row.value = b.label;
            b.button.onClick.AddListener(() =>
            {
                cycle();
                SaveSystem.Save();
                gm.ApplySettings();
                foreach (var r in settingRows) r.value.text = r.get();
            });
            settingRows.Add(row);
            y += 44f;
        }

        void ShowSettings(RectTransform from)
        {
            returnTo = from;
            resetTaps = 0;
            foreach (var r in settingRows) r.value.text = r.get();
            ShowOnly(settings, from == pause);
        }

        void CloseSettings()
        {
            if (returnTo == pause) ShowOnly(pause, true);
            else ShowMenu();
        }

        // ------------------------------------------------------------------------------------
        // Records

        GameMode recordsMode;
        UIKit.Btn tabEndless, tabSprint;
        Text recordsHeader;
        readonly List<Text[]> recordRows = new List<Text[]>();

        void BuildRecords()
        {
            records = MakeScreen("Records");
            Title(records, "RECORDS", ShowMenu);
            tabEndless = UIKit.Button(records, "ENDLESS", UIKit.Panel, UIKit.Text, 14, () => ShowRecords(GameMode.Endless));
            UIKit.Place(tabEndless.rt, new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(-4f, -70f), new Vector2(170f, 42f));
            tabSprint = UIKit.Button(records, "START TO FINISH", UIKit.Panel, UIKit.Text, 14, () => ShowRecords(GameMode.Sprint));
            UIKit.Place(tabSprint.rt, new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(4f, -70f), new Vector2(170f, 42f));
            recordsHeader = UIKit.Label(records, "", 13, UIKit.Muted, TextAnchor.MiddleCenter);
            UIKit.Row(recordsHeader.rectTransform, true, 120f, 22f);

            for (int i = 0; i < SaveSystem.MaxEntries; i++)
            {
                var bg = UIKit.Image(records, "Row", i % 2 == 0 ? UIKit.Panel : new Color(0.1f, 0.11f, 0.14f, 0.88f), UIKit.Rounded);
                UIKit.Row(bg.rectTransform, true, 148f + i * 50f, 46f, 16f);
                var r = bg.rectTransform;
                var rank = UIKit.Label(r, "", 16, UIKit.Accent, TextAnchor.MiddleLeft);
                UIKit.Stretch(rank.rectTransform, 14f, 0f, 0f, 0f);
                var score = UIKit.Label(r, "", 18, UIKit.Text, TextAnchor.MiddleLeft);
                UIKit.Stretch(score.rectTransform, 48f, 0f, 0f, 0f);
                var car = UIKit.Label(r, "", 11, UIKit.Muted, TextAnchor.UpperRight, FontStyle.Bold);
                UIKit.Stretch(car.rectTransform, 0f, 0f, 14f, 7f);
                var detail = UIKit.Label(r, "", 11, UIKit.Muted, TextAnchor.LowerRight, FontStyle.Normal);
                UIKit.Stretch(detail.rectTransform, 0f, 7f, 14f, 0f);
                recordRows.Add(new[] { rank, score, car, detail });
            }
        }

        void ShowRecords(GameMode m)
        {
            recordsMode = m;
            ShowOnly(records, false);
            tabEndless.bg.color = m == GameMode.Endless ? UIKit.Accent : UIKit.Panel;
            tabEndless.label.color = m == GameMode.Endless ? UIKit.DarkText : UIKit.Text;
            tabSprint.bg.color = m == GameMode.Sprint ? UIKit.Accent : UIKit.Panel;
            tabSprint.label.color = m == GameMode.Sprint ? UIKit.DarkText : UIKit.Text;
            var rec = SaveSystem.Records(m);
            recordsHeader.text = rec.entries.Count == 0 ? "No runs yet. Go drift!"
                : m == GameMode.Sprint ? $"{rec.runs} runs  ·  fastest finish {UIKit.Time(rec.bestTime)}"
                : $"{rec.runs} runs";
            for (int i = 0; i < recordRows.Count; i++)
            {
                var row = recordRows[i];
                bool has = i < rec.entries.Count;
                row[0].transform.parent.gameObject.SetActive(has);
                if (!has) continue;
                var e = rec.entries[i];
                row[0].text = (i + 1).ToString();
                row[1].text = UIKit.Score(e.score);
                row[2].text = (e.car ?? "").ToUpperInvariant();
                row[3].text = (m == GameMode.Sprint ? UIKit.Time(e.time) : UIKit.Km(e.distance)) + "  ·  \u00d7" + e.bestMult + "  ·  " + e.date;
            }
        }

        // ------------------------------------------------------------------------------------
        // Pause

        void BuildPause()
        {
            pause = MakeScreen("Pause");
            var t = UIKit.Label(pause, "PAUSED", 34, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            UIKit.Place(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 170f), new Vector2(300f, 50f));
            string[] labels = { "RESUME", "RESTART", "SETTINGS", "MAIN MENU" };
            Action[] actions = { gm.Resume, gm.Restart, () => ShowSettings(pause), gm.QuitToMenu };
            for (int i = 0; i < labels.Length; i++)
            {
                var b = UIKit.Button(pause, labels[i], i == 0 ? UIKit.Accent : UIKit.Panel, i == 0 ? UIKit.DarkText : UIKit.Text, i == 0 ? 20 : 16, actions[i]);
                UIKit.Place(b.rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 90f - i * 66f), new Vector2(260f, 56f));
            }
        }

        // ------------------------------------------------------------------------------------
        // Results

        Text resHeader, resReason, resScore, resBest, resRank, resUnlock;
        readonly List<Text[]> resStats = new List<Text[]>();

        void BuildResults()
        {
            results = MakeScreen("Results");
            var panel = UIKit.Image(results, "Panel", UIKit.Panel, UIKit.Rounded).rectTransform;
            UIKit.Place(panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 30f), new Vector2(350f, 500f));
            resHeader = UIKit.Label(panel, "", 22, UIKit.Text, TextAnchor.MiddleCenter);
            UIKit.Row(resHeader.rectTransform, true, 18f, 28f);
            resReason = UIKit.Label(panel, "", 12, UIKit.Muted, TextAnchor.MiddleCenter);
            UIKit.Row(resReason.rectTransform, true, 46f, 18f);
            resScore = UIKit.Label(panel, "", 54, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            UIKit.Row(resScore.rectTransform, true, 72f, 64f);
            resBest = UIKit.Label(panel, "", 15, UIKit.Accent, TextAnchor.MiddleCenter);
            UIKit.Row(resBest.rectTransform, true, 138f, 22f);
            resRank = UIKit.Label(panel, "", 12, UIKit.Muted, TextAnchor.MiddleCenter);
            UIKit.Row(resRank.rectTransform, true, 162f, 18f);

            for (int i = 0; i < 6; i++)
            {
                int col = i % 2, row = i / 2;
                var cell = UIKit.Image(panel, "Stat", new Color(1f, 1f, 1f, 0.05f), UIKit.Rounded).rectTransform;
                UIKit.Place(cell, new Vector2(col == 0 ? 0f : 1f, 1f), new Vector2(col == 0 ? 0f : 1f, 1f),
                    new Vector2(col == 0 ? 16f : -16f, -194f - row * 62f), new Vector2(153f, 54f));
                var v = UIKit.Label(cell, "", 18, UIKit.Text, TextAnchor.UpperLeft);
                UIKit.Stretch(v.rectTransform, 12f, 0f, 8f, 8f);
                var l = UIKit.Label(cell, "", 10, UIKit.Muted, TextAnchor.LowerLeft);
                UIKit.Stretch(l.rectTransform, 12f, 8f, 8f, 0f);
                resStats.Add(new[] { v, l });
            }
            resUnlock = UIKit.Label(panel, "", 13, UIKit.Good, TextAnchor.MiddleCenter);
            UIKit.Row(resUnlock.rectTransform, false, 100f, 34f);

            var retry = UIKit.Button(panel, "RETRY", UIKit.Accent, UIKit.DarkText, 20, gm.Restart);
            UIKit.Place(retry.rt, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 16f), new Vector2(190f, 60f));
            var menuBtn = UIKit.Button(panel, "MENU", UIKit.PanelLight, UIKit.Text, 16, gm.QuitToMenu);
            UIKit.Place(menuBtn.rt, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 16f), new Vector2(118f, 60f));
        }

        void ShowResults(RunResult r)
        {
            ShowOnly(results, true);
            if (r == null) return;
            bool sprint = r.mode == GameMode.Sprint;
            resHeader.text = sprint ? (r.finished ? "FINISHED" : "RUN OVER") : "RUN OVER";
            resHeader.color = r.finished ? UIKit.Accent : UIKit.Text;
            resReason.text = (sprint ? "START TO FINISH" : "ENDLESS") + (r.finished ? "" : "  ·  " + r.reason) + "  ·  " + r.carName;
            resScore.text = UIKit.Score(r.score);
            bool newBest = r.rank == 1 && r.score > r.previousBest;
            resBest.text = newBest ? "NEW BEST!" : r.score == 0 && r.previousBest == 0 ? "Drift through corners to score" : "BEST " + UIKit.Score(Math.Max(r.previousBest, r.score));
            resBest.color = newBest ? UIKit.Accent : UIKit.Muted;
            resRank.text = r.rank > 1 ? "#" + r.rank + " in your records" : r.rank == 1 && !newBest ? "Equals your best" : "";

            var cells = new List<(string v, string l)>
            {
                (sprint ? UIKit.Time(r.time) : UIKit.Km(r.distance), sprint ? (r.newBestTime ? "TIME  ·  NEW BEST" : "TIME  ·  BEST " + UIKit.Time(r.bestTime)) : "DISTANCE"),
                (r.drifts.ToString(), "DRIFTS"),
                (r.longestDrift.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s", "LONGEST DRIFT"),
                ("\u00d7" + r.bestMult, "BEST MULTIPLIER"),
                (Mathf.RoundToInt(r.topSpeed * 3.6f) + " km/h", "TOP SPEED"),
                (sprint ? r.resets.ToString() : UIKit.Time(r.time), sprint ? "RESETS" : "TIME"),
            };
            for (int i = 0; i < resStats.Count; i++) { resStats[i][0].text = cells[i].v; resStats[i][1].text = cells[i].l; }
            resUnlock.text = r.unlocked != null ? "NEW CAR UNLOCKED: " + r.unlocked.ToUpperInvariant() : "";
        }
    }
}
