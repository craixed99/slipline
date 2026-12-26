using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Music behind the main menu and its screens; from the start of a run until the player is back there it is silent.
    /// One calm loop, generated in code (SynthBank) at startup and played on the music bus of <see cref="SoundOut"/>.
    /// </summary>
    public class MusicPlayer : MonoBehaviour
    {
        public bool on = true;

        static SoundOut.Clip clip;
        SoundOut.Voice voice;

        void Start()
        {
            clip ??= SoundOut.MakeClip("Menu music", SynthBank.MenuMusic(), SynthBank.MusicRate);
            voice = SoundOut.Loop(clip, SoundOut.Bus.Music);
        }

        void Update() => voice.Set(on ? 0.5f : 0f, 1f, 0f, on ? 0.35f : 0.2f); // gone within a second, before the countdown ends
    }
}
