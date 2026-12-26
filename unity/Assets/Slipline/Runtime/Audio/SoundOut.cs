using System.Collections.Generic;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Slipline
{
    /// <summary>
    /// Where the game's sound goes. In the web build it is Slipline's own Web Audio player
    /// (Plugins/WebGL/SliplineAudio.jslib): every loop plays continuously and volume, pitch and tone
    /// glide smoothly, which Unity's web audio does not do. Everywhere else (Editor, iOS) it is Unity
    /// AudioSources with the same smoothing done per frame. Four buses: car, effects, menu clicks, music.
    /// </summary>
    public static class SoundOut
    {
        public enum Bus { Car = 0, Sfx = 1, Ui = 2, Music = 3 }

        public sealed class Clip
        {
            internal int id = -1;
            internal AudioClip unity;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int SlipAudio_Clip(float[] data, int length, int rate);
        [DllImport("__Internal")] static extern int SlipAudio_Loop(int clip, float startFraction, int bus, bool withFilter);
        [DllImport("__Internal")] static extern void SlipAudio_Set(int id, float volume, float pitch, float cutoff, float tau);
        [DllImport("__Internal")] static extern void SlipAudio_Restart(int id);
        [DllImport("__Internal")] static extern void SlipAudio_Stop(int id);
        [DllImport("__Internal")] static extern int SlipAudio_Group(int[] clips, int count, int bus);
        [DllImport("__Internal")] static extern void SlipAudio_GroupSet(int id, float[] volumes, float[] pitches, float cutoff, float tau);
        [DllImport("__Internal")] static extern void SlipAudio_GroupStop(int id);
        [DllImport("__Internal")] static extern void SlipAudio_OneShot(int clip, float volume, float pitch, int bus, float delay);
        [DllImport("__Internal")] static extern void SlipAudio_Bus(int bus, float volume, float tau);
        const bool Web = true;
#else
        const bool Web = false;
#endif

        public static Clip MakeClip(string name, float[] data, int rate)
        {
            var c = new Clip();
#if UNITY_WEBGL && !UNITY_EDITOR
            c.id = SlipAudio_Clip(data, data.Length, rate);
#else
            c.unity = AudioClip.Create(name, data.Length, 1, rate, false);
            c.unity.SetData(data, 0);
#endif
            return c;
        }

        // ---- voices ----

        public sealed class Voice
        {
            internal int id = -1;
            internal AudioSource src;
            internal AudioLowPassFilter lp;
            internal Bus bus;
            float vol, pitch = 1f, cutoff = 2000f;
            float tVol, tPitch = 1f, tCutoff = 2000f, tau = 0.04f;

            /// <summary>Glide to a volume (0..1), pitch (playback rate) and, for filtered voices, a low-pass cutoff (Hz).</summary>
            public void Set(float volume, float playbackRate, float cutoffHz = 0f, float glide = 0.04f)
            {
                playbackRate = Mathf.Clamp(playbackRate, 0.2f, 4f);
#if UNITY_WEBGL && !UNITY_EDITOR
                SlipAudio_Set(id, volume, playbackRate, cutoffHz, glide);
#else
                tVol = volume; tPitch = playbackRate; tau = Mathf.Max(0.005f, glide);
                if (cutoffHz > 0f) tCutoff = cutoffHz;
#endif
            }

            public void Restart()
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                SlipAudio_Restart(id);
#else
                src.time = 0f; if (!src.isPlaying) src.Play();
#endif
            }

            public void Stop()
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                SlipAudio_Stop(id);
#else
                if (src != null) Object.Destroy(src.gameObject);
                voices.Remove(this);
#endif
            }

            internal void Tick(float dt)
            {
                float k = 1f - Mathf.Exp(-dt / tau);
                vol += (tVol - vol) * k; pitch += (tPitch - pitch) * k; cutoff += (tCutoff - cutoff) * k;
                src.volume = vol * busVol[(int)bus];
                src.pitch = pitch;
                if (lp != null) lp.cutoffFrequency = cutoff;
            }
        }

        /// <summary>A looping voice, silent until <see cref="Voice.Set"/>; optionally with a low-pass filter.</summary>
        public static Voice Loop(Clip clip, Bus bus, bool withFilter = false, float startFraction = 0f)
        {
            var v = new Voice { bus = bus };
#if UNITY_WEBGL && !UNITY_EDITOR
            v.id = SlipAudio_Loop(clip.id, Mathf.Repeat(startFraction, 1f), (int)bus, withFilter);
#else
            var go = new GameObject("Voice " + clip.unity.name);
            go.transform.SetParent(Host.transform, false);
            v.src = go.AddComponent<AudioSource>();
            v.src.clip = clip.unity; v.src.loop = true; v.src.playOnAwake = false;
            v.src.spatialBlend = 0f; v.src.volume = 0f; v.src.priority = 0;
            v.src.ignoreListenerPause = true;
            if (withFilter) { v.lp = go.AddComponent<AudioLowPassFilter>(); v.lp.lowpassResonanceQ = 0.8f; }
            v.src.timeSamples = (int)(Mathf.Repeat(startFraction, 1f) * clip.unity.samples) % Mathf.Max(1, clip.unity.samples);
            v.src.Play();
            voices.Add(v);
#endif
            return v;
        }

        /// <summary>
        /// Loops that belong together: an engine recorded at several speeds. They run in step for good, so that fading
        /// from one to the next sounds like one engine. One tone filter for all of them.
        /// </summary>
        public sealed class Group
        {
            internal int id = -1;
            internal AudioSource[] src;
            internal AudioLowPassFilter lp;
            internal Bus bus;
            float[] vol, pitch, tVol, tPitch;
            float cutoff = 2000f, tCutoff = 2000f, tau = 0.04f;

            /// <summary>Glide to these volumes and playback rates (one per loop) and to a low-pass cutoff (Hz).</summary>
            public void Set(float[] volumes, float[] pitches, float cutoffHz, float glide = 0.04f)
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                SlipAudio_GroupSet(id, volumes, pitches, cutoffHz, glide);
#else
                if (vol == null)
                {
                    vol = new float[src.Length]; tVol = new float[src.Length];
                    pitch = (float[])pitches.Clone(); tPitch = new float[src.Length];
                    for (int i = 0; i < src.Length; i++) { src[i].pitch = pitch[i]; src[i].PlayScheduled(AudioSettings.dspTime + 0.1); }
                }
                volumes.CopyTo(tVol, 0); pitches.CopyTo(tPitch, 0);
                tCutoff = cutoffHz; tau = Mathf.Max(0.005f, glide);
#endif
            }

            public void Stop()
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                SlipAudio_GroupStop(id);
#else
                if (lp != null) Object.Destroy(lp.gameObject);
                groups.Remove(this);
#endif
            }

            internal void Tick(float dt)
            {
                if (vol == null) return;
                float k = 1f - Mathf.Exp(-dt / tau);
                for (int i = 0; i < src.Length; i++)
                {
                    vol[i] += (tVol[i] - vol[i]) * k; pitch[i] += (tPitch[i] - pitch[i]) * k;
                    src[i].volume = vol[i] * busVol[(int)bus];
                    src[i].pitch = pitch[i];
                }
                cutoff += (tCutoff - cutoff) * k;
                lp.cutoffFrequency = cutoff;
            }
        }

        /// <summary>Loops that run in step (see <see cref="Group"/>), silent until the first <see cref="Group.Set"/>.</summary>
        public static Group LoopGroup(Clip[] clips, Bus bus)
        {
            var g = new Group { bus = bus };
#if UNITY_WEBGL && !UNITY_EDITOR
            g.id = SlipAudio_Group(System.Array.ConvertAll(clips, c => c.id), clips.Length, (int)bus);
#else
            var go = new GameObject("Loops");
            go.transform.SetParent(Host.transform, false);
            g.src = System.Array.ConvertAll(clips, c =>
            {
                var s = go.AddComponent<AudioSource>();
                s.clip = c.unity; s.loop = true; s.playOnAwake = false;
                s.spatialBlend = 0f; s.volume = 0f; s.priority = 0;
                s.ignoreListenerPause = true;
                return s;
            });
            g.lp = go.AddComponent<AudioLowPassFilter>(); // filters all of the object's sources
            groups.Add(g);
#endif
            return g;
        }

        /// <summary>Plays a clip once, after a delay (s): several can follow each other faster than the picture changes.</summary>
        public static void OneShot(Clip clip, Bus bus, float volume, float pitch = 1f, float delay = 0f)
        {
            if (clip == null || volume <= 0f) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            SlipAudio_OneShot(clip.id, volume, pitch, (int)bus, delay);
#else
            var pool = Pool(bus);
            var s = pool.src[pool.next]; pool.next = (pool.next + 1) % pool.src.Length;
            s.pitch = pitch;
            s.PlayOneShot(clip.unity, volume); // the source's own volume is the bus level; the delay is left out here
#endif
        }

        /// <summary>Sets a bus's volume (gliding over about <paramref name="glide"/> seconds).</summary>
        public static void SetBus(Bus bus, float volume, float glide = 0.08f)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            SlipAudio_Bus((int)bus, volume, glide);
#else
            busTarget[(int)bus] = volume;
            busGlide[(int)bus] = Mathf.Max(0.005f, glide);
            _ = Host; // make sure the updater exists
#endif
        }

        // ---- Unity AudioSource backend ----

        static readonly List<Voice> voices = new List<Voice>();
        static readonly List<Group> groups = new List<Group>();
        static readonly float[] busVol = { 1f, 1f, 1f, 1f }, busTarget = { 1f, 1f, 1f, 1f }, busGlide = { 0.08f, 0.08f, 0.08f, 0.08f };
        class OneShotPool { public AudioSource[] src; public int next; }
        static readonly OneShotPool[] pools = new OneShotPool[4];
        static GameObject host;

        static GameObject Host
        {
            get
            {
                if (host == null)
                {
                    host = new GameObject("SoundOut");
                    Object.DontDestroyOnLoad(host);
                    host.AddComponent<Updater>();
                }
                return host;
            }
        }

        static OneShotPool Pool(Bus bus)
        {
            var p = pools[(int)bus];
            if (p != null && p.src[0] != null) return p;
            p = new OneShotPool { src = new AudioSource[4] };
            for (int i = 0; i < p.src.Length; i++)
            {
                var s = Host.AddComponent<AudioSource>();
                s.playOnAwake = false; s.spatialBlend = 0f; s.priority = 16; s.ignoreListenerPause = true;
                p.src[i] = s;
            }
            return pools[(int)bus] = p;
        }

        class Updater : MonoBehaviour
        {
            void Update()
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                for (int b = 0; b < busVol.Length; b++)
                    busVol[b] += (busTarget[b] - busVol[b]) * (1f - Mathf.Exp(-dt / busGlide[b]));
                foreach (var v in voices) v.Tick(dt);
                foreach (var g in groups) g.Tick(dt);
                for (int b = 0; b < pools.Length; b++)
                    if (pools[b] != null) foreach (var s in pools[b].src) if (s != null) s.volume = busVol[b];
            }
        }

        /// <summary>True in the web build (own Web Audio player).</summary>
        public static bool IsWebAudio => Web;
    }
}
