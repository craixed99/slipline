// Slipline's own Web Audio player for the WebGL build.
//
// Unity's web audio layer mutes and restarts quiet sources and steps volume and pitch once per frame,
// which made the engine and tyre loops cut in and out. Here every loop plays continuously, volume,
// pitch and tone glide with setTargetAtTime, and the context is resumed on the next touch after iOS
// interrupts it (phone call, screen lock, switching apps).
var SliplineAudio = {
  $SA: {
    ctx: null, master: null, buses: [], clips: [], voices: [],

    init: function () {
      if (SA.ctx) return true;
      var AC = window.AudioContext || window.webkitAudioContext;
      if (!AC) return false;
      SA.ctx = new AC({ latencyHint: "interactive" });
      SA.master = SA.ctx.createGain();
      // gentle limiter so many sounds at once never clip
      var comp = SA.ctx.createDynamicsCompressor();
      comp.threshold.value = -10; comp.knee.value = 8; comp.ratio.value = 6;
      comp.attack.value = 0.005; comp.release.value = 0.2;
      SA.master.connect(comp); comp.connect(SA.ctx.destination);
      for (var i = 0; i < 4; i++) { var g = SA.ctx.createGain(); g.connect(SA.master); SA.buses.push(g); }
      var resume = function () {
        if (SA.ctx.state !== "running" && !document.hidden) SA.ctx.resume();
      };
      ["touchstart", "touchend", "pointerdown", "mousedown", "keydown"].forEach(function (e) {
        document.addEventListener(e, resume, true);
      });
      document.addEventListener("visibilitychange", function () {
        if (document.hidden) SA.ctx.suspend(); else resume();
      });
      window.addEventListener("pageshow", resume);
      return true;
    },

    start: function (v, offset) {
      var src = SA.ctx.createBufferSource();
      src.buffer = SA.clips[v.clip];
      src.loop = v.loop;
      src.playbackRate.value = v.pitch;
      src.connect(v.filter || v.gain);
      src.start(0, offset || 0);
      v.src = src;
    },
  },

  /** Uploads a mono clip; returns its id (or -1 without Web Audio). */
  SlipAudio_Clip: function (ptr, length, rate) {
    if (!SA.init()) return -1;
    var buf = SA.ctx.createBuffer(1, length, rate);
    buf.getChannelData(0).set(HEAPF32.subarray(ptr >> 2, (ptr >> 2) + length));
    SA.clips.push(buf);
    return SA.clips.length - 1;
  },

  /** Starts a looping voice at a fraction of the clip (silent until set); returns its id. */
  SlipAudio_Loop: function (clip, startFraction, bus, withFilter) {
    if (!SA.ctx || clip < 0) return -1;
    var v = { clip: clip, loop: true, pitch: 1, gain: SA.ctx.createGain(), filter: null, src: null };
    v.gain.gain.value = 0;
    v.gain.connect(SA.buses[bus]);
    if (withFilter) {
      v.filter = SA.ctx.createBiquadFilter();
      v.filter.type = "lowpass"; v.filter.frequency.value = 2000; v.filter.Q.value = 0.8;
      v.filter.connect(v.gain);
    }
    SA.start(v, SA.clips[clip].duration * startFraction);
    SA.voices.push(v);
    return SA.voices.length - 1;
  },

  /** Glides a voice's volume, pitch (playback rate) and, if it has one, filter cutoff (Hz, 0 = leave). */
  SlipAudio_Set: function (id, volume, pitch, cutoff, tau) {
    var v = SA.voices[id]; if (!v || !v.src) return;
    var t = SA.ctx.currentTime;
    v.gain.gain.setTargetAtTime(volume, t, tau);
    v.src.playbackRate.setTargetAtTime(pitch, t, tau);
    v.pitch = pitch;
    if (v.filter && cutoff > 0) v.filter.frequency.setTargetAtTime(cutoff, t, tau);
  },

  /** Restarts a looping voice from the top. */
  SlipAudio_Restart: function (id) {
    var v = SA.voices[id]; if (!v || !v.src) return;
    try { v.src.stop(); } catch (e) {}
    v.src.disconnect();
    SA.start(v, 0);
  },

  SlipAudio_Stop: function (id) {
    var v = SA.voices[id]; if (!v) return;
    if (v.src) { try { v.src.stop(); } catch (e) {} v.src.disconnect(); v.src = null; }
    v.gain.disconnect(); if (v.filter) v.filter.disconnect();
    SA.voices[id] = null;
  },

  /** Plays a clip once. */
  SlipAudio_OneShot: function (clip, volume, pitch, bus) {
    if (!SA.ctx || clip < 0 || SA.ctx.state !== "running") return;
    var g = SA.ctx.createGain(); g.gain.value = volume; g.connect(SA.buses[bus]);
    var src = SA.ctx.createBufferSource();
    src.buffer = SA.clips[clip]; src.playbackRate.value = pitch;
    src.connect(g);
    src.onended = function () { src.disconnect(); g.disconnect(); };
    src.start();
  },

  /** Glides a bus (0 car, 1 effects, 2 menu clicks, 3 music) to a volume. */
  SlipAudio_Bus: function (bus, volume, tau) {
    if (!SA.ctx) return;
    SA.buses[bus].gain.setTargetAtTime(volume, SA.ctx.currentTime, tau);
  },
};

autoAddDeps(SliplineAudio, "$SA");
mergeInto(LibraryManager.library, SliplineAudio);
