// Page helpers for the WebGL build.
mergeInto(LibraryManager.library, {
  // Safe-area inset of the page (0 top, 1 right, 2 bottom, 3 left) in canvas pixels, from the CSS
  // env(safe-area-inset-*) values iOS reports (status bar, Dynamic Island, home indicator).
  // Unity's Screen.safeArea is the whole screen on the web.
  SliplineSafeInset: function (side) {
    var p = document.getElementById("safe-probe");
    if (!p) {
      p = document.createElement("div");
      p.id = "safe-probe";
      p.style.cssText = "position:fixed;left:0;top:0;width:0;height:0;visibility:hidden;pointer-events:none;" +
        "padding:env(safe-area-inset-top) env(safe-area-inset-right) env(safe-area-inset-bottom) env(safe-area-inset-left)";
      document.body.appendChild(p);
    }
    var cs = getComputedStyle(p);
    var v = [cs.paddingTop, cs.paddingRight, cs.paddingBottom, cs.paddingLeft][side] || "0";
    var px = parseFloat(v) || 0;
    var c = Module.canvas;
    var scale = c && c.clientWidth ? c.width / c.clientWidth : (window.devicePixelRatio || 1);
    return px * scale;
  },
  // True when opened from the Home Screen (full screen, no Safari bars).
  SliplineStandalone: function () {
    return (window.navigator.standalone === true || (window.matchMedia && window.matchMedia("(display-mode: standalone)").matches)) ? 1 : 0;
  },
});
