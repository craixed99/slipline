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
        SoundOut.Clip click, confirm, back, mult, bankSmall, bankBig, fail, whoosh, beep, go, fanfare, crash;
        int lastCount = -1;

        void Start()
        {
            click = SoundOut.MakeClip("Click", SynthBank.UiClick(0), SynthBank.Rate);
            confirm = SoundOut.MakeClip("Confirm", SynthBank.UiClick(1), SynthBank.Rate);
            back = SoundOut.MakeClip("Back", SynthBank.UiClick(2), SynthBank.Rate);
            mult = SoundOut.MakeClip("Mult", SynthBank.MultTick(), SynthBank.Rate);
            bankSmall = SoundOut.MakeClip("Bank", SynthBank.BankChime(false), SynthBank.Rate);
            bankBig = SoundOut.MakeClip("BankBig", SynthBank.BankChime(true), SynthBank.Rate);
            fail = SoundOut.MakeClip("Fail", SynthBank.FailTone(), SynthBank.Rate);
            whoosh = SoundOut.MakeClip("Whoosh", SynthBank.Whoosh(), SynthBank.Rate);
            beep = SoundOut.MakeClip("Beep", SynthBank.Beep(false), SynthBank.Rate);
            go = SoundOut.MakeClip("Go", SynthBank.Beep(true), SynthBank.Rate);
            fanfare = SoundOut.MakeClip("Fanfare", SynthBank.Fanfare(), SynthBank.Rate);
            crash = SoundOut.MakeClip("Crash", SynthBank.Crash(), SynthBank.Rate);
        }

        void OnEnable() => UIKit.Clicked += OnClick;
        void OnDisable() => UIKit.Clicked -= OnClick;

        /// <summary>Menu buttons: a confirm for the buttons that start driving, a lower note for the ones that go back.</summary>
        void OnClick(string label)
        {
            string l = (label ?? "").Trim().ToUpperInvariant();
            if (l == "PLAY" || l == "RETRY" || l == "RESUME" || l == "RESTART" || l == "SELECT") PlayUi(confirm, 0.5f);
            else if (l.Contains("BACK") || l == "MENU" || l == "MAIN MENU" || l == "II") PlayUi(back, 0.45f);
            else PlayUi(click, 0.4f, Random.Range(0.97f, 1.03f));
        }

        void Play(SoundOut.Clip clip, float vol, float pitch = 1f) => SoundOut.OneShot(clip, SoundOut.Bus.Sfx, vol, pitch);
        void PlayUi(SoundOut.Clip clip, float vol, float pitch = 1f) => SoundOut.OneShot(clip, SoundOut.Bus.Ui, vol, pitch);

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
        public void Lap() => Play(bankBig, 0.75f, 1.12f);
    }
}
