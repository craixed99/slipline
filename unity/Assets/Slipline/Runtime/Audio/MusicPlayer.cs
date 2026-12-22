using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Background music: a calm loop behind the menus and a driving loop while racing, cross-faded on
    /// each change (the race loop starts from its top each time). Both are generated in code
    /// (SynthBank) at startup and played on the music bus of <see cref="SoundOut"/>.
    /// </summary>
    public class MusicPlayer : MonoBehaviour
    {
        public enum Track { None, Menu, Race }

        public Track track = Track.Menu;
        public bool paused;

        static SoundOut.Clip menuClip, raceClip;
        SoundOut.Voice menu, race;
        Track playing = Track.None;

        void Start()
        {
            if (menuClip == null)
            {
                menuClip = SoundOut.MakeClip("Menu music", SynthBank.MenuMusic(), SynthBank.MusicRate);
                raceClip = SoundOut.MakeClip("Race music", SynthBank.RaceMusic(), SynthBank.MusicRate);
            }
            menu = SoundOut.Loop(menuClip, SoundOut.Bus.Music);
            race = SoundOut.Loop(raceClip, SoundOut.Bus.Music);
        }

        void Update()
        {
            if (menu == null) return;
            if (track != playing)
            {
                if (track == Track.Race && playing != Track.Race) race.Restart();
                playing = track;
            }
            // slow cross-fade (about a second)
            menu.Set(track == Track.Menu ? 0.5f : 0f, 1f, 0f, 0.35f);
            race.Set(track == Track.Race ? (paused ? 0.16f : 0.32f) : 0f, 1f, 0f, 0.35f);
        }
    }
}
