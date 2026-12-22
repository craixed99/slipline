using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Background music: a calm loop behind the menus and a driving loop while racing, cross-faded on
    /// each change. Both are generated in code (SynthBank) at startup. The race loop sits under the
    /// engine; on the pause screen the music carries on, quietly.
    /// </summary>
    public class MusicPlayer : MonoBehaviour
    {
        public enum Track { None, Menu, Race }

        [Range(0f, 1f)] public float volume = 1f;
        public Track track = Track.Menu;
        public bool paused;

        AudioSource menu, race;
        static AudioClip menuClip, raceClip;

        void Awake()
        {
            if (menuClip == null)
            {
                menuClip = Make("Menu music", SynthBank.MenuMusic());
                raceClip = Make("Race music", SynthBank.RaceMusic());
            }
            menu = Source(menuClip);
            race = Source(raceClip);
        }

        static AudioClip Make(string name, float[] data)
        {
            var c = AudioClip.Create(name, data.Length, 1, SynthBank.MusicRate, false);
            c.SetData(data, 0);
            return c;
        }

        AudioSource Source(AudioClip clip)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip; s.loop = true; s.playOnAwake = false;
            s.spatialBlend = 0f; s.volume = 0f; s.priority = 8;
            s.ignoreListenerPause = true; // the game pauses all other sound; music keeps going, quieter
            return s;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Fade(menu, track == Track.Menu ? 0.5f : 0f, dt);
            Fade(race, track == Track.Race ? (paused ? 0.18f : 0.32f) : 0f, dt);
        }

        void Fade(AudioSource s, float level, float dt)
        {
            float target = level * volume;
            if (target > 0f && !s.isPlaying) { s.time = 0f; s.Play(); } // each track starts from its top
            s.volume = Mathf.MoveTowards(s.volume, target, dt * 0.6f);
            if (target == 0f && s.volume <= 0.001f && s.isPlaying) s.Stop();
        }
    }
}
