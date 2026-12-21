/**
 * Touch + keyboard input.
 * Left half of the screen = steer left, right half = steer right.
 * Both halves at once, or the optional drift button, = handbrake.
 * Input is sampled every physics step, so it is never more than ~8ms stale.
 */
export class Input {
  steer = 0;          // + = left
  handbrake = 0;
  enabled = false;
  driftButton: HTMLElement | null = null;
  private pointers = new Map<number, 'L' | 'R' | 'H'>();
  private keys = new Set<string>();
  onChange: (() => void) | null = null;
  leftEl: HTMLElement; rightEl: HTMLElement;

  constructor(private surface: HTMLElement, leftEl: HTMLElement, rightEl: HTMLElement) {
    this.leftEl = leftEl; this.rightEl = rightEl;
    const opts = { passive: false } as AddEventListenerOptions;
    surface.addEventListener('pointerdown', e => this.down(e), opts);
    window.addEventListener('pointermove', e => this.move(e), opts);
    window.addEventListener('pointerup', e => this.up(e), opts);
    window.addEventListener('pointercancel', e => this.up(e), opts);
    window.addEventListener('blur', () => { this.pointers.clear(); this.keys.clear(); this.update(); });
    window.addEventListener('keydown', e => {
      if (['ArrowLeft', 'ArrowRight', 'KeyA', 'KeyD', 'Space'].includes(e.code)) e.preventDefault();
      this.keys.add(e.code); this.update();
    });
    window.addEventListener('keyup', e => { this.keys.delete(e.code); this.update(); });
  }

  /** the drift button sits above the touch layer, so it gets its own listener */
  setDriftButton(el: HTMLElement) {
    this.driftButton = el;
    el.addEventListener('pointerdown', e => { if (!this.enabled) return; e.preventDefault(); e.stopPropagation(); this.pointers.set(e.pointerId, 'H'); this.update(); }, { passive: false });
  }

  private zone(e: PointerEvent): 'L' | 'R' | 'H' {
    if (this.driftButton && this.driftButton.offsetParent !== null) {
      const r = this.driftButton.getBoundingClientRect();
      const pad = 10;
      if (e.clientX > r.left - pad && e.clientX < r.right + pad && e.clientY > r.top - pad && e.clientY < r.bottom + pad) return 'H';
    }
    return e.clientX < window.innerWidth / 2 ? 'L' : 'R';
  }

  private down(e: PointerEvent) {
    if (!this.enabled) return;
    e.preventDefault();
    this.pointers.set(e.pointerId, this.zone(e));
    this.update();
  }
  private move(e: PointerEvent) {
    const z = this.pointers.get(e.pointerId);
    if (!z || z === 'H') return;
    // allow sliding a finger across the middle to switch sides
    const nz = this.zone(e);
    if (nz !== 'H' && nz !== z) { this.pointers.set(e.pointerId, nz); this.update(); }
  }
  private up(e: PointerEvent) {
    if (this.pointers.delete(e.pointerId)) this.update();
  }

  reset() { this.pointers.clear(); this.keys.clear(); this.update(); }

  private update() {
    let l = false, r = false, h = false;
    for (const z of this.pointers.values()) { if (z === 'L') l = true; else if (z === 'R') r = true; else h = true; }
    if (this.keys.has('ArrowLeft') || this.keys.has('KeyA')) l = true;
    if (this.keys.has('ArrowRight') || this.keys.has('KeyD')) r = true;
    if (this.keys.has('Space') || this.keys.has('ArrowDown') || this.keys.has('KeyS')) h = true;
    if (l && r && !this.keys.size) { h = true; }
    this.steer = (l ? 1 : 0) - (r ? 1 : 0);
    this.handbrake = h ? 1 : 0;
    this.leftEl.classList.toggle('on', l && this.enabled);
    this.rightEl.classList.toggle('on', r && this.enabled);
    this.driftButton?.classList.toggle('on', h && this.enabled);
    this.onChange?.();
  }
}
