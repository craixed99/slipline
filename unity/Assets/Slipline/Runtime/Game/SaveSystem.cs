using System;
using System.Collections.Generic;
using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    [Serializable]
    public class GameSettings
    {
        public int steerMode = 1;        // SliderSteering.SliderMode: fixed centre, as in Drifto
        public int sensitivity = 1;      // 0 low, 1 medium, 2 high
        public bool invertSteering;
        public int camera = 1;           // ChaseCamera.Preset
        public int quality = 2;          // 0 low, 1 balanced, 2 high
        public bool showFps;
        public bool devOverlay;
        public int sound = 2;            // 0 off, 1 quiet, 2 full
        public int music = 2;            // 0 off, 1 quiet, 2 full

        /// <summary>Thumb travel to full steering, as a fraction of the screen width. Medium is Drifto's.</summary>
        public static readonly float[] SliderHalfWidths = { 0.6f, 0.447f, 0.33f };
    }

    [Serializable]
    public class ScoreEntry
    {
        public long score;
        public string car;
        public float distance, time;
        public int bestMult;
        public string date;
    }

    [Serializable]
    public class ModeRecords
    {
        public List<ScoreEntry> entries = new List<ScoreEntry>();
        public float bestTime; // Sprint: fastest finish (0 = none)
        public int runs;

        public long Best => entries.Count > 0 ? entries[0].score : 0;
    }

    /// <summary>Records of one level other than the countryside (which keeps the original fields).</summary>
    [Serializable]
    public class LevelRecords
    {
        public int level;
        public ModeRecords endless = new ModeRecords();
        public ModeRecords sprint = new ModeRecords();
    }

    [Serializable]
    public class SaveData
    {
        public const int CurrentVersion = 3;
        public int version = CurrentVersion;
        public GameSettings settings = new GameSettings();
        public ModeRecords endless = new ModeRecords();
        public ModeRecords sprint = new ModeRecords();
        public string car = CarCatalog.All[0].id;
        public List<string> paints = new List<string>(); // "carId=index"
        public int mode;
        public int level;
        public List<LevelRecords> levels = new List<LevelRecords>();
    }

    /// <summary>
    /// Settings, records and garage choices, saved as JSON in PlayerPrefs (the device's local storage;
    /// on the web build, the browser's). Top 10 runs per mode.
    /// </summary>
    public static class SaveSystem
    {
        const string Key = "slipline.save.v1";
        public const int MaxEntries = 10;
        static SaveData data;

        public static SaveData Data
        {
            get
            {
                if (data != null) return data;
                try { data = JsonUtility.FromJson<SaveData>(PlayerPrefs.GetString(Key, "")); } catch (Exception) { data = null; }
                if (data == null) data = new SaveData();
                if (data.settings == null) data.settings = new GameSettings();
                if (data.endless == null) data.endless = new ModeRecords();
                if (data.sprint == null) data.sprint = new ModeRecords();
                if (data.paints == null) data.paints = new List<string>();
                if (data.levels == null) data.levels = new List<LevelRecords>();
                // version 2: the fixed slider became the default; switch it on once for existing players too
                if (data.version < 2) data.settings.steerMode = 1;
                // version 3: the Osprey 95 became the Audi A4 B5; past runs show the new name
                if (data.version < 3) RenameCar("OSPREY 95", "AUDI A4 B5");
                data.version = SaveData.CurrentVersion;
                // a car that is no longer in the garage makes way for the first one
                if (Array.FindIndex(CarCatalog.All, c => c.id == data.car) < 0) data.car = CarCatalog.All[0].id;
                return data;
            }
        }

        static void RenameCar(string from, string to)
        {
            var all = new List<ModeRecords> { data.endless, data.sprint };
            foreach (var l in data.levels) { all.Add(l.endless); all.Add(l.sprint); }
            foreach (var r in all)
                if (r != null)
                    foreach (var e in r.entries)
                        if (e.car == from) e.car = to;
        }

        public static void Save()
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(Data));
            PlayerPrefs.Save();
        }

        /// <summary>Records of a mode on a level (the countryside's are the original endless/sprint fields).</summary>
        public static ModeRecords Records(GameMode m, LevelId level)
        {
            if (level == LevelId.Countryside) return m == GameMode.Sprint ? Data.sprint : Data.endless;
            var lr = Data.levels.Find(l => l.level == (int)level);
            if (lr == null) { lr = new LevelRecords { level = (int)level }; Data.levels.Add(lr); }
            if (lr.endless == null) lr.endless = new ModeRecords();
            if (lr.sprint == null) lr.sprint = new ModeRecords();
            return m == GameMode.Sprint ? lr.sprint : lr.endless;
        }

        /// <summary>Best score of a mode over all levels.</summary>
        public static long BestOf(GameMode m)
        {
            long b = 0;
            foreach (var l in Levels.All) b = Math.Max(b, Records(m, l.id).Best);
            return b;
        }

        /// <summary>Adds a run; returns its rank (1 = new best) or 0 if it is outside the top 10.</summary>
        public static int AddRun(GameMode m, LevelId level, ScoreEntry e, bool finished)
        {
            var r = Records(m, level);
            r.runs++;
            if (m == GameMode.Sprint && finished && (r.bestTime <= 0f || e.time < r.bestTime)) r.bestTime = e.time;
            int rank = 0;
            if (e.score > 0)
            {
                int i = 0;
                while (i < r.entries.Count && r.entries[i].score >= e.score) i++;
                if (i < MaxEntries)
                {
                    r.entries.Insert(i, e);
                    if (r.entries.Count > MaxEntries) r.entries.RemoveRange(MaxEntries, r.entries.Count - MaxEntries);
                    rank = i + 1;
                }
            }
            Save();
            return rank;
        }

        public static long BestAnyMode => Math.Max(BestOf(GameMode.Endless), BestOf(GameMode.Sprint));

        public static bool IsUnlocked(CarEntry car) => car.unlockScore <= 0 || BestAnyMode >= car.unlockScore;

        public static int PaintFor(string carId)
        {
            foreach (var p in Data.paints)
                if (p.StartsWith(carId + "=") && int.TryParse(p.Substring(carId.Length + 1), out int v)) return v;
            return 0;
        }

        public static void SetPaint(string carId, int index)
        {
            Data.paints.RemoveAll(p => p.StartsWith(carId + "="));
            Data.paints.Add(carId + "=" + index);
            Save();
        }

        public static void ResetRecords()
        {
            Data.endless = new ModeRecords();
            Data.sprint = new ModeRecords();
            Data.levels = new List<LevelRecords>();
            Save();
        }
    }
}
