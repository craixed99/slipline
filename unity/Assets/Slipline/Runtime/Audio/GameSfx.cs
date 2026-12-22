using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// One-shot game sounds: countdown beeps, multiplier ticks (rising with each level), drift-banked
    /// chimes (bigger for bigger multipliers), pot-lost tone, close-call whoosh, finish fanfare and crash.
    /// Generated in code (SynthBank) at startup.
    /// </summary>
    public class GameSfx : MonoBehaviour
    {
        [Range(0f, 1f)] public float volume = 1f;

        AudioClip click, confirm, back, mult, bankSmall, bankBig, fail, whoosh, beep, go, fanfare, crash;
        readonly AudioSource[] pool = new AudioSource[4];
        int next;
        int lastCount = -1;

        void Awake()
        {
            click = CarAudio.Make("Click", SynthBank.UiClick(0));
            confirm = CarAudio.Make("Confirm", SynthBank.UiClick(1));
            back = CarAudio.Make("Back", SynthBank.UiClick(2));
            mult = CarAudio.Make("Mult", SynthBank.MultTick());
            bankSmall = CarAudio.Make("Bank", SynthBank.BankChime(false));
            bankBig = CarAudio.Make("BankBig", SynthBank.BankChime(true));
            fail = CarAudio.Make("Fail", SynthBank.FailTone());
            whoosh = CarAudio.Make("Whoosh", SynthBank.Whoosh());
            beep = CarAudio.Make("Beep", SynthBank.Beep(false));
            go = CarAudio.Make("Go", SynthBank.Beep(true));
            fanfare = CarAudio.Make("Fanfare", SynthBank.Fanfare());
            crash = CarAudio.Make("Crash", SynthBank.Crash());
            for (int i = 0; i < pool.Length; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false; s.spatialBlend = 0f; s.priority = 16;
                s.ignoreListenerPause = true; // clicks still sound on the pause screen
                pool[i] = s;
            }
        }

        void OnEnable() => UIKit.Clicked += OnClick;
        void OnDisable() => UIKit.Clicked -= OnClick;

        /// <summary>Menu buttons: a confirm for the buttons that start driving, a lower note for the ones that go back.</summary>
        void OnClick(string label)
        {
            string l = (label ?? "").Trim().ToUpperInvariant();
            if (l == "PLAY" || l == "RETRY" || l == "RESUME" || l == "RESTART" || l == "SELECT") Play(confirm, 0.5f);
            else if (l.Contains("BACK") || l == "MENU" || l == "MAIN MENU" || l == "II") Play(back, 0.45f);
            else Play(click, 0.4f, Random.Range(0.97f, 1.03f));
        }

        void Play(AudioClip clip, float vol, float pitch = 1f)
        {
            if (volume <= 0f) return;
            var s = pool[next];
            next = (next + 1) % pool.Length;
            s.pitch = pitch;
            s.PlayOneShot(clip, vol * volume);
        }

        /// <summary>Sound for a scoring event (called by the HUD as it shows the event).</summary>
        public void OnScore(ScoreEvent e)
        {
            switch (e.type)
            {
                case ScoreEventType.Multiplier:
                    // up a step of the major scale per level, wrapping an octave higher
                    int[] scale = { 0, 2, 4, 5, 7, 9, 11, 12, 14, 16 };
                    int lvl = Mathf.Clamp(e.mult - 2, 0, scale.Length - 1);
                    Play(mult, 0.55f, Mathf.Pow(2f, scale[lvl] / 12f));
                    break;
                case ScoreEventType.Bank:
                    bool big = e.mult >= 5 || e.amount >= 5000;
                    Play(big ? bankBig : bankSmall, big ? 0.8f : 0.6f, 1f + Mathf.Min(e.mult, 10) * 0.012f);
                    break;
                case ScoreEventType.Fail: Play(fail, 0.65f); break;
                case ScoreEventType.Close: Play(whoosh, 0.5f, Random.Range(0.9f, 1.15f)); break;
            }
        }

        /// <summary>3-2-1 beeps and GO, from the run's countdown (call every frame while it counts).</summary>
        public void Countdown(float remaining, bool counting)
        {
            int c = counting ? Mathf.CeilToInt(remaining) : 0;
            if (c == lastCount) return;
            if (c > 0) Play(beep, 0.5f);
            else if (lastCount > 0) Play(go, 0.6f);
            lastCount = c;
        }

        public void ResetCountdown() => lastCount = -1;
        public void Crash() => Play(crash, 1f);
        public void Finish() => Play(fanfare, 0.75f);
    }
}
