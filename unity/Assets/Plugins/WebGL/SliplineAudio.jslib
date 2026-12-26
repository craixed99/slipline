// Slipline's own Web Audio player for the WebGL build.
//
// Unity's web audio layer mutes and restarts quiet sources and steps volume and pitch once per frame,
// which made the engine and tyre loops cut in and out. Here every loop plays continuously, volume,
// pitch and tone glide with setTargetAtTime, and the context is resumed on the next touch after iOS
// interrupts it (phone call, screen lock, switching apps).
var SliplineAudio = {
  $SA: {
    ctx: null, master: null, buses: [], clips: [], voices: [], groups: [],

    init: function () {
      if (SA.ctx) return true;
      var AC = window.AudioContext || window.webkitAudioContext;
      if (!AC) return false;
      SA.ctx = new AC({ latencyHint: "interactive" });
      // everything leaves through a rounded ceiling, so many sounds at once never clip
      var out = SA.ceiling(0.8, 1);
      out.last.connect(SA.ctx.destination);
      // effects, clicks and music share a gentle compressor. The car has a ceiling of its own instead: its bangs may
      // go as loud as the speaker can, and must not push the music down each time
      SA.master = SA.ctx.createGain();
      SA.master.gain.value = 0.85;
      var comp = SA.ctx.createDynamicsCompressor();
      comp.threshold.value = -10; comp.knee.value = 8; comp.ratio.value = 6;
      comp.attack.value = 0.005; comp.release.value = 0.2;
      SA.master.connect(comp); comp.connect(out.first);
      var car = SA.ceiling(0.5, 0.95);
      car.last.connect(out.first);
      for (var i = 0; i < 4; i++) { var g = SA.ctx.createGain(); g.connect(i === 0 ? car.first : SA.master); SA.buses.push(g); }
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

    /** A stage that leaves quiet sound alone and bends loud sound, from the knee on, towards the top. */
    ceiling: function (knee, top) {
      var first = SA.ctx.createGain(), last = SA.ctx.createWaveShaper();
      var range = 4, n = 4097, curve = new Float32Array(n);
      for (var i = 0; i < n; i++) {
        var x = (i / (n - 1) * 2 - 1) * range, a = Math.abs(x);
        if (a > knee) a = knee + (top - knee) * Math.tanh((a - knee) / (top - knee));
        curve[i] = x < 0 ? -a : a;
      }
      first.gain.value = 1 / range; // the shaper's curve covers -1..1
      last.curve = curve;
      first.connect(last);
      return { first: first, last: last };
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

  /**
   * Loops that belong together (an engine recorded at several speeds) behind one tone filter; returns the group's id.
   * They start with the first SlipAudio_GroupSet, all at the same instant, and every change reaches all of them at the
   * same instant too. So loops that hold the same engine cycles at different speeds stay in step for good, and fading
   * from one to the next sounds like one engine, not like two.
   */
  SlipAudio_Group: function (clips, count, bus) {
    if (!SA.ctx) return -1;
    var g = { filter: SA.ctx.createBiquadFilter(), parts: [], playing: false };
    g.filter.type = "lowpass"; g.filter.frequency.value = 2000; g.filter.Q.value = 0.7;
    g.filter.connect(SA.buses[bus]);
    for (var i = 0; i < count; i++) {
      var src = SA.ctx.createBufferSource(), gain = SA.ctx.createGain();
      src.buffer = SA.clips[HEAP32[(clips >> 2) + i]];
      src.loop = true;
      gain.gain.value = 0;
      src.connect(gain); gain.connect(g.filter);
      g.parts.push({ src: src, gain: gain, volume: 0 });
    }
    SA.groups.push(g);
    return SA.groups.length - 1;
  },

  /** Glides the volumes and speeds of a group's loops and its tone filter (Hz). */
  SlipAudio_GroupSet: function (id, volumes, pitches, cutoff, tau) {
    var g = SA.groups[id]; if (!g) return;
    var t = SA.ctx.currentTime + 0.01;
    for (var i = 0; i < g.parts.length; i++) {
      var p = g.parts[i], volume = HEAPF32[(volumes >> 2) + i], pitch = HEAPF32[(pitches >> 2) + i];
      if (!g.playing) { p.src.playbackRate.value = pitch; p.src.start(t); }
      else p.src.playbackRate.setTargetAtTime(pitch, t, tau);
      if (volume !== p.volume) { p.gain.gain.setTargetAtTime(volume, t, tau); p.volume = volume; }
    }
    if (cutoff > 0) g.filter.frequency.setTargetAtTime(cutoff, t, tau);
    g.playing = true;
  },

  SlipAudio_GroupStop: function (id) {
    var g = SA.groups[id]; if (!g) return;
    g.parts.forEach(function (p) { try { p.src.stop(); } catch (e) {} p.src.disconnect(); p.gain.disconnect(); });
    g.filter.disconnect();
    SA.groups[id] = null;
  },

  /** Plays a clip once, after a delay (s), so that several can follow each other faster than the picture changes. */
  SlipAudio_OneShot: function (clip, volume, pitch, bus, delay) {
    if (!SA.ctx || clip < 0 || SA.ctx.state !== "running") return;
    var g = SA.ctx.createGain(); g.gain.value = volume; g.connect(SA.buses[bus]);
    var src = SA.ctx.createBufferSource();
    src.buffer = SA.clips[clip]; src.playbackRate.value = pitch;
    src.connect(g);
    src.onended = function () { src.disconnect(); g.disconnect(); };
    src.start(delay > 0 ? SA.ctx.currentTime + delay : 0);
  },

  /** Glides a bus (0 car, 1 effects, 2 menu clicks, 3 music) to a volume. */
  SlipAudio_Bus: function (bus, volume, tau) {
    if (!SA.ctx) return;
    SA.buses[bus].gain.setTargetAtTime(volume, SA.ctx.currentTime, tau);
  },
};

autoAddDeps(SliplineAudio, "$SA");
mergeInto(LibraryManager.library, SliplineAudio);
